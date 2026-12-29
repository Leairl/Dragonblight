using ArgentPonyWarcraftClient;

namespace Dragonblight_Website.Server.Helpers;

//what is kept in Redis about a character for alt lists, so every character of an account shares it
public record StoredAlt
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string Realm { get; init; }
    public string? ClassName { get; init; }
    public Dictionary<string, int> Ratings { get; init; } = [];
    public List<StoredSoloRating> SoloRatings { get; init; } = [];
    //the ratings are this season's
    public int Season { get; init; }
    public DateTimeOffset CheckedAt { get; init; }
    //Blizzard has no such character anymore
    public bool Missing { get; init; }
    //a rating couldn't be read. Shown once and never stored
    public bool Incomplete { get; init; }
}

public record StoredSoloRating(string Slug, string Ladder, string ClassName, string SpecName, int SpecId, int Rating);

//an alt as it is shown. Pending when some of it is unknown or only from the ladders
public record ShownAlt(string? ClassName, Dictionary<string, int> Ratings, List<StoredSoloRating> SoloRatings, bool Pending);

//The rules of the alt list: which brackets to ask Blizzard for, and how old and ladder ratings are used
public static class AltRatings
{
    //checked again in the background after this
    public static readonly TimeSpan Fresh = TimeSpan.FromHours(12);
    //shown for this long; the ladders' newer ratings go over it after a day
    public static readonly TimeSpan Kept = TimeSpan.FromDays(7);
    public static readonly TimeSpan LadderAfter = TimeSpan.FromDays(1);

    //the brackets a PvP summary links to: .../pvp-bracket/shuffle-rogue-subtlety?namespace=...
    public static HashSet<string> PlayedBrackets(CharacterPvpSummary summary)
    {
        var played = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var bracket in summary.Brackets ?? [])
        {
            var link = bracket?.Href?.ToString();
            if (link == null)
            {
                continue;
            }
            var parts = link.Split('?')[0].TrimEnd('/').Split('/');
            if (parts.Length >= 2 && parts[^2] == "pvp-bracket")
            {
                played.Add(Uri.UnescapeDataString(parts[^1]));
            }
        }
        return played;
    }

    public static List<LadderBracket> SpecBrackets(IEnumerable<LadderBracket> ladderBrackets, string? className)
    {
        return ladderBrackets.Where(b => !string.IsNullOrEmpty(b.SpecName) && b.ClassName == className).ToList();
    }

    //the brackets that can have a rating: the played ones, and any the ladders list the character on.
    //All of them when the played ones aren't known
    public static List<string> BracketsToAsk(HashSet<string>? played, IEnumerable<string> brackets, IEnumerable<LadderBracket> specBrackets, IEnumerable<GuildRating> onLadders)
    {
        var all = brackets.Concat(specBrackets.Select(b => b.Slug));
        if (played == null)
        {
            return all.ToList();
        }
        var ladders = onLadders.Select(r => r.Ladder).ToHashSet();
        return all.Where(b => played.Contains(b) || ladders.Contains(b)).ToList();
    }

    //the ratings out of Blizzard's answers, null being one it couldn't give. A bracket that wasn't asked for is unplayed and
    //gets a 0; one without an answer is left out, as the page shows a 0 as unplayed and a missing one as loading
    public static (Dictionary<string, int> Ratings, List<StoredSoloRating> SoloRatings) FromAnswers(
        IEnumerable<(string Bracket, int? Rating)> answers, IEnumerable<string> brackets, List<LadderBracket> specBrackets)
    {
        var ratings = brackets.ToDictionary(bracket => bracket, _ => 0);
        var solo = new List<StoredSoloRating>();
        foreach (var (bracket, rating) in answers)
        {
            if (rating == null)
            {
                ratings.Remove(bracket);
                continue;
            }
            var spec = specBrackets.FirstOrDefault(b => b.Slug == bracket);
            if (spec == null)
            {
                ratings[bracket] = rating.Value;
            }
            else if (rating > 0)
            {
                solo.Add(Solo(spec, rating.Value));
            }
        }
        return (ratings, solo);
    }

    //not known at all, or from last season. A season of 0 is one that couldn't be read
    public static bool IsUsable(StoredAlt? stored, int season, DateTimeOffset now)
    {
        if (stored == null || now - stored.CheckedAt > Kept)
        {
            return false;
        }
        return stored.Missing || season == 0 || stored.Season == season;
    }

    public static bool IsStale(StoredAlt stored, DateTimeOffset now) => now - stored.CheckedAt > Fresh;

    //stored has to be usable or null
    public static ShownAlt Show(StoredAlt? stored, string? className, IReadOnlyCollection<GuildRating> onLadders, IEnumerable<LadderBracket> ladderBrackets, DateTimeOffset now)
    {
        if (stored != null && now - stored.CheckedAt <= LadderAfter)
        {
            return new ShownAlt(stored.ClassName, stored.Ratings, stored.SoloRatings, stored.Incomplete);
        }
        var ratings = new Dictionary<string, int>(stored?.Ratings ?? []);
        var solo = new List<StoredSoloRating>(stored?.SoloRatings ?? []);
        className = stored?.ClassName ?? className;
        var specBrackets = SpecBrackets(ladderBrackets, className);
        foreach (var rating in onLadders)
        {
            if (rating.Bracket == rating.Ladder)
            {
                ratings[rating.Ladder] = rating.Rating;
                continue;
            }
            //an overall Shuffle or Blitz ladder doesn't say which spec it was
            var spec = specBrackets.FirstOrDefault(b => b.Slug == rating.Ladder);
            if (spec != null)
            {
                solo.RemoveAll(s => s.Slug == spec.Slug);
                solo.Add(Solo(spec, rating.Rating));
            }
        }
        return new ShownAlt(className, ratings, solo, stored == null);
    }

    public static StoredSoloRating Solo(LadderBracket bracket, int rating)
    {
        return new StoredSoloRating(bracket.Slug, bracket.Ladder, bracket.ClassName ?? "", bracket.SpecName ?? "", bracket.SpecId ?? 0, rating);
    }
}
