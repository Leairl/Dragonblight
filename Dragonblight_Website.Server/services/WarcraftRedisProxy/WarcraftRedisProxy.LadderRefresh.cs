using System.Collections.Concurrent;
using System.Text.Json;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using StackExchange.Redis;

//Bringing one character's ladder rows up to date when their profile is refreshed, between syncs.
//Only the stored rankings change. Blizzard's own ladder copy (GetLeaderboard) is left alone: the next sync
//compares against it to find who played, for the activity page and the rating history.
partial class WarcraftRedisProxy
{
    //A character's rating in one bracket as their profile gave it
    public record RefreshedRating(int CharacterId, string Spec, int Rating, SeasonMatchStatistics Matches, PvpTierReferenceWithoutName? Tier, int Season);

    //Kept past the next sync or two: Blizzard's ladders can be older than the profile the refresh read
    private static readonly TimeSpan RefreshedRatingLifetime = TimeSpan.FromHours(6);

    //rows are read in parts, so the small reads sharing the connection aren't stuck behind a whole ladder
    private const int LadderReadSize = 500;

    //two refreshes moving rows on the same ladder at once would write over each other
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> LadderLocks = new();

    private static string CombinedLadderKey(string bracket, string region, GameFlavor flavor)
        => flavor.KeyPrefix() + bracket + "_" + region + "_LADDER_COMBINED";

    private static string RefreshedRatingsKey(string bracket, string region, GameFlavor flavor)
        => VersionedKey(flavor.KeyPrefix() + "RefreshedRatings_" + bracket + "_" + region);

    private static bool IsSoloBracket(string bracket)
        => bracket.StartsWith("shuffle") || bracket.StartsWith("blitz");

    //Puts a refreshed character's new profile and ratings on every ladder they are on
    public async Task UpdateCharacterOnLadders(string server, string characterName, string region, GameFlavor flavor)
    {
        var profile = await GetCharSummary(server, characterName, region, flavor);
        if (profile == null || profile.Id == 0)
        {
            return;
        }
        //by id, so another spelling of the name can't have the same ladders rewritten again
        var recent = flavor.KeyPrefix() + "LadderRefresh-" + region + "-" + profile.Id;
        if (!await redis.GetDatabase().StringSetAsync(recent, "1", TimeSpan.FromMinutes(3), When.NotExists))
        {
            return;
        }
        var specName = await GetCharacterSpecName(server, characterName, region, flavor);
        var season = await GetSeason(region, flavor);
        foreach (var bracket in flavor.Brackets())
        {
            await RefreshOnLadders(server, characterName, bracket, [bracket], "", profile, specName, season, region, flavor);
        }
        if (flavor != GameFlavor.Retail)
        {
            return;
        }
        //Shuffle and Blitz have a rating per spec, on that spec's ladder and on the overall one
        var specBrackets = (await GetLadderBrackets(region, flavor))
            .Where(b => !string.IsNullOrEmpty(b.SpecName) && b.ClassName == profile.CharacterClass?.Name);
        foreach (var specBracket in specBrackets)
        {
            await RefreshOnLadders(server, characterName, specBracket.Slug, [specBracket.Slug, specBracket.Ladder + "-overall"],
                LadderNames.BracketName(specBracket.SpecName), profile, specName, season, region, flavor);
        }
    }

    private async Task RefreshOnLadders(string server, string characterName, string ratingBracket, string[] ladders, string spec,
        CharacterProfileSummary profile, string specName, int season, string region, GameFlavor flavor)
    {
        try
        {
            var stats = await GetPvpBracketRating(server, characterName, ratingBracket, region, flavor);
            var refreshed = ToRefreshedRating(stats, ratingBracket, profile.Id, spec, season);
            //never played this spec's ladder, so there is no row to look for
            if (refreshed == null && spec != "")
            {
                return;
            }
            foreach (var ladder in ladders)
            {
                if (refreshed != null)
                {
                    var key = RefreshedRatingsKey(ladder, region, flavor);
                    var db = redis.GetDatabase();
                    await db.HashSetAsync(key, profile.Id + ":" + spec, JsonSerializer.Serialize(refreshed));
                    await db.KeyExpireAsync(key, RefreshedRatingLifetime);
                }
                await UpdateLadderRow(ladder, region, flavor, profile.Id, spec, refreshed, profile, specName);
            }
        }
        catch (Exception ex)
        {
            //one bracket failing doesn't stop the others
            logger.LogError(ex, "Error updating the {Bracket} ladder after a refresh", ratingBracket);
        }
    }

