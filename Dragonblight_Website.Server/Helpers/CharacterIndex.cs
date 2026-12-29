using System.Globalization;
using System.Text;

namespace Dragonblight_Website.Server.Helpers;

//a character someone has looked up or who was on a ladder, as it is written in the CachedCharacters list.
//Rating is the best that is known of them, their experience included, and 0 without one
public readonly record struct IndexedCharacter(string Name, string Realm, string Namespace, int Rating);

//The characters of one version, sorted by their plain name, so a search only looks at the names that start with what was typed.
//Built once from the CachedCharacters list, and never changed after.
public class CharacterIndex
{
    //"name,realm" in plain letters, sorted. The other two arrays are in the same order
    private readonly string[] _keys;
    private readonly IndexedCharacter[] _characters;
    //the place in the list, where the ones looked up last are at the end
    private readonly int[] _places;

    //Letters typed with alt codes that have no accent to strip, mapped to the plain letters people type instead
    private static readonly Dictionary<char, string> PlainLetters = new()
    {
        ['ð'] = "d", ['đ'] = "d", ['ø'] = "o", ['ł'] = "l", ['ı'] = "i",
        ['æ'] = "ae", ['œ'] = "oe", ['þ'] = "th", ['ß'] = "b",
        //the Greek s at the end of a word, whose capital is the same as the other's
        ['ς'] = "σ",
    };

    //an old entry can have a region that isn't one
    private static readonly HashSet<string> Regions = ["us", "eu", "kr", "tw"];

    public int Count => _keys.Length;

    public static string Entry(string name, string realm, string ns) => name.ToLowerInvariant() + "," + realm.ToLowerInvariant() + "," + ns;

    //entries are "name,realm-slug,namespace", and so are the ratings' keys
    public CharacterIndex(IReadOnlyList<string> entries, IReadOnlyDictionary<string, int> ratings)
    {
        var seen = new HashSet<string>(entries.Count);
        var keys = new List<string>(entries.Count);
        var characters = new List<IndexedCharacter>(entries.Count);
        var places = new List<int>(entries.Count);
        //the same few hundred realms and namespaces over and over, kept once each
        var realms = new Dictionary<string, (string Slug, string Plain)>();
        var namespaces = new Dictionary<string, string>();
        //from the end, so a character in the list twice keeps its latest place
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var parts = entries[i].Split(',');
            if (parts.Length != 3 || parts[0] == "" || !Regions.Contains(RegionHelper.SimplifyRegion(parts[2])) || !seen.Add(entries[i]))
            {
                continue;
            }
            if (!realms.TryGetValue(parts[1], out var realm))
            {
                realm = (parts[1], PlainRealm(parts[1]));
                realms[parts[1]] = realm;
            }
            if (!namespaces.TryGetValue(parts[2], out var ns))
            {
                ns = parts[2];
                namespaces[ns] = ns;
            }
            keys.Add(PlainName(parts[0]) + "," + realm.Plain);
            characters.Add(new IndexedCharacter(parts[0], realm.Slug, ns, ratings.GetValueOrDefault(entries[i])));
            places.Add(i);
        }
        _keys = keys.ToArray();
        var order = Enumerable.Range(0, _keys.Length).ToArray();
        Array.Sort(_keys, order, StringComparer.Ordinal);
        _characters = order.Select(i => characters[i]).ToArray();
        _places = order.Select(i => places[i]).ToArray();
    }

    //The characters whose name starts with what was typed, "Name" or "Name-Realm": the exact name first, then the highest rated, then the ones looked up last
    public List<(IndexedCharacter Character, bool IsExact)> Find(string search, int limit)
    {
        var dash = search.IndexOf('-');
        var typedName = search;
        if (dash >= 0)
        {
            typedName = search[..dash];
        }
        var name = PlainName(typedName.Trim());
        if (name == "" || limit <= 0)
        {
            return [];
        }
        var exact = name + ",";
        var prefix = name;
        if (dash >= 0)
        {
            prefix = exact + PlainRealm(search[(dash + 1)..]);
        }

        var first = Array.BinarySearch(_keys, prefix, StringComparer.Ordinal);
        if (first < 0)
        {
            first = ~first;
        }
        //the same key can be there several times, one a region, and the search can land on any of them
        while (first > 0 && _keys[first - 1].StartsWith(prefix, StringComparison.Ordinal))
        {
            first--;
        }
        var matches = new List<(int Index, bool IsExact)>();
        for (var i = first; i < _keys.Length && _keys[i].StartsWith(prefix, StringComparison.Ordinal); i++)
        {
            matches.Add((i, _keys[i].StartsWith(exact, StringComparison.Ordinal)));
        }
        return matches.OrderByDescending(m => m.IsExact)
            .ThenByDescending(m => _characters[m.Index].Rating)
            .ThenByDescending(m => _places[m.Index])
            .Take(limit)
            .Select(m => (_characters[m.Index], m.IsExact))
            .ToList();
    }

    //lowercase, without accents, and with alt-code letters as plain ones
    public static string PlainName(string text)
    {
        if (IsPlain(text))
        {
            return text;
        }
        var builder = new StringBuilder(text.Length);
        foreach (var letter in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(letter) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }
            //only once the accent is off: "İ" has no lowercase of its own here
            var c = char.ToLowerInvariant(letter);
            if (PlainLetters.TryGetValue(c, out var plain))
            {
                builder.Append(plain);
            }
            else
            {
                builder.Append(c);
            }
        }
        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    //Only the letters and digits, so "Moon Guard", "moon-guard" and "moonguard" are the same realm
    private static string PlainRealm(string text) => string.Concat(PlainName(text).Where(char.IsLetterOrDigit));

    private static bool IsPlain(string text)
    {
        foreach (var c in text)
        {
            if (!char.IsAsciiLetterLower(c))
            {
                return false;
            }
        }
        return true;
    }
}
