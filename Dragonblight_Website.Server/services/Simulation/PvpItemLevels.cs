using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dragonblight_Website.Server.Simulation;

//An item's level in PvP: the highest PvP floor among its bonus ids, or its own level if that is higher. The rule and the
//source are the client's (helpers/pvpItemLevel.ts), which explains why each bonus id is looked up on its own.
public partial class PvpItemLevels(IWarcraftRedisProxy cache, IHttpClientFactory clients)
{
    public const string ClientName = "WowheadTooltips";
    private static readonly TimeSpan KeptFor = TimeSpan.FromDays(30);

    [GeneratedRegex(@"increases item level to (?:a minimum of )?(\d+) in arenas", RegexOptions.IgnoreCase)]
    private static partial Regex FloorLine();

    public static int FloorIn(string tooltip)
    {
        var match = FloorLine().Match(tooltip);
        if (!match.Success)
        {
            return 0;
        }
        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    //Fails when a floor can't be looked up: a sim at the wrong item level would be kept for a day
    public async Task<Dictionary<string, SimItem>> AtPvpLevel(IReadOnlyDictionary<string, SimItem> items, CancellationToken stop)
    {
        var floors = new Dictionary<int, int>();
        var lookups = items.Values.SelectMany(i => i.BonusIds.Select(b => (Bonus: b, Item: i.Id))).DistinctBy(l => l.Bonus);
        foreach (var batch in lookups.Chunk(6))
        {
            var found = await Task.WhenAll(batch.Select(l => Floor(l.Bonus, l.Item, stop)));
            for (var i = 0; i < batch.Length; i++)
            {
                floors[batch[i].Bonus] = found[i];
            }
        }
        return items.ToDictionary(i => i.Key, i => i.Value with
        {
            Level = i.Value.BonusIds.Select(b => floors[b]).Append(i.Value.Level).Max()
        });
    }

    private async Task<int> Floor(int bonus, int itemId, CancellationToken stop)
    {
        var key = cache.ExternalVersionedKey("PvpFloor-" + bonus.ToString(CultureInfo.InvariantCulture));
        var known = await cache.GetRedisData<int?>(key);
        if (known != null)
        {
            return known.Value;
        }
        var address = string.Create(CultureInfo.InvariantCulture, $"https://nether.wowhead.com/tooltip/item/{itemId}?dataEnv=1&locale=0&bonus={bonus}");
        using var response = await clients.CreateClient(ClientName).GetAsync(address, stop);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(stop));
        //an answer without a tooltip isn't one
        var tooltip = json.RootElement.GetProperty("tooltip").GetString() ?? throw new JsonException("Wowhead sent no tooltip");
        var floor = FloorIn(tooltip);
        await cache.SaveToRedis<int?>(key, floor, KeptFor);
        return floor;
    }
}
