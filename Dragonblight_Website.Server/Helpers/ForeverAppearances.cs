using System.Text.RegularExpressions;

//One item that has a look.
public class ForeverAppearanceItem
{
    public int id { get; set; }
    //null when neither the game files nor Blizzard name it
    public string? name { get; set; }
    //e.g. "EPIC"
    public string? quality { get; set; }
}

//One line of ForeverAppearances.tsv.
public class ForeverLook
{
    //the look's icon file, which is all its render URL needs, or "wowhead/" and the picture's name there
    //when Blizzard doesn't have it; "0" when it has none
    public string icon { get; init; } = "0";
    public (ForeverAppearanceItem item, int source)[] items { get; init; } = [];
}

//Which items have each Forever look, from the game's own files (tools/forever_appearances.py). Blizzard
//says which looks an account collected but not which items they came from, and its item search leaves
//out thousands of Forever's items.
public static class ForeverAppearances
{
    public static readonly Dictionary<int, ForeverLook> data = [];

    public static readonly string[] QualityOrder = ["POOR", "COMMON", "UNCOMMON", "RARE", "EPIC", "LEGENDARY", "ARTIFACT", "HEIRLOOM"];

    //the game's TransmogSourceTypeEnum: can't be collected, and not a valid look (developer and NPC items)
    private const int CantCollect = 6;
    private const int NotValidLook = 9;

    //names Blizzard's developers left in the game: "Monster - Sword, Short", "Cloaked Hood TEST", "[PH] Robe"
    private static readonly Regex DeveloperName = new(@"^(Monster - |Test |OLD)|\bTEST\b|\([Tt]est\)|\[(TMP|PH|DEP|DNT)\]|\(DNT\)|\bUNUSED\b|^Unused ");

    //look id, icon, then a column per item: "item id:quality:source:name". Without the file,
    //looks are named from Blizzard's item search alone.
    public static void Load(string path)
    {
        data.Clear();
        if (!File.Exists(path))
        {
            return;
        }
        foreach (var line in File.ReadLines(path))
        {
            var values = line.Split('\t');
            if (values.Length < 2 || !int.TryParse(values[0], out var lookId))
            {
                continue;
            }
            var items = new List<(ForeverAppearanceItem item, int source)>();
            foreach (var column in values.Skip(2))
            {
                //a name can hold a colon, so only the first three split
                var parts = column.Split(':', 4);
                if (parts.Length < 4 || !int.TryParse(parts[0], out var itemId) || !int.TryParse(parts[2], out var source))
                {
                    continue;
                }
                var item = new ForeverAppearanceItem { id = itemId };
                if (parts[3] != "")
                {
                    item.name = parts[3];
                }
                if (int.TryParse(parts[1], out var quality) && quality >= 0 && quality < QualityOrder.Length)
                {
                    item.quality = QualityOrder[quality];
                }
                items.Add((item, source));
            }
            data[lookId] = new ForeverLook { icon = values[1], items = items.ToArray() };
        }
    }

    //The game's items that hide a slot, and looks nothing names, which nobody could tell apart
    public static bool IsHidden(IReadOnlyCollection<ForeverAppearanceItem> items)
    {
        return items.All(item => item.name == null) || items.Any(item => item.name != null && item.name.StartsWith("Hidden ", StringComparison.OrdinalIgnoreCase));
    }

    //The items a player can have got a look from: the game file's and Blizzard's search's together, without
    //developer items. Blizzard doesn't say which of them the account owns, so all are listed; one the character
    //has on comes first, then the most ordinary. An item known only by number comes last, for its name to be
    //looked up: it can be the common one that everyone gets the look from.
    public static ForeverAppearanceItem[] ItemsOf(int lookId, IEnumerable<ForeverAppearanceItem> fromSearch, IReadOnlySet<int> worn)
    {
        var sources = new Dictionary<int, int>();
        var items = new Dictionary<int, ForeverAppearanceItem>();
        if (data.TryGetValue(lookId, out var look))
        {
            foreach (var (item, source) in look.items)
            {
                sources[item.id] = source;
                items[item.id] = item;
            }
        }
        //Blizzard's own name is in the region's language, so it wins
        foreach (var item in fromSearch)
        {
            items[item.id] = item;
        }
        var real = items.Values.Where(item => item.name == null || !DeveloperName.IsMatch(item.name)).ToList();
        //a few real items are marked as not valid looks (quiver arrows), so they count when nothing else is left
        var obtainable = real.Where(item => sources.GetValueOrDefault(item.id) is not (CantCollect or NotValidLook) || worn.Contains(item.id)).ToList();
        if (obtainable.Count == 0)
        {
            obtainable = real;
        }
        return obtainable
            .OrderBy(item => item.name == null)
            .ThenByDescending(item => worn.Contains(item.id))
            .ThenBy(item => Array.IndexOf(QualityOrder, item.quality))
            .ThenBy(item => item.id)
            .DistinctBy(item => (item.name ?? item.id.ToString(), item.quality))
            .ToArray();
    }
}
