using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;

var checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }

var now = new DateTime(2026, 12, 29, 12, 0, 0);
var since = now - ActivityWindow.Length;

PvpLeaderboardEntryandTime Entry(int id, int rating, int rank, int won, int lost, DateTime time) => new()
{
    Character = new Profile { Id = id, Name = "P" + id },
    Rating = rating,
    Rank = rank,
    SeasonMatchStatistics = new SeasonMatchStatistics { Played = won + lost, Won = won, Lost = lost },
    Time = time
};
PlayerActivity Change(int id, double hoursAgo, (int Rating, int Rank, int Won, int Lost) before, (int Rating, int Rank, int Won, int Lost) after, string spec = "Arms") => new()
{
    OldPlayer = Entry(id, before.Rating, before.Rank, before.Won, before.Lost, now.AddHours(-hoursAgo - 3)),
    NewPlayer = Entry(id, after.Rating, after.Rank, after.Won, after.Lost, now.AddHours(-hoursAgo)),
    Spec = spec
};
PvpLeaderboardEntry Standing(int rating, int rank, int won, int lost) => new()
{
    Rating = rating,
    Rank = rank,
    SeasonMatchStatistics = new SeasonMatchStatistics { Played = won + lost, Won = won, Lost = lost }
};
var nobody = new Dictionary<string, PvpLeaderboardEntry>();

//three sessions in a day, out of order, and one from the day before
PlayerActivity[] sessions =
[
    Change(1, 2, (2500, 40, 60, 40), (2450, 60, 62, 48)),
    Change(1, 30, (2000, 400, 0, 0), (2300, 100, 40, 30)),
    Change(1, 20, (2300, 100, 40, 30), (2420, 70, 50, 34)),
    Change(1, 9, (2420, 70, 50, 34), (2500, 40, 60, 40)),
];
var day = ActivityWindow.Day(sessions, nobody, false, since).Single();
Check(day.Now.SeasonMatchStatistics.Won - day.Before.SeasonMatchStatistics.Won == 22, "Wins must add up over the day only");
Check(day.Now.SeasonMatchStatistics.Lost - day.Before.SeasonMatchStatistics.Lost == 18, "Losses must add up over the day only");
Check(day.Now.Rating - day.Before.Rating == 150, "The rating gain is the day's");
Check(day is { PeakRating: 2500, Now.Rank: 60 }, "The peak and the last rank");
Check(day.Now.Time == now.AddHours(-2), "The time is the last session's");

//the ladder has moved since, and the player refreshed their profile after two more wins
var standings = new Dictionary<string, PvpLeaderboardEntry> { ["1"] = Standing(2510, 35, 64, 48) };
day = ActivityWindow.Day(sessions, standings, false, since).Single();
Check(day is { PeakRating: 2510, Now: { Rank: 35, Rating: 2510 } }, "The current standing wins");
Check(day.Now.SeasonMatchStatistics.Won - day.Before.SeasonMatchStatistics.Won == 24, "Refreshed wins are counted");
standings["1"] = Standing(2300, 100, 40, 30);
Check(ActivityWindow.Day(sessions, standings, false, since).Single().Now.Rating == 2450, "A standing with fewer games is older");

//highest rating reached first, whatever the rating is now
PlayerActivity[] three =
[
    Change(1, 3, (2400, 9, 10, 10), (2450, 8, 12, 10)),
    Change(2, 8, (2500, 5, 10, 10), (2600, 1, 20, 10)),
    Change(2, 3, (2600, 1, 20, 10), (2440, 9, 20, 22)),
    Change(3, 3, (2400, 9, 10, 10), (2500, 3, 15, 10)),
];
Check(ActivityWindow.Day(three, nobody, false, since).Select(r => r.Now.Character.Id).SequenceEqual([2, 3, 1]), "Sorted by the day's peak");

//a new season in the middle of the day starts the count again
PlayerActivity[] reset = [Change(1, 9, (2400, 9, 90, 80), (2450, 8, 95, 80)), Change(1, 3, (0, 0, 0, 0), (1600, 2, 6, 1))];
day = ActivityWindow.Day(reset, nobody, false, since).Single();
Check(day.PeakRating == 1600 && day.Now.SeasonMatchStatistics.Won - day.Before.SeasonMatchStatistics.Won == 6, "Last season's games don't count");

