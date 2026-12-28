using Dragonblight_Website.Server.Helpers;

var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
var checks = 0;
void Expect(int? expected, int current, string message, params EstimateHistoryPoint[] history)
{
    var actual = CutoffHistory.ChangeOverDay(current, history, now);
    if (actual != expected) throw new Exception($"{message}: expected {expected?.ToString() ?? "null"}, got {actual?.ToString() ?? "null"}");
    checks++;
}
EstimateHistoryPoint At(DateTimeOffset time, int cutoff) => new() { Time = time, RatingCutoff = cutoff };
EstimateHistoryPoint Ago(double hours, int cutoff) => At(now.AddHours(-hours), cutoff);

Expect(14, 2414, "A raised cutoff must be positive", Ago(25, 2400));
Expect(-30, 2370, "A lowered cutoff must be negative", Ago(25, 2400));
Expect(0, 2400, "An unchanged cutoff must be 0, not null", Ago(25, 2400));

Expect(null, 2400, "No history must be unknown");
Expect(null, 2400, "Only points newer than a day must be unknown", Ago(0, 2400), Ago(2, 2390), Ago(23.9, 2380));
Expect(null, 2400, "Only points older than two days must be unknown", Ago(48.1, 2380), Ago(72, 2300));
Expect(null, 2400, "Points on both sides of the window must be unknown", Ago(23, 2390), Ago(49, 2380));

Expect(20, 2400, "A point exactly 24h old must count", Ago(24, 2380));
Expect(20, 2400, "A point exactly 48h old must count", Ago(48, 2380));
Expect(null, 2400, "A point one tick newer than 24h must not count", At(now.AddHours(-24).AddTicks(1), 2380));
Expect(null, 2400, "A point one tick older than 48h must not count", At(now.AddHours(-48).AddTicks(-1), 2380));

EstimateHistoryPoint[] points = [Ago(2, 2395), Ago(26, 2380), Ago(30, 2360), Ago(47, 2340), Ago(60, 2300)];
Expect(20, 2400, "Newest first must use the newest point in the window", points);
Expect(20, 2400, "Oldest first must give the same answer", points.Reverse().ToArray());
Expect(20, 2400, "Shuffled points must give the same answer", points[3], points[0], points[4], points[1], points[2]);

Expect(15, 2415, "Changes within the day must not move the baseline", Ago(1, 2415), Ago(6, 2450), Ago(12, 2390), Ago(25, 2400));
Expect(0, 2400, "A cutoff that moved and came back must be 0", Ago(3, 2420), Ago(10, 2380), Ago(25, 2400));

Expect(null, 2400, "A zero baseline must be unknown", Ago(25, 0));
Expect(30, 2400, "A zero point must be skipped for an older real one", Ago(25, 0), Ago(27, 2370));
Expect(null, 2400, "A negative baseline must be unknown", Ago(25, -1));
Expect(null, 0, "A zero current cutoff must be unknown", Ago(25, 2400));
Expect(null, -1, "A negative current cutoff must be unknown", Ago(25, 2400));

//wall clocks here disagree with the real order, so comparing local times would fail
var east = TimeSpan.FromHours(10);
var west = TimeSpan.FromHours(-8);
Expect(20, 2400, "The newest instant must win across offsets", At(now.AddHours(-30).ToOffset(east), 2350), At(now.AddHours(-26).ToOffset(west), 2380));
Expect(null, 2400, "A 23h old point must not count in any offset", At(now.AddHours(-23).ToOffset(west), 2380));
Expect(20, 2400, "A 25h old point must count in any offset", At(now.AddHours(-25).ToOffset(east), 2380));
Expect(20, 2400, "A point exactly 48h old must count in any offset", At(now.AddHours(-48).ToOffset(west), 2380));
var utcNow = now;
now = utcNow.ToOffset(east);
Expect(20, 2400, "The current time may carry its own offset", At(utcNow.AddHours(-23), 2390), At(utcNow.AddHours(-24), 2380));
Console.WriteLine($"Passed {checks} cutoff change checks.");