    private static RefreshedRating? ToRefreshedRating(CharacterPvpBracketStatistics? stats, string bracket, int characterId, string spec, int season)
    {
        if (stats == null || stats.Rating <= 0 || stats.Season?.Id != season)
        {
            return null;
        }
        var matches = stats.SeasonMatchStatistics;
        if (bracket.StartsWith("shuffle"))
        {
            //the Shuffle ladders count rounds, six to a match
            matches = stats.SeasonRoundStatistics;
        }
        if (matches == null)
        {
            return null;
        }
        var counts = new SeasonMatchStatistics { Played = matches.Played, Won = matches.Won, Lost = matches.Lost };
        return new RefreshedRating(characterId, spec, stats.Rating, counts, stats.Tier, season);
    }

    //After a sync has rebuilt a ladder: puts back the refreshed ratings Blizzard's ladder hasn't caught up with.
    //This also covers a refresh made while the ladder was being rebuilt.
    public async Task ReapplyRefreshedRatings(string bracket, string region, GameFlavor flavor)
    {
        var db = redis.GetDatabase();
        var saved = await db.HashGetAllAsync(RefreshedRatingsKey(bracket, region, flavor));
        if (saved.Length == 0)
        {
            return;
        }
        var season = await GetSeason(region, flavor);
        foreach (var field in saved)
        {
            var refreshed = JsonSerializer.Deserialize<RefreshedRating>(field.Value.ToString());
            if (refreshed != null && refreshed.Season == season)
            {
                await UpdateLadderRow(bracket, region, flavor, refreshed.CharacterId, refreshed.Spec, refreshed, null, null);
            }
        }
    }

    private async Task<bool> LadderIsSynced(string bracket, string region, GameFlavor flavor)
    {
        var status = await redis.GetDatabase().StringGetAsync(flavor.KeyPrefix() + bracket + region + "SyncStatus");
        return decimal.TryParse(status.ToString(), out var percent) && percent >= 1;
    }