//Shuffle: a row per spec, matched to the ladder however the spec is written. Arena: one row per player
PlayerActivity[] specs = [Change(1, 9, (2000, 9, 10, 10), (2100, 8, 14, 12), "Beast Mastery"), Change(1, 3, (1800, 90, 3, 3), (1850, 80, 6, 6), "Survival")];
var perSpec = ActivityWindow.Day(specs, new Dictionary<string, PvpLeaderboardEntry> { ["1:beastmastery"] = Standing(2100, 4, 14, 12) }, true, since);
Check(perSpec.Count == 2 && perSpec[0].Now.Rank == 4 && perSpec[1].Now.Rank == 80, "Each spec has its own row and rank");
Check(ActivityWindow.IsPerSpec("shuffle-overall") && ActivityWindow.IsPerSpec("blitz-mage-fire") && !ActivityWindow.IsPerSpec("3v3"), "Solo brackets");

//recent: latest sync first, each sync in ladder order although its top players were seen first
PlayerActivity[] recent =
[
    Change(1, 5.02, (2400, 9, 1, 1), (2450, 1, 2, 1)), Change(2, 5.0, (2400, 9, 1, 1), (2300, 50, 2, 1)),
    Change(1, 1.02, (2450, 1, 2, 1), (2440, 2, 2, 2)), Change(3, 1.0, (2400, 9, 1, 1), (2200, 70, 2, 1)),
    Change(4, 25, (2400, 9, 1, 1), (2900, 1, 2, 1)),
];
Check(ActivityWindow.Recent(recent, since).Select(r => r.Now.Character.Id).SequenceEqual([1, 3, 1, 2]), "Latest sync first, then rank");
Check(ActivityWindow.Recent([], since).Count == 0 && ActivityWindow.Day([], nobody, false, since).Count == 0, "Nothing recorded");
//longer periods, from the rating history
RatingPoint Point(int id, string ladder, int rating, int rank, int won, int lost, double daysAgo)
    => new(id, "P" + id, "realm", ladder, rating, rank, won, lost, new DateTimeOffset(now.AddDays(-daysAgo)));
var week = now.AddDays(-7);
var noSpecs = new Dictionary<string, string>();
RatingPoint[] weekBefore = [Point(1, "3v3", 2000, 90, 10, 10, 8)];
RatingPoint[] weekPoints = [Point(1, "3v3", 2200, 40, 30, 20, 2), Point(1, "3v3", 2100, 60, 20, 15, 5), Point(2, "3v3", 2400, 5, 5, 5, 4)];
var ladder = new Dictionary<string, PvpLeaderboardEntry> { ["1"] = new ClassLadderEntry(Standing(2200, 41, 30, 20)) { Spec = "Arms" }, ["2"] = Standing(2450, 4, 9, 5) };
var weekRows = ActivityWindow.Day(ActivityHistory.Changes(weekBefore, weekPoints, ladder, false, noSpecs), ladder, false, week);
Check(weekRows.Select(r => r.Now.Rating).SequenceEqual([2450, 2200]), "Highest rating first");
Check(weekRows[1] is { Spec: "Arms", Before: { Rating: 2000, Rank: 90 }, Now.Rank: 41 }, "Counted from before the period");
Check(weekRows[1].Now.SeasonMatchStatistics.Won - weekRows[1].Before.SeasonMatchStatistics.Won == 20, "Wins add up over the period");
Check(weekRows[0].Before.Rating == 2400 && weekRows[0].Now.SeasonMatchStatistics.Won - weekRows[0].Before.SeasonMatchStatistics.Won == 4, "Nothing before: counted from the first point");
Check(ActivityWindow.Day(ActivityHistory.Changes([], [weekPoints[2]], nobody, false, noSpecs), nobody, false, week).Count == 0, "One point alone shows no games");

//the combined Shuffle ladder: a row per spec with the combined ladder's ranks, and no one who is only on a spec's ladder
var soloSpecs = new Dictionary<string, string> { ["shuffle-hunter-beastmastery"] = "Beast Mastery", ["shuffle-hunter-survival"] = "Survival" };
RatingPoint[] soloBefore = [Point(1, "shuffle-hunter-beastmastery", 2000, 9, 10, 10, 9), Point(1, "shuffle-hunter-survival", 1900, 3, 5, 5, 9)];
RatingPoint[] soloPoints =
[
    Point(1, "shuffle-hunter-beastmastery", 2100, 4, 20, 12, 3), Point(1, "shuffle-hunter-survival", 1950, 2, 9, 6, 2),
    Point(3, "shuffle-hunter-survival", 1200, 400, 9, 6, 3), Point(3, "shuffle-hunter-survival", 1210, 390, 12, 6, 2),
];
RatingPoint[] combined = [Point(1, "shuffle-overall", 2000, 800, 10, 10, 9), Point(1, "shuffle-overall", 2100, 500, 20, 12, 3)];
var soloLadder = new Dictionary<string, PvpLeaderboardEntry> { ["1:beastmastery"] = Standing(2100, 510, 20, 12), ["1:survival"] = Standing(1950, 900, 9, 6), ["9:arms"] = Standing(2300, 1, 9, 6) };
var soloRows = ActivityWindow.Day(ActivityHistory.Changes(soloBefore, soloPoints, soloLadder, true, soloSpecs, combined), soloLadder, true, week);
Check(soloRows.Count == 2 && soloRows[0].Spec == "Beast Mastery" && soloRows[1].Spec == "Survival", "A row per spec");
Check(soloRows[0].Before.Rank == 800 && soloRows[0].Now.Rank == 510, "Ranks are the combined ladder's");
Check(soloRows[1].Before.Rank == 4 && soloRows[1].Now.Rank == 900, "No saved rank: where that rating places now");
//games taken back by Blizzard, and a character who started over.
PlayerActivity[] Games(string ladder, params (int Games, double DaysAgo)[] saved)
    => ActivityHistory.Within(ActivityHistory.Changes([], saved.Select(s => Point(1, ladder, 1500 + s.Games, 9, s.Games, 0, s.DaysAgo)).ToList(), nobody, false, noSpecs), week).ToArray();
