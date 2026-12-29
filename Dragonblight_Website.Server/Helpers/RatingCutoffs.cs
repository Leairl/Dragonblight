using System.Text.RegularExpressions;

namespace Dragonblight_Website.Server.Helpers;

//a title on one ladder, and every cutoff saved for it
public record TitleCutoffs(string Title, List<EstimateHistoryPoint> History);

//which title cutoff a rating was over at the time it was reached
public static class RatingCutoffs
{
    //a cutoff older than this may have moved since, so it isn't used
    private static readonly TimeSpan LongestAge = TimeSpan.FromHours(24);
    //the rewards are cached for 6 hours, so a saved cutoff was already Blizzard's up to that long before it was saved.
    //A sync also saves its cutoffs after the ratings it found
    private static readonly TimeSpan LongestWait = TimeSpan.FromHours(6);
    //both factions' cutoffs are saved together, so saves this close are from the same sync
    private static readonly TimeSpan SameSync = TimeSpan.FromMinutes(5);

    //the title's cutoff at that time: the latest one saved by then, or the first one saved soon after. Null when neither is close enough
    public static int? CutoffAt(IEnumerable<EstimateHistoryPoint> history, DateTimeOffset time)
    {
        var known = history.Where(p => p.RatingCutoff > 0).ToList();
        var before = known.Where(p => p.Time <= time && p.Time >= time - LongestAge).MaxBy(p => p.Time);
        if (before != null)
        {
            return before.RatingCutoff;
        }
        return known.Where(p => p.Time > time && p.Time <= time + LongestWait).MinBy(p => p.Time)?.RatingCutoff;
    }

    //the highest title the rating was over. With no title, the cutoff is the lowest one it was short of
    public static (string? Title, int? Cutoff) Find(int rating, DateTimeOffset time, IEnumerable<TitleCutoffs> titles)
    {
        string? reached = null;
        int? reachedCutoff = null;
        int? lowest = null;
        foreach (var title in titles)
        {
            var cutoff = CutoffAt(title.History, time);
            if (cutoff == null)
            {
                continue;
            }
            if (lowest == null || cutoff < lowest)
            {
                lowest = cutoff;
            }
            //titles that tie keep the first, which is the higher one in Blizzard's list
            if (rating >= cutoff && (reachedCutoff == null || cutoff > reachedCutoff))
            {
                reached = title.Title;
                reachedCutoff = cutoff;
            }
        }
        if (reached == null)
        {
            return (null, lowest);
        }
        return (reached, reachedCutoff);
    }

    //when both factions have the same cutoff only one of them is saved, so a sync missing from a faction's own history is read from the other's
    public static List<EstimateHistoryPoint> FillFromOtherFaction(List<EstimateHistoryPoint> own, List<EstimateHistoryPoint> other)
    {
        var missing = other.Where(o => !own.Any(p => (p.Time - o.Time).Duration() <= SameSync));
        return own.Concat(missing).OrderBy(p => p.Time).ToList();
    }

    //the name the cutoffs page shows, without the season: the same as the client's cleanTitle
    public static string CleanTitle(string? name)
        => Regex.Replace(name ?? "", @"\s*[-:]\s*(\w+ )*Season \d+", "").Replace("[DNT] ", "").Trim();
}
