using ArgentPonyWarcraftClient;

namespace Dragonblight_Website.Server.Helpers;

//how a character stood on a ladder at one sync, and at the sync before it when that is known, from the rating history
public record RatingPoint(int CharacterId, string Name, string Realm, string Bracket, int Rating, int Rank, int Won, int Lost, DateTimeOffset RecordedAt,
    int? RatingBefore = null, int? RankBefore = null, int? WonBefore = null, int? LostBefore = null);

//a change since the character's point before it. "Seen" is how they stood at the sync before the change
public record HistoryChange : PlayerActivity
{
    public PvpLeaderboardEntryandTime? Seen { get; init; }
}

//Turns the rating history into the changes ActivityWindow adds up, for periods longer than Redis keeps activity
public static class ActivityHistory
{
    //how long before a period a point can be and still start it
    private static readonly TimeSpan Recent = TimeSpan.FromDays(1);

    //One change per point, from the character's point before it. "before" is where each character stood when the period
    //began; one without it is counted from their first point in the period.
    //"specs" is the spec of each solo ladder. The combined Shuffle and Blitz ladders are read through them, because the
    //history doesn't say which spec a combined ladder's points are for. "overall" is then that ladder's own points, for its ranks.
    public static List<HistoryChange> Changes(IEnumerable<RatingPoint> before, IEnumerable<RatingPoint> during, IReadOnlyDictionary<string, PvpLeaderboardEntry> standings,
        bool perSpec, IReadOnlyDictionary<string, string> specs, IReadOnlyCollection<RatingPoint>? overall = null)
    {
        Dictionary<(int, int, int), int>? ranks = null;
        List<int> ratings = [];
        if (overall != null)
        {
            ranks = [];
            foreach (var point in overall)
            {
                if (Before(point) is { } earlier)
                {
                    ranks.TryAdd((earlier.CharacterId, earlier.Won, earlier.Lost), earlier.Rank);
                }
                ranks[(point.CharacterId, point.Won, point.Lost)] = point.Rank;
            }
            ratings = standings.Values.Select(s => s.Rating).Order().ToList();
        }

        var changes = new List<HistoryChange>();
        var starts = before.ToDictionary(p => (p.CharacterId, p.Bracket));
        foreach (var character in during.GroupBy(p => (p.CharacterId, p.Bracket)))
        {
            var points = character.OrderBy(p => p.RecordedAt).ToList();
            var spec = specs.GetValueOrDefault(character.Key.Bracket);
            standings.TryGetValue(ActivityWindow.PlayerKey(character.Key.CharacterId, spec, perSpec), out var standing);
            if (spec == null && standing is ClassLadderEntry known)
            {
                spec = known.Spec;
            }
            //on the spec's ladder, but too low for the combined one
            if (ranks != null && standing == null && !ranks.ContainsKey((points[^1].CharacterId, points[^1].Won, points[^1].Lost)))
            {
                continue;
            }

            var previous = starts.GetValueOrDefault(character.Key, points[0]);
            var stood = Entry(previous, standing, Rank(previous, ranks, ratings));
            foreach (var point in points)
            {
                var stands = Entry(point, standing, Rank(point, ranks, ratings));
                if (Played(point) < Played(previous))
                {
                    //a few games fewer is Blizzard taking them back, and they return with the next point that has more
                    if (Played(point) * 2 >= Played(previous))
                    {
                        continue;
                    }
                    //far fewer: the character started over, so the count does too
                    stood = stands;
                }
                PvpLeaderboardEntryandTime? seen = null;
                if (Before(point) is { } sync)
                {
                    seen = Entry(sync, standing, Rank(sync, ranks, ratings));
                }
                changes.Add(new HistoryChange { OldPlayer = stood, NewPlayer = stands, Spec = spec ?? "", Seen = seen });
                stood = stands;
                previous = point;
            }
        }
        return changes;
    }