    //Rewrites one character's row, moves it to where their rating belongs and shifts the ranks they passed
    private async Task UpdateLadderRow(string bracket, string region, GameFlavor flavor, int characterId, string spec,
        RefreshedRating? refreshed, CharacterProfileSummary? profile, string? specName)
    {
        var key = CombinedLadderKey(bracket, region, flavor);
        var ladderLock = LadderLocks.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await ladderLock.WaitAsync();
        try
        {
            //a sync is filling this ladder from the top, and it reapplies the refreshed ratings when it is done
            if (!await LadderIsSynced(bracket, region, flavor))
            {
                return;
            }
            var db = redis.GetDatabase();
            var stored = new List<RedisValue>();
            while (true)
            {
                var part = await db.ListRangeAsync(key, stored.Count, stored.Count + LadderReadSize - 1);
                stored.AddRange(part);
                if (part.Length < LadderReadSize)
                {
                    break;
                }
            }
            var rows = stored.Select(value => RedisCompression.Unpack<PvpCharacterSummary>(value)).ToList();
            //by id, so a renamed character's row is still found and whoever took the old name isn't mistaken for them.
            //The overall Shuffle and Blitz ladders have a row per spec
            var index = rows.FindIndex(row => row?.PvpEntry?.Character?.Id == characterId
                && (!bracket.EndsWith("-overall") || LadderNames.BracketName(row.spec) == spec));
            if (index < 0 || rows.Any(row => row?.PvpEntry == null))
            {
                return;
            }

            var row = rows[index]!;
            var oldEntry = row.PvpEntry;
            var newEntry = oldEntry;
            //a profile with fewer games than the ladder is the older of the two
            if (refreshed != null && refreshed.Matches.Played >= (oldEntry.SeasonMatchStatistics?.Played ?? 0))
            {
                newEntry = oldEntry with { Rating = refreshed.Rating, SeasonMatchStatistics = refreshed.Matches, Tier = refreshed.Tier ?? oldEntry.Tier };
            }
            if (newEntry == oldEntry && profile == null)
            {
                return;
            }

            rows.RemoveAt(index);
            var newIndex = index;
            if (newEntry.Rating != oldEntry.Rating)
            {
                var others = rows.Select(r => new LadderMove.Place(r!.PvpEntry.Rating, r.PvpEntry.Rank)).ToList();
                var place = LadderMove.Find(others, oldEntry.Rating, newEntry.Rating);
                newIndex = place.Index;
                newEntry = newEntry with { Rank = place.Rank };
            }
            var newSpec = row.spec;
            //a Shuffle or Blitz row's spec is the ladder it is on, not the spec the character is in now
            if (!IsSoloBracket(bracket) && !string.IsNullOrEmpty(specName))
            {
                newSpec = specName;
            }
            rows.Insert(newIndex, new PvpCharacterSummary { PvpEntry = newEntry, charSummary = profile ?? row.charSummary, spec = newSpec });

            var write = db.CreateTransaction();
            //nothing is written if a sync cleared the ladder since it was read
            write.AddCondition(Condition.ListLengthEqual(key, stored.Count));
            write.AddCondition(Condition.ListIndexEqual(key, index, stored[index]));
            var first = Math.Min(index, newIndex);
            var last = Math.Max(index, newIndex);
            for (var i = 0; i < rows.Count; i++)
            {
                var current = rows[i]!;
                var shift = 0;
                if (i != newIndex)
                {
                    shift = LadderMove.Shift(current.PvpEntry.Rating, oldEntry.Rating, newEntry.Rating);
                }
                if (shift != 0)
                {
                    current = new PvpCharacterSummary
                    {
                        PvpEntry = current.PvpEntry with { Rank = current.PvpEntry.Rank + shift },
                        charSummary = current.charSummary,
                        spec = current.spec
                    };
                }
                if (shift != 0 || (i >= first && i <= last))
                {
                    _ = write.ListSetByIndexAsync(key, i, RedisCompression.Pack(current));
                }
            }
            await AddClassListChanges(write, bracket, region, flavor, oldEntry, newEntry, spec);
            await write.ExecuteAsync();
            memoryCache.Remove(CombinedLadderMemoryKey(bracket, region, flavor));
            memoryCache.Remove(StandingsMemoryKey(bracket, region, flavor));
        }
        finally
        {
            ladderLock.Release();
        }
    }

    //The class filter reads its own lists, one per class, each player with their rank on the whole ladder
    private async Task AddClassListChanges(ITransaction write, string bracket, string region, GameFlavor flavor,
        PvpLeaderboardEntry oldEntry, PvpLeaderboardEntry newEntry, string spec)
    {
        if (newEntry == oldEntry)
        {
            return;
        }
        var db = redis.GetDatabase();
        foreach (var wowClass in await GetPlayableClasses(region, flavor))
        {
            var key = flavor.KeyPrefix() + bracket + "_" + wowClass.Name + "_" + region;
            var stored = await db.ListRangeAsync(key);
            if (stored.Length == 0)
            {
                continue;
            }
            write.AddCondition(Condition.ListLengthEqual(key, stored.Length));
            for (var i = 0; i < stored.Length; i++)
            {
                var entry = JsonSerializer.Deserialize<ClassLadderEntry>(stored[i].ToString());
                if (entry == null)
                {
                    continue;
                }
                var changed = entry;
                if (entry.Character?.Id == oldEntry.Character.Id && (spec == "" || LadderNames.BracketName(entry.Spec) == spec))
                {
                    changed = entry with
                    {
                        Rating = newEntry.Rating,
                        Rank = newEntry.Rank,
                        SeasonMatchStatistics = newEntry.SeasonMatchStatistics,
                        Tier = newEntry.Tier
                    };
                }
                else
                {
                    changed = entry with { Rank = entry.Rank + LadderMove.Shift(entry.Rating, oldEntry.Rating, newEntry.Rating) };
                }
                if (changed != entry)
                {
                    _ = write.ListSetByIndexAsync(key, i, JsonSerializer.Serialize(changed));
                }
            }
        }
    }
}
