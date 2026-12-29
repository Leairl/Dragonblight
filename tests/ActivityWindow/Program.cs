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
Console.WriteLine($"Passed {checks} activity window checks.");
