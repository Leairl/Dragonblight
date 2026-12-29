using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;

//the rated characters of a region and the ranking of their guilds
public record GuildLadder(DateTimeOffset UpdatedAt, Dictionary<int, RatedCharacter> Characters, List<RankedGuild> Guilds)
{
    public Dictionary<string, List<RankedGuild>> Brackets { get; } = [];
}

//what is saved in Redis
public record RatedCharacterList(DateTimeOffset UpdatedAt, List<RatedCharacter> Characters);

//Guild rankings, made after each ladder sync out of the ladders and the profiles that sync cached. It asks Blizzard for nothing.
public class GuildRankingService(IConnectionMultiplexer redis, IMemoryCache memoryCache, IWarcraftRedisProxy warcraftRedisProxy,
    IServiceScopeFactory scopes, ILogger<GuildRankingService> logger)
{
    //as many players of a spec ladder as the sync looks up
    private const int SpecLadderLimit = 500;
    private const int ReadSize = 500;
    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(14);
    //a character whose cached profile has expired keeps the guild it had, for this long
    private static readonly TimeSpan GuildLifetime = TimeSpan.FromDays(7);
    private static readonly TimeSpan MemoryLifetime = TimeSpan.FromMinutes(10);
    //for a ranking made without knowing who is hidden
    private static readonly TimeSpan RetryHidden = TimeSpan.FromMinutes(1);

    public static string Key(string region, GameFlavor flavor)
        => WarcraftRedisProxy.VersionedKey(flavor.KeyPrefix() + "GuildRatings-" + region);

    private static string MemoryKey(string region, GameFlavor flavor) => "GuildLadder:" + flavor.KeyPrefix() + region;

    //null until the first one is made
    public async Task<GuildLadder?> Get(string region, GameFlavor flavor)
    {
        var key = MemoryKey(region, flavor);
        if (memoryCache.TryGetValue<GuildLadder>(key, out var known) && known != null)
        {
            return known;
        }
        return await WarcraftRedisProxy.FetchOnce(key, async () =>
        {
            var saved = await warcraftRedisProxy.GetRedisData<RatedCharacterList>(Key(region, flavor));
            if (saved == null)
            {
                return null;
            }
            var hidden = await Hidden(region, flavor);
            var lifetime = MemoryLifetime;
            if (hidden == null)
            {
                lifetime = RetryHidden;
            }
            var characters = GuildScoring.Apart(saved.Characters, hidden);
            var ladder = new GuildLadder(saved.UpdatedAt, characters.ToDictionary(c => c.Id), GuildScoring.Rank(characters));
            foreach (var bracket in ladder.Guilds.SelectMany(g => g.Averages.Keys).Distinct())
            {
                ladder.Brackets[bracket] = GuildScoring.RankBracket(ladder.Guilds, bracket);
            }
            memoryCache.Set(key, ladder, lifetime);
            return ladder;
        });
    }

    //the characters whose owners hid them from alt lists, or null when the database can't say
    private async Task<HiddenAlts?> Hidden(string region, GameFlavor flavor)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<LfgCharacterService>().HiddenFromAlts(flavor, region.ToLowerInvariant());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't read the hidden characters for the guild rankings");
            return null;
        }
    }

    //for a server that has never made one, from the ladders still in Redis, so nobody waits for a whole sync
    public async Task BuildMissing(string region, GameFlavor flavor)
    {
        if (await redis.GetDatabase().KeyExistsAsync(Key(region, flavor)))
        {
            return;
        }
        var ns = warcraftRedisProxy.GetDynamicRegion(region, flavor);
        var index = await warcraftRedisProxy.GetLeaderboardIndex(region, flavor);
        var ladders = new Dictionary<string, PvpLeaderboard>();
        foreach (var name in index.Leaderboards.Select(l => l.Name))
        {
            var ladder = await warcraftRedisProxy.GetRedisData<PvpLeaderboard>(WarcraftRedisProxy.VersionedKey("getLeaderboard" + name + ns));
            if (ladder != null)
            {
                ladders[name] = ladder;
            }
        }
        await Build(region, flavor, ladders);
    }

    //"failed" are the ladders Blizzard didn't return: their ratings are kept from last time, or every guild would lose the
    //bracket until the next sync
    public async Task Build(string region, GameFlavor flavor, IReadOnlyDictionary<string, PvpLeaderboard> ladders, IReadOnlyCollection<string>? failed = null)
    {
        var entries = new Dictionary<int, PvpLeaderboardEntry>();
        var ratings = new Dictionary<int, List<GuildRating>>();
        foreach (var (name, ladder) in ladders)
        {
            var bracket = GuildScoring.BracketOf(name);
            var players = (ladder.Entries ?? []).Where(e => e?.Character?.Realm?.Slug != null && e.SeasonMatchStatistics != null);
            if ((bracket == "shuffle" || bracket == "blitz") && !name.EndsWith("-overall"))
            {
                players = players.OrderBy(e => e.Rank).Take(SpecLadderLimit);
            }
            foreach (var player in players)
            {
                entries[player.Character.Id] = player;
                if (!ratings.TryGetValue(player.Character.Id, out var list))
                {
                    list = [];
                    ratings[player.Character.Id] = list;
                }
                list.Add(new GuildRating(bracket, name, player.Rating, player.SeasonMatchStatistics.Won, player.SeasonMatchStatistics.Lost));
            }
        }
        if (entries.Count == 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var before = new Dictionary<int, RatedCharacter>();
        var saved = await warcraftRedisProxy.GetRedisData<RatedCharacterList>(Key(region, flavor));
        foreach (var character in saved?.Characters ?? [])
        {
            before[character.Id] = character;
        }
        foreach (var character in before.Values)
        {
            var kept = GuildScoring.RatingsFrom(character, failed ?? []);
            if (kept.Count == 0)
            {
                continue;
            }
            entries.TryAdd(character.Id, new PvpLeaderboardEntry
            {
                Character = new Profile { Id = character.Id, Name = character.Name, Realm = new RealmReferenceWithoutName { Slug = character.RealmSlug } }
            });
            if (!ratings.TryGetValue(character.Id, out var list))
            {
                list = [];
                ratings[character.Id] = list;
            }
            list.AddRange(kept);
        }

        var characters = new List<RatedCharacter>();
        foreach (var chunk in entries.Values.Chunk(ReadSize))
        {
            characters.AddRange(await Read(chunk, ratings, before, now, region, flavor));
        }
        await warcraftRedisProxy.SaveToRedis(Key(region, flavor), new RatedCharacterList(now, characters), Lifetime);
        memoryCache.Remove(MemoryKey(region, flavor));
        logger.LogInformation("Guild rankings for {Flavor} {Region}: {Characters} rated characters, {InGuild} of them in a guild",
            flavor, region, characters.Count, characters.Count(c => c.Guild != null));
    }

    //the characters with a cached profile, or known from last time
    private async Task<List<RatedCharacter>> Read(PvpLeaderboardEntry[] entries, Dictionary<int, List<GuildRating>> ratings, Dictionary<int, RatedCharacter> before,
        DateTimeOffset now, string region, GameFlavor flavor)
    {
        var db = redis.GetDatabase();
        var ns = warcraftRedisProxy.GetProfileRegion(region, flavor);
        var profileKeys = entries.Select(e => (RedisKey)WarcraftRedisProxy.VersionedKey("GetCharacter" + e.Character.Realm.Slug + e.Character.Name.ToLower() + ns)).ToArray();
        var altKeys = entries.Select(e => (RedisKey)WarcraftRedisProxy.AltKeyOf(e.Character.Realm.Slug, e.Character.Name, region, flavor)).ToArray();
        var profiles = await db.StringGetAsync(profileKeys);
        var alts = await db.StringGetAsync(altKeys);
        //a classic profile doesn't have the spec, so the sync keeps it on its own
        var specs = new RedisValue[entries.Length];
        if (flavor != GameFlavor.Retail)
        {
            specs = await db.StringGetAsync(entries.Select(e => (RedisKey)WarcraftRedisProxy.VersionedKey(
                flavor.KeyPrefix() + "characterSpecName" + e.Character.Name.ToLower() + e.Character.Realm.Slug + region)).ToArray());
        }

        var characters = new List<RatedCharacter>();
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i].Character;
            before.TryGetValue(entry.Id, out var last);
            var profile = RedisCompression.Unpack<CharacterProfileSummary>(profiles[i]);
            GuildName? guild = null;
            var className = "";
            var seenAt = now;
            if (profile?.CharacterClass?.Name != null)
            {
                className = profile.CharacterClass.Name;
                guild = GuildOf(profile);
            }
            else if (last != null && now - last.SeenAt < GuildLifetime)
            {
                className = last.ClassName;
                guild = last.Guild;
                seenAt = last.SeenAt;
            }
            else
            {
                continue;
            }
            //a character without an alt key is a person of their own
            var person = "id-" + entry.Id;
            if (alts[i].HasValue)
            {
                person = alts[i].ToString();
            }
            else if (last != null)
            {
                person = last.Person;
            }
            var specName = profile?.ActiveSpec?.Name ?? "";
            if (flavor != GameFlavor.Retail)
            {
                specName = RedisCompression.Unpack<string>(specs[i]) ?? "";
            }
            if (specName == "" && last != null)
            {
                specName = last.SpecName;
            }
            characters.Add(new RatedCharacter
            {
                Id = entry.Id,
                Name = entry.Name,
                RealmSlug = entry.Realm.Slug,
                ClassName = className,
                SpecName = specName,
                Person = person,
                Guild = guild,
                SeenAt = seenAt,
                Ratings = GuildScoring.BestPerBracket(ratings[entry.Id]),
            });
        }
        return characters;
    }

    //the guild's slug is only in its link: .../data/wow/guild/area-52/some-guild?namespace=...
    private static GuildName? GuildOf(CharacterProfileSummary profile)
    {
        var guild = profile.Guild;
        var link = guild?.Key?.Href?.ToString();
        if (guild?.Name == null || guild.Realm?.Slug == null || link == null)
        {
            return null;
        }
        var slug = Uri.UnescapeDataString(link.Split('?')[0].TrimEnd('/').Split('/')[^1]).ToLowerInvariant();
        return new GuildName(guild.Name, slug, guild.Realm.Slug, guild.Realm.Name ?? guild.Realm.Slug, guild.Faction?.Type ?? "");
    }
}