int Counted(PlayerActivity[] changes)
{
    var row = ActivityWindow.Day(changes, nobody, false, week).SingleOrDefault();
    return (row?.Now.SeasonMatchStatistics.Won ?? 0) - (row?.Before.SeasonMatchStatistics.Won ?? 0);
}
Check(Counted(Games("2v2", (50, 6), (100, 5), (98, 4), (104, 3))) == 54, "Games before a small drop still count");
Check(Counted(Games("2v2", (50, 6), (100, 5), (98, 4))) == 50, "A small drop at the end hides nothing");
Check(Counted(Games("2v2", (170, 9), (7, 4), (35, 3))) == 28, "Starting over counts from there");
Check(Counted(Games("2v2", (100, 6), (170, 5), (7, 4), (35, 3))) == 28, "Games before starting over don't count");

//a point from long before the period: only the games since the sync before the change are known to be recent
Check(Counted(Games("2v2", (100, 7.5), (300, 3))) == 200, "A point from just before the period counts whole");
Check(Counted(Games("2v2", (100, 50), (789, 0.2))) == 0, "Weeks without a sync are not the period's games");
Check(Counted(Games("2v2", (100, 50), (789, 0.2), (795, 0.1))) == 6, "Only the games after them are");
int Since(params RatingPoint[] saved) => Counted(ActivityHistory.Within(ActivityHistory.Changes([saved[0]], saved[1..], nobody, false, noSpecs), week).ToArray());
RatingPoint Seen(int before, int games, double daysAgo) => Point(1, "2v2", 1500 + games, 9, games, 0, daysAgo) with { RatingBefore = 1500 + before, RankBefore = 12, WonBefore = before, LostBefore = 0 };
Check(Since(Point(1, "2v2", 1600, 9, 100, 0, 50), Seen(780, 789, 0.2)) == 9, "The sync before knows the last session");
Check(Since(Point(1, "2v2", 1600, 9, 100, 0, 50), Seen(100, 130, 3), Seen(130, 210, 1)) == 110, "After a break every game in the period counts, however many");
Check(Since(Point(1, "2v2", 1600, 9, 100, 0, 7.5), Seen(120, 130, 3)) == 30, "A recent point counts games a sync missed");
Check(Since(Point(1, "2v2", 1600, 9, 100, 0, 50), Seen(780, 789, 6), Seen(900, 950, 1)) == 170, "A gap inside the period counts");
//everyone in the day view is in the longer ones, although the history has only one point of theirs, or none yet
List<HistoryChange> onePoint = ActivityHistory.Changes([], [Point(1, "3v3", 2575, 9, 202, 124, 0.3)], nobody, false, noSpecs);
PlayerActivity[] latest = [Change(1, 7.2, (2550, 12, 199, 121), (2575, 9, 202, 124)), Change(2, 1, (2500, 20, 50, 40), (2521, 14, 53, 41))];
var merged = ActivityWindow.Day(ActivityHistory.Within(ActivityHistory.WithLatest(onePoint, latest, false), week), nobody, false, week);
Check(merged.Select(r => r.Now.Rating).SequenceEqual([2575, 2521]) && merged[0].Before.Rating == 2550, "The day view's players are in the week's");
Check(merged[0].Now.SeasonMatchStatistics.Won - merged[0].Before.SeasonMatchStatistics.Won == 3, "Their games count once");
Check(Games("2v2", (100, 13), (120, 9)).Length == 0, "Nothing in the shorter period");
Check(ActivityWindow.LongestPeriod == TimeSpan.FromDays(14), "The month is not read for everyone");
Check(ActivityWindow.LongPeriods[ActivityWindow.SupporterView] == TimeSpan.FromDays(30), "A month is 30 days");
Console.WriteLine($"Passed {checks} activity window checks.");
