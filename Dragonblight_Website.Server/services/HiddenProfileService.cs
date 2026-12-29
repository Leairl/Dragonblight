using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;

//Looks up a character Blizzard has no profile for in what the site has stored. It asks Blizzard for nothing.
public class HiddenProfileService(IWarcraftRedisProxy proxy, GuildRankingService guildRankings, RatingHistoryService ratingHistory,
    IMemoryCache memoryCache, ILogger<HiddenProfileService> logger)
{
    //reading a region's ladders takes about a second, so their names are kept for a while
    private static readonly TimeSpan MemoryLifetime = TimeSpan.FromMinutes(10);

    //null when nothing shows that the character exists
    public async Task<HiddenProfile?> Find(string server, string characterName, string region, GameFlavor flavor)
    {
        region = region.ToLowerInvariant();
        var name = HiddenProfiles.Key(server, characterName);
        try
        {
            var players = await OnLadders(region, flavor);
            if (!players.TryGetValue(name, out var player))
            {
                return null;
            }
            var identity = await proxy.GetCharacterIdentity(player.Id, region, flavor);
            if (!HiddenProfiles.StillNamed(player, identity))
            {
                return null;
            }
            var key = "HiddenProfile:" + flavor.KeyPrefix() + region + "-" + player.Id;
            if (memoryCache.TryGetValue<HiddenProfile>(key, out var known) && known != null)
            {
                return known;
            }
            return await WarcraftRedisProxy.FetchOnce(key, async () =>
            {
                var hidden = await Describe(player, region, flavor);
                memoryCache.Set(key, hidden, MemoryLifetime);
                return hidden;
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not look for a hidden profile");
            return null;
        }
    }

    private async Task<Dictionary<(string Realm, string Name), LadderPlayer>> OnLadders(string region, GameFlavor flavor)
    {
        var key = "LadderNames:" + flavor.KeyPrefix() + region;
        if (memoryCache.TryGetValue<Dictionary<(string Realm, string Name), LadderPlayer>>(key, out var known) && known != null)
        {
            return known;
        }
        return await WarcraftRedisProxy.FetchOnce(key, async () =>
        {
            var ns = proxy.GetDynamicRegion(region, flavor);
            //straight from Redis: the proxy's own methods would ask Blizzard for a ladder that has expired
            var index = await proxy.GetRedisData<PvpLeaderboardsIndex>(proxy.ExternalVersionedKey("getLeaderboardsIndex" + ns));
            var ladders = new Dictionary<string, PvpLeaderboard>();
            foreach (var ladder in index?.Leaderboards?.Select(l => l.Name) ?? [])
            {
                var leaderboard = await proxy.GetRedisData<PvpLeaderboard>(proxy.ExternalVersionedKey("getLeaderboard" + ladder + ns));
                if (leaderboard != null)
                {
                    ladders[ladder] = leaderboard;
                }
            }
            var players = HiddenProfiles.ByName(ladders);
            //nothing is kept when the ladders weren't there, so the next request looks again
            if (players.Count > 0)
            {
                memoryCache.Set(key, players, MemoryLifetime);
            }
            return players;
        });
    }

    private async Task<HiddenProfile> Describe(LadderPlayer player, string region, GameFlavor flavor)
    {
        var brackets = await proxy.GetRedisData<List<LadderBracket>>(
            proxy.ExternalVersionedKey("getLadderBrackets" + proxy.GetDynamicRegion(region, flavor))) ?? [];
        var rated = (await guildRankings.Get(region, flavor))?.Characters.GetValueOrDefault(player.Id);
        var hidden = HiddenProfiles.Describe(player, await StoredProfile(player, region, flavor), rated, brackets, await LastPlayed(player.Id, region, flavor));
        return hidden with { IsDeveloper = await proxy.IsDeveloperId(player.Id, region, flavor) };
    }

    //the profile a ladder was stored with, from before the player hid it. The spec ladders are the small ones, so they are read first
    private async Task<PvpCharacterSummary?> StoredProfile(LadderPlayer player, string region, GameFlavor flavor)
    {
        foreach (var ladder in player.Ladders.OrderBy(l => l.EndsWith("-overall")).ThenBy(l => !l.Contains('-')))
        {
            var rows = await proxy.GetPvpLeaderSummaries(ladder, region, flavor);
            var row = rows.FirstOrDefault(r => r?.charSummary != null && r.charSummary.Id == player.Id);
            if (row != null)
            {
                return row;
            }
        }
        return null;
    }

    private async Task<DateTimeOffset?> LastPlayed(int characterId, string region, GameFlavor flavor)
    {
        try
        {
            return await ratingHistory.GetLastPlayed(flavor, region, characterId);
        }
        catch (Exception ex)
        {
            //the page can do without it
            logger.LogWarning(ex, "Could not read when a hidden character last played");
            return null;
        }
    }
}
