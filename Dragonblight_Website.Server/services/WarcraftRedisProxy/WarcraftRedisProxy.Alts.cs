using System.Security.Cryptography;
using System.Text;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;

partial class WarcraftRedisProxy
{
    //Alt tracking: these achievements are account wide, so every character on a battle.net account
    //reports the same completion timestamp for them. Joining those timestamps into one key gives a
    //ready made list of the account's characters.
    private static int[] AltAchievements(GameFlavor flavor) => flavor switch
    {
        GameFlavor.Retail => [40142, 9911, 7380, 7433],
        GameFlavor.MistsClassic => [15, 7382],
        _ => [],
    };

    //a missing achievement counts as timestamp 0 rather than dropping the character: an account that
    //never earned one never earned it on any of its characters, so its characters still agree and
    //still meet on the same key. Null only when every timestamp is 0 - that key says nothing about
    //an account and would gather every character that has none of these achievements, which is what
    //a classic character looks like, since these ids are retail.
    private static string? AltListKey(CharacterAchievementsSummary achievements, string region, GameFlavor flavor)
    {
        var stamps = new List<string>();
        var found = 0;
        foreach (var id in AltAchievements(flavor))
        {
            var achievement = achievements?.Achievements?.FirstOrDefault(a => a.Id == id && a.CompletedTimestamp != null);
            if (achievement == null)
            {
                stamps.Add("0");
                continue;
            }
            found++;
            stamps.Add(achievement.CompletedTimestamp!.Value.ToUnixTimeMilliseconds().ToString());
        }
        if (found == 0)
        {
            return null;
        }
        //the timestamps joined are the real key; hashing only keeps it short
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("+", stamps)));
        return flavor.KeyPrefix() + "AltList-" + region.ToLowerInvariant() + "-" + Convert.ToHexString(digest)[..16];
    }

    //the key a character's alt list key is filed under, whichever way its name was typed
    public static string AltKeyOf(string server, string characterName, string region, GameFlavor flavor)
        => VersionedKey(flavor.KeyPrefix() + "AltKey/" + region.ToLowerInvariant() + "/" + HiddenAlts.Key(server, characterName));

    //false when the achievements are another character's, as the caches they come from run realm and name together
    private static bool IsOf(CharacterAchievementsSummary? achievements, string server, string characterName)
    {
        var character = achievements?.Character;
        if (character?.Name == null || character.Realm?.Slug == null)
        {
            return false;
        }
        return HiddenAlts.Key(character.Realm.Slug, character.Name) == HiddenAlts.Key(server, characterName);
    }

    //a set, so a character that is looked up twice is stored once
    public async Task InsertAltList(string server, string characterName, string region, CharacterAchievementsSummary achievements, GameFlavor flavor)
    {
        var key = AltListKey(achievements, region, flavor);
        var character = achievements?.Character;
        if (key == null || character == null || character.Id == 0)
        {
            return;
        }
        await RecordCharacter(character.Id, character.Name, character.Realm.Slug, region, flavor);
        var db = redis.GetDatabase();
        await db.SetAddAsync(key, character.Id.ToString());
        if (IsOf(achievements, server, characterName))
        {
            await db.StringSetAsync(AltKeyOf(server, characterName, region, flavor), key, TimeSpan.FromDays(2));
        }
    }

    //the ladder sync route in: the achievements payload is over a megabyte per character, far too
    //much to hold for every character on every ladder, so this one fetches it, files the character
    //under its alt key and throws the payload away. The marker it leaves behind is a few bytes and
    //keeps the same character from being fetched again for a day.
    public async Task IndexAltList(string server, string characterName, string region, GameFlavor flavor)
    {
        //the ladder hands over "Awakenx"; blizzard's profile route and every alt list member are lowercase
        server = server.ToLowerInvariant();
        characterName = characterName.ToLowerInvariant();
        var db = redis.GetDatabase();
        var marker = VersionedKey(flavor.KeyPrefix() + "AltIndexed/" + region.ToLowerInvariant() + "/" + HiddenAlts.Key(server, characterName));
        if (await db.KeyExistsAsync(marker))
        {
            return;
        }
        var profileRegion = GetProfileRegion(region, flavor);
        var achievements = await warcraftClient.GetCharacterAchievementsSummaryAsync(server, characterName, profileRegion, GetRegion(profileRegion), GetLocale(profileRegion));
        if (achievements == null || !achievements.Success)
        {
            return;
        }
        await InsertAltList(server, characterName, region, achievements.Value, flavor);
        //only marked once the character is actually filed, so a failed fetch is retried next sync
        await db.StringSetAsync(marker, "1", TimeSpan.FromDays(1));
    }

    //the alt list key fingerprints a battle.net account, so matching it marks every character on the
    //developer's account. It is built from achievement timestamps, so it changes if the account earns
    //one of the AltAchievements it has not earned yet - read the new value from redis if the badge vanishes.
    private const string DeveloperAltListKey = "retail_AltList-us-2801E6F1A202D046";

    public async Task<bool> IsDeveloper(string server, string characterName, string region, GameFlavor flavor)
    {
        if (await IsOnAccountOf(DeveloperCharacters.All, server, characterName, region, flavor))
        {
            return true;
        }
        return await CurrentAltListKey(server, characterName, region, flavor) == DeveloperAltListKey;
    }

    //for a hidden character, whose achievements can't be read: whether it was filed on the developer's account before
    public async Task<bool> IsDeveloperId(int characterId, string region, GameFlavor flavor)
    {
        if (flavor != GameFlavor.Retail || region != "us")
        {
            return false;
        }
        if (DeveloperCharacters.All.Any(d => d.Region == region && d.Id == characterId))
        {
            return true;
        }
        var db = redis.GetDatabase();
        if (await db.SetContainsAsync(DeveloperAltListKey, characterId.ToString()))
        {
            return true;
        }
        foreach (var developer in DeveloperCharacters.All.Where(d => d.Region == region))
        {
            var key = await NamedAltListKey(developer, flavor);
            if (key != null && await db.SetContainsAsync(key, characterId.ToString()))
            {
                return true;
            }
        }
        return false;
    }

    //true for every character that shares an alt list key with one of the SupporterCharacters. They are
    //named by character rather than by alt list key, so the badge survives the account earning another
    //of the AltAchievements.
    public async Task<bool> IsSupporter(string server, string characterName, string region, GameFlavor flavor)
    {
        return await IsOnAccountOf(SupporterCharacters.All, server, characterName, region, flavor);
    }

    private async Task<bool> IsOnAccountOf(NamedCharacter[] named, string server, string characterName, string region, GameFlavor flavor)
    {
        if (flavor != GameFlavor.Retail)
        {
            return false;
        }
        region = region.ToLowerInvariant();
        //an account's characters are all in one region, so the other regions need no lookups
        var owners = named.Where(s => s.Region == region).ToList();
        if (owners.Count == 0)
        {
            return false;
        }
        var key = await CurrentAltListKey(server, characterName, region, flavor);
        if (key == null)
        {
            return false;
        }
        //together, as each key that has expired is a multi-MB download
        var keys = await Task.WhenAll(owners.Select(owner => NamedAltListKey(owner, flavor)));
        return keys.Contains(key);
    }

    //the character is looked up by the name it has now, and someone else who took that name doesn't count.
    //Null when it can't be read, as one that can't must not hide the badge of the others
    private async Task<string?> NamedAltListKey(NamedCharacter named, GameFlavor flavor)
    {
        try
        {
            var identity = await GetCharacterIdentity(named.Id, named.Region, flavor);
            var key = await CurrentAltListKey(identity?.Realm ?? named.Server, identity?.Name ?? named.Name, named.Region, flavor);
            if (key != null && !await redis.GetDatabase().SetContainsAsync(key, named.Id.ToString()))
            {
                return null;
            }
            return key;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the alt list key of {CharacterName} on {Server}", named.Name, named.Server);
            return null;
        }
    }

    //blizzard's ids of the characters filed on this character's account, itself included
    public async Task<List<long>> GetAltIds(string server, string characterName, string region, GameFlavor flavor)
    {
        var key = await CurrentAltListKey(server, characterName, region, flavor);
        if (key == null)
        {
            return [];
        }
        var ids = new List<long>();
        foreach (var member in await redis.GetDatabase().SetMembersAsync(key))
        {
            if (long.TryParse(member.ToString(), out var id))
            {
                ids.Add(id);
            }
        }
        return ids;
    }

    //a character's alt list key: the copy InsertAltList saved, or worked out from the multi-MB
    //achievements payload when that has expired. Null when the character has no key.
    private async Task<string?> CurrentAltListKey(string server, string characterName, string region, GameFlavor flavor)
    {
        server = LfgCharacterService.Slug(server);
        characterName = HiddenAlts.Name(characterName);
        var db = redis.GetDatabase();
        var savedUnder = AltKeyOf(server, characterName, region, flavor);
        var altKey = await db.StringGetAsync(savedUnder);
        if (altKey.HasValue)
        {
            return altKey.ToString();
        }
        //unpacking the payload is the slow part, and a profile view can ask for the same keys a few times
        return await memoryCache.GetOrCreateAsync(savedUnder, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            var achievements = await GetCharacterAchievements(server, characterName, region, flavor);
            if (!IsOf(achievements, server, characterName))
            {
                return null;
            }
            return AltListKey(achievements, region, flavor);
        });
    }

    //the last alt list key a looked-up character had, kept long after AltKey, so a returning visitor's list can be shown
    //while the achievements are read again
    private static readonly TimeSpan LastAltKeyLifetime = TimeSpan.FromDays(30);

    private static string LastAltKeyKey(string server, string characterName, string region, GameFlavor flavor)
        => VersionedKey(flavor.KeyPrefix() + "LastAltKey/" + region.ToLowerInvariant() + "/" + HiddenAlts.Key(server, characterName));

    //Blizzard's id of the character that has this name now, 0 when it isn't known
    public async Task<int> GetCharacterId(string server, string characterName, string region, GameFlavor flavor)
    {
        server = LfgCharacterService.Slug(server);
        characterName = HiddenAlts.Name(characterName);
        var (summary, _) = await FindCharSummary(server, characterName, region, flavor);
        if (summary != null)
        {
            return summary.Id;
        }
        //a character hidden on Blizzard's side can still be known from its account
        return (await GetAltMembers(server, characterName, region, flavor, false))?.SelfId ?? 0;
    }

    //The account's other characters, hidden ones included: AltListService leaves those out for visitors. The alt key comes
    //from the copy InsertAltList saved, and only falls back to the achievements payload when that has expired; it can be up
    //to a day behind. Without ask nothing is requested from Blizzard, and null means the character's account isn't known here
    public async Task<AltAccount?> GetAltMembers(string server, string characterName, string region, GameFlavor flavor, bool ask)
    {
        //the alt keys are filed lowercase, and a name as typed ("Petkick") also cached a second multi-MB
        //achievements payload beside the lowercase one
        server = LfgCharacterService.Slug(server);
        characterName = HiddenAlts.Name(characterName);
        var db = redis.GetDatabase();
        var lastKeyKey = LastAltKeyKey(server, characterName, region, flavor);
        var saved = await db.StringGetAsync([AltKeyOf(server, characterName, region, flavor), lastKeyKey]);
        string? key = null;
        var confirmed = ask;
        if (saved[0].HasValue)
        {
            key = saved[0].ToString();
        }
        else if (ask)
        {
            var achievements = await GetCharacterAchievements(server, characterName, region, flavor);
            if (IsOf(achievements, server, characterName))
            {
                key = AltListKey(achievements, region, flavor);
            }
            //no answer isn't an account without alts: the list that was already shown stays
            if (achievements?.Achievements == null && saved[1].HasValue)
            {
                key = saved[1].ToString();
                confirmed = false;
            }
        }
        else if (saved[1].HasValue)
        {
            key = saved[1].ToString();
        }
        else
        {
            var achievements = await GetRedisData<CharacterAchievementsSummary>(
                VersionedKey("GetCharacterAchievements" + server + characterName + GetProfileRegion(region, flavor)));
            if (achievements?.Achievements == null)
            {
                return null;
            }
            if (IsOf(achievements, server, characterName))
            {
                key = AltListKey(achievements, region, flavor);
            }
        }
        if (key == null)
        {
            return new AltAccount(0, []);
        }
        if (saved[1].ToString() != key || confirmed)
        {
            await db.StringSetAsync(lastKeyKey, key, LastAltKeyLifetime);
        }

        var entries = await db.SetMembersAsync(key);
        var self = 0;
        if (ask)
        {
            self = (await GetCharSummary(server, characterName, region, flavor))?.Id ?? 0;
            //remove older entries with char,server in redis
            var oldEntries = entries.Where(m => m.ToString().Contains(',')).ToList();
            foreach (var entry in oldEntries)
            {
                var oldEntrySave = entry.ToString().Split(',');
                await GetCharacterAchievements(oldEntrySave[1], oldEntrySave[0], region, flavor); //re-files whoever has that name now, by id
                await db.SetRemoveAsync(key, entry);
            }
            if (oldEntries.Count > 0)
            {
                entries = await db.SetMembersAsync(key);
            }
        }
        var ids = new List<int>();
        foreach (var entry in entries)
        {
            //prevents character youre currently looking at from displaying as its own alt
            if (int.TryParse(entry.ToString(), out var id) && id != self)
            {
                ids.Add(id);
            }
        }
        if (ids.Count == 0)
        {
            return new AltAccount(self, []);
        }
        //connects alts to the right identity key
        var identities = await db.StringGetAsync(ids.Select(id => (RedisKey)IdentityKey(id, region, flavor)).ToArray());
        var alts = new List<CharacterIdentity>();
        foreach (var value in identities)
        {
            var identity = RedisCompression.Unpack<CharacterIdentity>(value);
            if (identity == null)
            {
                continue;
            }
            //the id of the looked-up character isn't known without its profile
            if (self == 0 && HiddenAlts.Key(identity.Realm, identity.Name) == HiddenAlts.Key(server, characterName))
            {
                self = identity.Id;
                continue;
            }
            alts.Add(identity);
        }
        if (saved[1].ToString() != key)
        {
            //the others are on the same account, so their lists can be shown at once too
            await Task.WhenAll(alts.Select(alt =>
                db.StringSetAsync(LastAltKeyKey(alt.Realm.ToLowerInvariant(), alt.Name.ToLowerInvariant(), region, flavor), key, LastAltKeyLifetime)));
        }
        return new AltAccount(self, alts);
    }

    //the brackets a character has played, in one call instead of one per bracket. Played is null when Blizzard didn't say,
    //and CharacterId is 0 when it isn't known
    public async Task<(HashSet<string>? Played, int CharacterId, bool NotFound)> GetPlayedPvpBrackets(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        var response = await warcraftClient.GetCharacterPvpSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
        if (response == null || !response.Success || response.Value == null)
        {
            return (null, 0, response?.Error?.Code == 404);
        }
        //only retail is known to leave the brackets out for a character without any
        if (response.Value.Brackets == null && flavor != GameFlavor.Retail)
        {
            return (null, response.Value.Character?.Id ?? 0, false);
        }
        return (AltRatings.PlayedBrackets(response.Value), response.Value.Character?.Id ?? 0, false);
    }

    //a character's rating in a bracket this season, 0 when they haven't played it and null when Blizzard couldn't answer.
    //It shares the profile's cached ratings, but doesn't ask twice about a bracket that was never played
    public async Task<int?> GetSeasonRating(string server, string characterName, string pvpBracket, int season, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        var key = VersionedKey("GetCharacterRating" + server + characterName + pvpBracket + ns);
        var stats = await GetRedisData<CharacterPvpBracketStatistics>(key);
        if (stats?.Season == null)
        {
            var response = await warcraftClient.GetCharacterPvpBracketStatisticsAsync(server, characterName, pvpBracket, ns, GetRegion(region), GetLocale(region));
            if (response?.Error?.Code == 404)
            {
                return 0;
            }
            if (response == null || !response.Success || response.Value?.Season == null)
            {
                return null;
            }
            stats = response.Value;
            await SaveToRedis(key, stats, TimeSpan.FromHours(2));
        }
        if (stats.Season.Id != season)
        {
            return 0;
        }
        return stats.Rating;
    }
}