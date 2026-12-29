using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Dragonblight_Website.Server.Helpers;

//What a visitor may send as a region, a name, a bracket or a page. These end up in Blizzard's URLs and in Redis keys.
public static partial class RequestInput
{
    //a character's name is at most 12 letters, and "name-surname" and the longest realm fit too, accents typed apart included
    public const int MaxNameLength = 64;
    public const int MaxSearchLength = 100;
    //the pages ask for 50
    public const int MaxTake = 100;
    //far past the end of the longest ladder
    public const int MaxSkip = 1_000_000;
    //retail has 13 classes with 40 specs between them
    public const int MaxClasses = 60;
    public const int MaxFilterBytes = 16 * 1024;

    //letters of any alphabet with their accents, digits, and what realm names have between them: "Zul'jin", "Aggra (Português)"
    public static bool IsName(string value)
    {
        if (value.Length == 0 || value.Length > MaxNameLength)
        {
            return false;
        }
        foreach (var rune in value.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune) || " -_'’‘´`()".Contains(rune.ToString()))
            {
                continue;
            }
            if (Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark))
            {
                return false;
            }
        }
        return true;
    }

    //"3v3", "shuffle-overall", "blitz-deathknight-frost", and Blizzard's own "ARENA_3v3", "BATTLEGROUNDS" and "SHUFFLE"
    public static bool IsBracket(string value) => value.Length <= 48 && Bracket().IsMatch(value);

    //"Death Knight" or "Death Knight:Frost"
    public static bool IsClass(string? value) => value != null && value.Length <= 48 && ClassAndSpec().IsMatch(value);

    //what is typed in a search box only has to be short and readable
    public static bool IsSearch(string value) => value.Length <= MaxSearchLength && !value.Any(char.IsControl);

    public static bool IsPage(int skip, int take) => skip is >= 0 and <= MaxSkip && take is >= 1 and <= MaxTake;

    //the class filter with each entry once, or null when it isn't one
    public static List<string>? Classes(List<string> classes)
    {
        var distinct = classes.Distinct().ToList();
        if (distinct.Count > MaxClasses || !distinct.All(IsClass))
        {
            return null;
        }
        return distinct;
    }

    [GeneratedRegex(@"^((ARENA_)?(2v2|3v3|5v5)|rbg|(shuffle|blitz)(-[a-z]+){0,2}|BATTLEGROUNDS|SHUFFLE|BLITZ)\z", RegexOptions.CultureInvariant)]
    private static partial Regex Bracket();

    [GeneratedRegex(@"^[\p{L}\p{M}' -]+(:[\p{L}\p{M}' -]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex ClassAndSpec();
}
