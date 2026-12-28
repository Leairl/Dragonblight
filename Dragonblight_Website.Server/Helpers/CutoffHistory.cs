namespace Dragonblight_Website.Server.Helpers;

public static class CutoffHistory
{
    //how far a cutoff moved since a day ago, or null when nothing was saved between one and two days ago
    public static int? ChangeOverDay(int currentCutoff, IEnumerable<EstimateHistoryPoint> history, DateTimeOffset now)
    {
        if (currentCutoff <= 0)
        {
            return null;
        }
        var dayAgo = history
            .Where(p => p.RatingCutoff > 0 && p.Time <= now.AddHours(-24) && p.Time >= now.AddHours(-48))
            .MaxBy(p => p.Time);
        if (dayAgo == null)
        {
            return null;
        }
        return currentCutoff - dayAgo.RatingCutoff;
    }
}