    //Adds the last day's activity, which knows how every player stood at the sync before, so everyone in the day view is in the
    //longer ones too. A change the history has as well only gets its "Seen" from it, if it was saved without one.
    public static List<HistoryChange> WithLatest(IReadOnlyCollection<HistoryChange> changes, IEnumerable<PlayerActivity> latest, bool perSpec)
    {
        var missing = new Dictionary<(string, int, int), PlayerActivity>();
        foreach (var change in latest)
        {
            missing[Standing(change, perSpec)] = change with { OldPlayer = Counted(change.OldPlayer), NewPlayer = Counted(change.NewPlayer) };
        }
        var all = new List<HistoryChange>();
        foreach (var change in changes)
        {
            if (missing.Remove(Standing(change, perSpec), out var same) && change.Seen == null)
            {
                all.Add(change with { Seen = same.OldPlayer });
                continue;
            }
            all.Add(change);
        }
        foreach (var change in missing.Values)
        {
            all.Add(new HistoryChange { OldPlayer = change.OldPlayer, NewPlayer = change.NewPlayer, Spec = change.Spec, Seen = change.OldPlayer });
        }
        return all;
    }

    private static (string, int, int) Standing(PlayerActivity change, bool perSpec)
    {
        var matches = change.NewPlayer.SeasonMatchStatistics;
        return (ActivityWindow.PlayerKey(change.NewPlayer.Character.Id, change.Spec, perSpec), matches.Won, matches.Lost);
    }

    //the history has wins and losses but not games played, so games are counted the same way on both sides
    private static PvpLeaderboardEntryandTime Counted(PvpLeaderboardEntryandTime entry)
    {
        var matches = entry.SeasonMatchStatistics;
        return entry with { SeasonMatchStatistics = matches with { Played = matches.Won + matches.Lost } };
    }

    //The changes since "since". Points are only saved when a player's games change on the ladder, so the one before a change
    //can be weeks old: they took a break, were off the ladder, or the site was down. Then only the games since the sync
    //before the change are known to be recent. When that isn't known either, the player is counted from the change's end.
    public static List<PlayerActivity> Within(IEnumerable<HistoryChange> changes, DateTime since)
    {
        var kept = new List<PlayerActivity>();
        foreach (var change in changes)
        {
            if (change.NewPlayer.Time < since)
            {
                continue;
            }
            //a first point has none before it, and stands in for its own
            var hasPoint = change.OldPlayer.Time < change.NewPlayer.Time;
            if (hasPoint && change.OldPlayer.Time >= since - Recent)
            {
                kept.Add(change);
                continue;
            }
            kept.Add(change with { OldPlayer = change.Seen ?? change.NewPlayer });
        }
        return kept;
    }

    //how the character stood at the sync before this point
    private static RatingPoint? Before(RatingPoint point)
    {
        if (point is { RatingBefore: { } rating, RankBefore: { } rank, WonBefore: { } won, LostBefore: { } lost })
        {
            return point with { Rating = rating, Rank = rank, Won = won, Lost = lost };
        }
        return null;
    }

    private static int Played(RatingPoint point) => point.Won + point.Lost;

    //a spec ladder's point has its rank there, so the combined ladder's rank comes from the point it saved for the same
    //games. Without one, it is where that rating would place now
    private static int Rank(RatingPoint point, Dictionary<(int, int, int), int>? ranks, List<int> ratings)
    {
        if (ranks == null)
        {
            return point.Rank;
        }
        if (ranks.TryGetValue((point.CharacterId, point.Won, point.Lost), out var rank))
        {
            return rank;
        }
        var above = ratings.BinarySearch(point.Rating + 1);
        if (above < 0)
        {
            above = ~above;
        }
        while (above > 0 && ratings[above - 1] > point.Rating)
        {
            above--;
        }
        return ratings.Count - above + 1;
    }

    //the ladder has the character's faction, and their name and realm after a transfer
    private static PvpLeaderboardEntryandTime Entry(RatingPoint point, PvpLeaderboardEntry? standing, int rank) => new()
    {
        Character = standing?.Character ?? new Profile { Id = point.CharacterId, Name = point.Name, Realm = new RealmReferenceWithoutName { Slug = point.Realm } },
        Faction = standing?.Faction,
        Tier = standing?.Tier,
        Rank = rank,
        Rating = point.Rating,
        SeasonMatchStatistics = new SeasonMatchStatistics { Played = point.Won + point.Lost, Won = point.Won, Lost = point.Lost },
        Time = point.RecordedAt.LocalDateTime
    };
}
