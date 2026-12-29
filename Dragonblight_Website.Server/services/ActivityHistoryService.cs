using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;

//the activity page's longer periods. Redis keeps a day of activity, so these come from the rating history
public class ActivityHistoryService(RatingHistoryService ratingHistory, IWarcraftRedisProxy warcraftRedisProxy, IMemoryCache memoryCache, IConnectionMultiplexer redis)
{
    //the history only grows when a ladder syncs, hours apart
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    //how long the ladder is kept, and anything made from one that is still filling up
    private static readonly TimeSpan LadderLifetime = TimeSpan.FromSeconds(30);

    //the last whole ladder stays for as long as someone looks at it, to stand in while the next sync fills it again
    private static readonly TimeSpan CompleteLifetime = TimeSpan.FromHours(12);

    //Everyone on a ladder by ActivityWindow.PlayerKey, and the class each of them is filed under
    private record Ladder(Dictionary<string, PvpLeaderboardEntry> Standings, Dictionary<string, string> Classes, bool Synced);

    //a row per player, highest rating first. "classes" is the class filter, or null for everyone
    public async Task<List<ActivityRow>> Rows(string bracket, string region, List<string>? classes, TimeSpan period, GameFlavor flavor)
    {
        var perSpec = ActivityWindow.IsPerSpec(bracket);
        var since = DateTime.Now - period;
        var ladderKey = $"{flavor.KeyPrefix()}{bracket}_{region}";
        var season = await warcraftRedisProxy.GetSeason(region, flavor);
        var ladder = await Shared($"ActivityLadder:{ladderKey}", LadderLifetime, () => ReadLadder(bracket, region, season, flavor));
        var lifetime = Lifetime;
        if (!ladder.Synced)
        {
            lifetime = LadderLifetime;
        }
        //the longest period holds the shorter ones, except the month
        var length = ActivityWindow.LongestPeriod;
        if (period > length)
        {
            length = period;
        }
        var saved = await Shared($"ActivityHistory:{ladderKey}:{length.TotalDays}", lifetime, () => Changes(bracket, region, season, ladder.Standings, length, flavor));
        var latest = (await warcraftRedisProxy.GetBracketActivityPage(bracket, region, flavor)).OfType<PlayerActivity>();
        IEnumerable<HistoryChange> changes = ActivityHistory.WithLatest(saved, latest, perSpec);
        if (classes != null)
        {
            var picked = Picked(ladder, classes);
            changes = changes.Where(c => picked.Contains(ActivityWindow.PlayerKey(c.NewPlayer.Character.Id, c.Spec, perSpec)));
        }
        return ActivityWindow.Day(ActivityHistory.Within(changes, since), ladder.Standings, perSpec, since);
    }

    //the players of these classes. A class can come with a spec, as "Hunter:Survival"
    private static HashSet<string> Picked(Ladder ladder, List<string> classes)
    {
        var filters = classes.ToHashSet();
        var picked = new HashSet<string>();
        foreach (var (player, className) in ladder.Classes)
        {
            var spec = (ladder.Standings[player] as ClassLadderEntry)?.Spec;
            if (filters.Contains(className) || filters.Contains(className + ":" + spec))
            {
                picked.Add(player);
            }
        }
        return picked;
    }

    //Lazy so requests that arrive while it is loading wait on the same load instead of each starting one
    private async Task<T> Shared<T>(string key, TimeSpan lifetime, Func<Task<T>> load)
    {
        var shared = memoryCache.GetOrCreate(key, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = lifetime;
            return new Lazy<Task<T>>(load);
        })!;
        try
        {
            return await shared.Value;
        }
        catch
        {
            //a failed load is not kept, so the next request tries again
            memoryCache.Remove(key);
            throw;
        }
    }

    //A sync empties the class lists and refills them player by player. Until it is done, the players it hasn't reached yet
    //are taken from the last whole ladder. Without one, right after a start, they stand where their last change left them.
    private async Task<Ladder> ReadLadder(string bracket, string region, int season, GameFlavor flavor)
    {
        //a season's own, or last season's ratings would show until the new one's first sync is done
        var completeKey = $"ActivityCompleteLadder:{flavor.KeyPrefix()}{bracket}_{region}_{season}";
        var perSpec = ActivityWindow.IsPerSpec(bracket);
        var standings = new Dictionary<string, PvpLeaderboardEntry>();
        var classes = new Dictionary<string, string>();
        foreach (var wowClass in await warcraftRedisProxy.GetPlayableClasses(region, flavor))
        {
            foreach (var player in (await warcraftRedisProxy.CachedClassCharacters(region, wowClass.Name, bracket, flavor)).OfType<ClassLadderEntry>())
            {
                var matches = player.SeasonMatchStatistics;
                if (player.Character == null || matches == null)
                {
                    continue;
                }
                var key = ActivityWindow.PlayerKey(player.Character.Id, player.Spec, perSpec);
                //the history has wins and losses but not games played, so games are counted the same way on both sides
                if (standings.TryAdd(key, player with { SeasonMatchStatistics = matches with { Played = matches.Won + matches.Lost } }))
                {
                    classes[key] = wowClass.Name;
                }
            }
        }

        memoryCache.TryGetValue(completeKey, out Ladder? complete);
        if (complete != null && complete.Classes.Values.Distinct().Except(classes.Values).Any())
        {
            //a sync empties the lists just before it says it has begun
            await Task.Delay(1000);
        }
        //asked after the lists were read: a sync that began meanwhile has emptied some of them
        if (await IsSynced(bracket, region, flavor))
        {
            var ladder = new Ladder(standings, classes, true);
            memoryCache.Set(completeKey, ladder, new MemoryCacheEntryOptions { SlidingExpiration = CompleteLifetime });
            return ladder;
        }
        if (complete != null)
        {
            foreach (var (key, className) in complete.Classes)
            {
                if (standings.TryAdd(key, complete.Standings[key]))
                {
                    classes[key] = className;
                }
            }
        }
        return new Ladder(standings, classes, false);
    }

    //the progress CharacterCacheService writes, from 0 to 1
    private async Task<bool> IsSynced(string bracket, string region, GameFlavor flavor)
    {
        var status = await redis.GetDatabase().StringGetAsync(flavor.KeyPrefix() + bracket + region + "SyncStatus");
        return decimal.TryParse(status.ToString(), out var percent) && percent >= 1;
    }

    private async Task<List<HistoryChange>> Changes(string bracket, string region, int season, Dictionary<string, PvpLeaderboardEntry> standings, TimeSpan length, GameFlavor flavor)
    {
        var since = DateTimeOffset.UtcNow - length;
        var perSpec = ActivityWindow.IsPerSpec(bracket);
        var specs = new Dictionary<string, string>();
        if (perSpec)
        {
            specs = (await warcraftRedisProxy.GetLadderBrackets(region, flavor))
                .Where(l => l.SpecName != null && l.Slug.StartsWith(bracket.Split('-')[0] + "-"))
                .ToDictionary(l => l.Slug, l => l.SpecName!);
        }
        if (!bracket.EndsWith("-overall"))
        {
            var (before, during) = await ratingHistory.GetPoints(flavor, region, [bracket], season, since);
            return ActivityHistory.Changes(before, during, standings, perSpec, specs);
        }
        var perLadder = await ratingHistory.GetPoints(flavor, region, specs.Keys.ToArray(), season, since);
        var overall = await ratingHistory.GetPoints(flavor, region, [bracket], season, since);
        return ActivityHistory.Changes(perLadder.Before, perLadder.During, standings, perSpec, specs, [.. overall.Before, .. overall.During]);
    }
}
