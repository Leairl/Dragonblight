using System.Globalization;

namespace Dragonblight_Website.Server.Simulation;

//Checks the secondary stats SimulationCraft gives an item against the ones Blizzard reports.
//
//Season tier pieces made out of another item keep that item's secondary stats, and neither the item id nor its bonus ids
//say which item it was: SimulationCraft gives them the set's own stats. Blizzard's stats are at the item's own level, while
//the sim runs at the PvP one, so the split between the stats is taken from Blizzard and the total from SimulationCraft.
public static class ItemStats
{
    private static readonly string[] Secondaries = ["crit_rating", "haste_rating", "mastery_rating", "versatility_rating"];
    private static readonly Dictionary<string, int> ModIds = new()
    {
        ["crit_rating"] = 32, ["haste_rating"] = 36, ["versatility_rating"] = 40, ["mastery_rating"] = 49
    };

    //what each secondary should be at the simulated level; null when there is nothing to go by
    public static Dictionary<string, int>? Expected(SimItem item, IReadOnlyDictionary<string, int> simulated)
    {
        var reported = item.Secondaries.Values.Sum();
        var total = Secondaries.Sum(s => simulated.GetValueOrDefault(s));
        if (reported <= 0 || total <= 0)
        {
            return null;
        }
        return item.Secondaries.Where(s => s.Value > 0)
            .ToDictionary(s => s.Key, s => (int)Math.Round((double)s.Value / reported * total));
    }

    //largest difference in one secondary stat, beyond what rounding explains
    public static int Difference(SimItem item, IReadOnlyDictionary<string, int> simulated)
    {
        var expected = Expected(item, simulated);
        if (expected == null)
        {
            return Math.Abs(item.Secondaries.Values.Sum() - Secondaries.Sum(s => simulated.GetValueOrDefault(s)));
        }
        var difference = Secondaries.Max(s => Math.Abs(expected.GetValueOrDefault(s) - simulated.GetValueOrDefault(s)));
        if (difference <= 2)
        {
            return 0;
        }
        return difference;
    }

    //Largest difference left in any stat of an item that was corrected. Its secondaries should be what the first look
    //at it asked for, and everything else should have stayed as it was.
    public static int Remaining(SimItem item, IReadOnlyDictionary<string, int> before, IReadOnlyDictionary<string, int> after)
    {
        var expected = Expected(item, before);
        if (expected == null)
        {
            return Difference(item, after);
        }
        var wanted = before.Where(s => !Secondaries.Contains(s.Key)).Concat(expected).ToDictionary(s => s.Key, s => s.Value);
        return wanted.Keys.Union(after.Keys).Max(s => Math.Abs(wanted.GetValueOrDefault(s) - after.GetValueOrDefault(s)));
    }

    //the options that correct an item, empty when SimulationCraft already has it right
    public static string Correction(SimItem item, IReadOnlyDictionary<string, int> simulated)
    {
        if (Difference(item, simulated) == 0)
        {
            return "";
        }
        var expected = Expected(item, simulated);
        if (expected == null)
        {
            //a crafted item with its chosen stats missing
            var chosen = item.Secondaries.Where(s => s.Value > 0).Select(s => ModIds[s.Key]).Order().ToList();
            if (chosen.Count == 0)
            {
                return "";
            }
            return ",crafted_stats=" + string.Join("/", chosen);
        }
        var stats = simulated.Where(s => !Secondaries.Contains(s.Key)).Concat(expected)
            .Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Value}{ShortName(s.Key)}")).ToList();
        if (item.Armor > 0)
        {
            stats.Add(string.Create(CultureInfo.InvariantCulture, $"{item.Armor}armor"));
        }
        return ",stats=" + string.Join("_", stats);
    }

    //stats are separated by underscores, so the names can't have one: speed_rating isn't readable there
    private static string ShortName(string stat)
    {
        return stat switch
        {
            "versatility_rating" => "vers",
            "speed_rating" => "runspeed",
            _ => stat.Replace("_rating", "").Replace("_", "")
        };
    }
}
