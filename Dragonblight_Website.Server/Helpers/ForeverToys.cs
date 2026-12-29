//Which item each Forever toy is and its icon's name on Wowhead, from the game's own files (tools/forever_toys.py).
//Blizzard lists toys in characters' collections that its API then has no page for (Orb of Deception).
public static class ForeverToys
{
    public static readonly Dictionary<int, (int itemId, string icon)> data = [];

    //toy id, item id, icon name. Without the file, every toy is looked up at Blizzard.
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
            if (values.Length < 3 || !int.TryParse(values[0], out var toyId) || !int.TryParse(values[1], out var itemId))
            {
                continue;
            }
            data[toyId] = (itemId, values[2]);
        }
    }
}
