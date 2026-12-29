using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;

//Rating changes seen between ladder syncs, per player and per bracket. Redis only - nothing here
//calls Blizzard; the background sync feeds it.
partial class WarcraftRedisProxy
{
    public async Task InsertToBracketActivityPage(string bracket, string region, PvpLeaderboardEntry oldPlayer, PvpLeaderboardEntry newPlayer, string specName, GameFlavor flavor)
    {
        PlayerActivity newPlayerActivity =  PlayerActivityHelper.NewPlayerActivity(oldPlayer, newPlayer, specName);
        var db = redis.GetDatabase();
        await db.ListRightPushAsync(flavor.KeyPrefix() + "actvity" + bracket + region, JsonSerializer.Serialize(newPlayerActivity));
    }
    public async Task BracketPlayerExpiration(string bracket, string region, GameFlavor flavor = GameFlavor.MistsClassic)
    {
        var db = redis.GetDatabase(); //var to redis database
        string keyAndRegion = flavor.KeyPrefix() + "actvity" + bracket + region;
        var expiredPlayers = await GetBracketActivityPage(bracket, region, flavor);
        int c = 0;
        foreach (var expiredPlayer in expiredPlayers)
        {
            if (expiredPlayer == null || (DateTime.Now - expiredPlayer!.NewPlayer.Time) > ActivityWindow.Length)
            {
                c++;
            }
        }
        if (c > 0)
        {
            await db.ListTrimAsync(keyAndRegion, c, -1);
        }
    }
    public async Task<IEnumerable<PlayerActivity?>> GetBracketActivityPage(string bracket, string region, GameFlavor flavor)
    {
        var db = redis.GetDatabase(); //var to redis database
        string keyAndRegion = flavor.KeyPrefix() + "actvity" + bracket + region;
        var ladder = await db.ListRangeAsync(keyAndRegion);
        //convert player to pvpleaderboardentry (for our filtered list of strings)
        return ladder.Where(p => p.HasValue).Select(player =>
        {
            //deserialized out of json to become an object.
            return JsonSerializer.Deserialize<PlayerActivity>(player!.ToString());
        }).Where(p => p != null && p.NewPlayer != null && p.OldPlayer != null).ToList();
    }
    public async Task<IEnumerable<PlayerActivity?>> GetBracketClassFilteredActivityPage(string bracket, string region, string characterClass, GameFlavor flavor)
    {
        var db = redis.GetDatabase(); //var to redis database
        var parts = characterClass.Split(':');
        var className = parts[0];
        var specName = parts.Length > 1 ? parts[1] : null;
        string keyAndRegion = flavor.KeyPrefix() + "activity" + bracket + "_" + className + "_" + region;
        var ladder = await db.ListRangeAsync(keyAndRegion);
        //convert player to pvpleaderboardentry (for our filtered list of strings)
        //and for each entry with a specName / no spec asked for we keep it

        return ladder.Where(p => p.HasValue).Select(player =>
        {
            //deserialized out of json to become an object.
            return JsonSerializer.Deserialize<PlayerActivity>(player!.ToString());
        }).Where(p => p != null && p.NewPlayer != null && p.OldPlayer != null)
        .Where(p => specName == null || p!.Spec == specName)
    .ToList();
    }

    //Where everyone on a ladder stands now, by ActivityWindow.PlayerKey. Read from the class filter's lists, which have
    //every player with their rank and spec, change when a profile is refreshed, and are far smaller than the combined
    //ladder. Kept in memory as long as that ladder is.
    public async Task<IReadOnlyDictionary<string, PvpLeaderboardEntry>> GetCurrentStandings(string bracket, string region, GameFlavor flavor)
    {
        var memoryKey = StandingsMemoryKey(bracket, region, flavor);
        var load = memoryCache.GetOrCreate(memoryKey, entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CombinedLadderLifetime;
            return new Lazy<Task<Dictionary<string, PvpLeaderboardEntry>>>(() => ReadStandings(bracket, region, flavor));
        })!;
        try
        {
            return await load.Value;
        }
        catch
        {
            //a failed read is not kept, so the next request tries Redis again
            memoryCache.Remove(memoryKey);
            throw;
        }
    }

    private static string StandingsMemoryKey(string bracket, string region, GameFlavor flavor)
        => "Standings:" + flavor.KeyPrefix() + bracket + "_" + region;

    private async Task<Dictionary<string, PvpLeaderboardEntry>> ReadStandings(string bracket, string region, GameFlavor flavor)
    {
        var standings = new Dictionary<string, PvpLeaderboardEntry>();
        var perSpec = ActivityWindow.IsPerSpec(bracket);
        foreach (var wowClass in await GetPlayableClasses(region, flavor))
        {
            foreach (var entry in await CachedClassCharacters(region, wowClass.Name, bracket, flavor))
            {
                if (entry is ClassLadderEntry player && player.Character != null)
                {
                    standings.TryAdd(ActivityWindow.PlayerKey(player.Character.Id, player.Spec, perSpec), player);
                }
            }
        }
        return standings;
    }

    public async Task InsertActivityCacheClassCharacter(string bracket, PvpLeaderboardEntry oldPlayer, PvpLeaderboardEntry newPlayer, CharacterProfileSummary characterClass, string specName, string region, GameFlavor flavor)
    //these all return a string, allowing us to connect ed to cachedclasscharacters function
    {        
        if (oldPlayer == null) { return; }
        if (newPlayer == null) { return; }
        if (region == null) { return; }
        if (bracket == null) { return; }
        if (characterClass == null) { return; }
        if (characterClass.CharacterClass == null) { return; }
        PlayerActivity newPlayerActivity =  PlayerActivityHelper.NewPlayerActivity(oldPlayer, newPlayer, specName);
        string key = flavor.KeyPrefix() + "activity" + bracket + "_" + characterClass.CharacterClass.Name + "_" + region;
        var db = redis.GetDatabase(); //var to redis database
        //looks at a player, finds the correct data and puts it inside the key values, then goes inside of sectioned list of data
        var serializedPlayer = JsonSerializer.Serialize(newPlayerActivity);
        await db.ListRemoveAsync(key, serializedPlayer);
        await db.ListRightPushAsync(key, serializedPlayer);
    }
    public async Task BracketClassPlayerExpiration(string bracket, string region, string characterClass, GameFlavor flavor)
    {
        var db = redis.GetDatabase(); //var to redis database
        string keyAndRegion = flavor.KeyPrefix() + "activity" + bracket + "_" + characterClass + "_" + region;
        var expiredPlayers = await GetBracketClassFilteredActivityPage(bracket, region, characterClass, flavor);
        int c = 0;
        foreach (var expiredPlayer in expiredPlayers)
        {
            if (DateTime.Now - expiredPlayer!.NewPlayer.Time > ActivityWindow.Length)
            {
                c++;
            }
        }
        if (c > 0)
        {
            await db.ListTrimAsync(keyAndRegion, c, -1);
        }
    }
}
