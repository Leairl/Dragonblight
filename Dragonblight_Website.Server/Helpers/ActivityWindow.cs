using ArgentPonyWarcraftClient;

namespace Dragonblight_Website.Server.Helpers;

//One row of the activity page
public record ActivityRow
{
    //how the player stood before the games being shown
    public required PvpLeaderboardEntryandTime Before { get; init; }
    public required PvpLeaderboardEntryandTime Now { get; init; }
    public string Spec { get; init; } = "";
    //the highest rating a sync saw during those games
    public int PeakRating { get; init; }
}

//Turns the changes each ladder sync recorded into the activity page's two views
public static class ActivityWindow
{
    //how long Redis keeps activity, which is also the period the day view adds up
    public static readonly TimeSpan Length = TimeSpan.FromHours(24);

    //the period only supporters can see
    public const string SupporterView = "month";

    //the longer periods, by the page's name for them. These come from the rating history, see ActivityHistory
    public static readonly IReadOnlyDictionary<string, TimeSpan> LongPeriods = new Dictionary<string, TimeSpan>
    {
        ["3days"] = TimeSpan.FromDays(3),
        ["7days"] = TimeSpan.FromDays(7),
        ["14days"] = TimeSpan.FromDays(14),
        [SupporterView] = TimeSpan.FromDays(30)
    };

    //the longest period everyone can see; the month is read on its own, only when a supporter asks for it
    public static readonly TimeSpan LongestPeriod = LongPeriods.Where(p => p.Key != SupporterView).Max(p => p.Value);

    //a sync records its players top first within minutes of each other, and the next is hours later
    private static readonly TimeSpan SameSync = TimeSpan.FromMinutes(5);

    //Shuffle and Blitz have a rating per spec, so each spec is a row of its own
    public static bool IsPerSpec(string bracket) => bracket.StartsWith("shuffle") || bracket.StartsWith("blitz");

    public static string PlayerKey(int characterId, string? spec, bool perSpec)
    {
        if (perSpec)
        {
            return characterId + ":" + LadderNames.BracketName(spec);
        }
        return characterId.ToString();
    }

    //One row per player: everything they won, lost and gained since "since", and where they stand now.
    //Highest rating reached first. "standings" is the ladder by PlayerKey; a player missing from it (a sync is
    //refilling the ladder) stands where their last change left them.
    public static List<ActivityRow> Day(IEnumerable<PlayerActivity> changes, IReadOnlyDictionary<string, PvpLeaderboardEntry> standings, bool perSpec, DateTime since)
    {
        var rows = new List<ActivityRow>();
        var players = changes.Where(c => c.NewPlayer.Time >= since)
            .GroupBy(c => PlayerKey(c.NewPlayer.Character.Id, c.Spec, perSpec));
        foreach (var player in players)
        {
            var ordered = player.OrderBy(c => c.NewPlayer.Time).ToList();
            var first = ordered[0];
            var last = first;
            var peak = 0;
            foreach (var change in ordered)
            {
                //fewer games than before: a new season started, and the old one's games don't count towards it
                if (Played(change.NewPlayer) < Played(last.NewPlayer))
                {
                    first = change;
                    peak = 0;
                }
                peak = Math.Max(peak, change.NewPlayer.Rating);
                last = change;
            }

            var now = last.NewPlayer;
            if (standings.TryGetValue(player.Key, out var standing) && (standing.SeasonMatchStatistics?.Played ?? 0) >= Played(now))
            {
                now = now with
                {
                    Rank = standing.Rank,
                    Rating = standing.Rating,
                    SeasonMatchStatistics = standing.SeasonMatchStatistics,
                    Tier = standing.Tier
                };
                peak = Math.Max(peak, standing.Rating);
            }
            if (Played(now) <= Played(first.OldPlayer))
            {
                continue;
            }
            rows.Add(new ActivityRow { Before = first.OldPlayer, Now = now, Spec = last.Spec ?? "", PeakRating = peak });
        }
        return rows.OrderByDescending(r => r.PeakRating).ThenBy(r => r.Now.Rank).ToList();
    }

    //One row per change, the latest first. The players of one sync keep the ladder's order.
    public static List<ActivityRow> Recent(IEnumerable<PlayerActivity> changes, DateTime since)
    {
        var ordered = changes.Where(c => c.NewPlayer.Time >= since).OrderByDescending(c => c.NewPlayer.Time).ToList();
        var rows = new List<ActivityRow>();
        var sync = new List<PlayerActivity>();
        foreach (var change in ordered)
        {
            if (sync.Count > 0 && sync[^1].NewPlayer.Time - change.NewPlayer.Time > SameSync)
            {
                AddSync(rows, sync);
                sync.Clear();
            }
            sync.Add(change);
        }
        AddSync(rows, sync);
        return rows;
    }

    private static void AddSync(List<ActivityRow> rows, List<PlayerActivity> sync)
    {
        rows.AddRange(sync.OrderBy(c => c.NewPlayer.Rank).Select(c => new ActivityRow
        {
            Before = c.OldPlayer,
            Now = c.NewPlayer,
            Spec = c.Spec ?? "",
            PeakRating = c.NewPlayer.Rating
        }));
    }

    private static int Played(PvpLeaderboardEntryandTime entry) => entry.SeasonMatchStatistics?.Played ?? 0;
}
