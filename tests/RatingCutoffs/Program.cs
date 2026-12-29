using Dragonblight_Website.Server.Helpers;

var now = new DateTimeOffset(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
var checks = 0;
void Same<T>(T expected, T actual, string message)
{
    if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{message}: expected {expected}, got {actual}");
    checks++;
}
EstimateHistoryPoint At(double hours, int cutoff) => new() { Time = now.AddHours(hours), RatingCutoff = cutoff };
int? Cutoff(params EstimateHistoryPoint[] history) => RatingCutoffs.CutoffAt(history, now);
TitleCutoffs Title(string name, params EstimateHistoryPoint[] history) => new(name, [.. history]);

Same<int?>(null, Cutoff(), "No history must be unknown");
Same<int?>(2400, Cutoff(At(-5, 2390), At(-1, 2400), At(1, 2410)), "The latest cutoff saved by then must be used");
Same<int?>(2400, Cutoff(At(1, 2410), At(-1, 2400), At(-5, 2390)), "The order of the history must not matter");
Same<int?>(2400, Cutoff(At(0, 2400), At(-1, 2390)), "A cutoff saved at that exact time must count");
Same<int?>(2400, Cutoff(At(-20, 2400), At(0.1, 2410)), "An earlier cutoff must win over a closer later one");
Same<int?>(2400, Cutoff(At(-24, 2400)), "A cutoff exactly a day old must count");
Same<int?>(null, Cutoff(At(-24.1, 2400)), "A cutoff over a day old must not count");
Same<int?>(2410, Cutoff(At(6, 2410), At(8, 2420)), "Before the first save, one within 6 hours must count");
Same<int?>(null, Cutoff(At(6.1, 2410)), "A cutoff first saved much later must not count");
Same<int?>(null, Cutoff(At(-100, 2400), At(100, 2400)), "The middle of a big gap must be unknown");
Same<int?>(2410, Cutoff(At(-100, 2400), At(2, 2410)), "The end of a big gap must use the cutoff saved soon after");
Same<int?>(2390, Cutoff(At(-1, 0), At(-2, 2390)), "A zero cutoff must be skipped");
Same<int?>(2400, RatingCutoffs.CutoffAt([new() { Time = now.AddHours(-1).ToOffset(TimeSpan.FromHours(10)), RatingCutoff = 2400 }], now), "Offsets must not matter");

var rankOne = Title("Grievous Gladiator (3v3)", At(-1, 2600));
var gladiator = Title("Gladiator (3v3)", At(-1, 2100));
(string?, int?) Find(int rating, params TitleCutoffs[] titles) => RatingCutoffs.Find(rating, now, titles);
Same<(string?, int?)>(("Grievous Gladiator (3v3)", 2600), Find(2600, gladiator, rankOne), "A rating on the cutoff must have the title");
Same<(string?, int?)>(("Gladiator (3v3)", 2100), Find(2599, rankOne, gladiator), "One under rank one must be Gladiator");
Same<(string?, int?)>((null, 2100), Find(2099, rankOne, gladiator), "Under every cutoff must give the lowest one");
Same<(string?, int?)>((null, null), Find(3000), "A ladder with no titles must be unknown");
Same<(string?, int?)>((null, null), Find(3000, Title("Gladiator", At(-90, 2100))), "No cutoff known then must give no title, however high the rating");
Same<(string?, int?)>(("Gladiator", 2100), Find(3000, Title("Rank One", At(-90, 2600)), Title("Gladiator", At(-1, 2100))), "A title with no cutoff known must be left out");
Same<(string?, int?)>(("Rank One", 576), Find(600, Title("Rank One", At(-1, 576)), Title("Gladiator", At(-1, 576))), "Tied cutoffs must keep the first title");
var moved = Title("Gladiator", At(-30, 2300), At(-3, 2450), At(3, 2500));
Same<(string?, int?)>(("Gladiator", 2300), RatingCutoffs.Find(2400, now.AddHours(-10), [moved]), "Over the cutoff then, though it later rose past them");
Same<(string?, int?)>((null, 2450), RatingCutoffs.Find(2400, now, [moved]), "The same rating later must be short of the raised cutoff");

List<EstimateHistoryPoint> alliance = [At(-9, 2700), At(-6, 2710), At(-3, 2720)];
List<EstimateHistoryPoint> horde = [At(-6 + 0.01, 2690)];
var filled = RatingCutoffs.FillFromOtherFaction(horde, alliance);
Same("2700,2690,2720", string.Join(",", filled.Select(p => p.RatingCutoff)), "Only the syncs a faction is missing must be filled");
Same("2700,2710,2720", string.Join(",", RatingCutoffs.FillFromOtherFaction(alliance, horde).Select(p => p.RatingCutoff)), "A full history must keep its own cutoffs");
Same(3, RatingCutoffs.FillFromOtherFaction([], alliance).Count, "An empty history must take the other's");

Same("Venomous Gladiator", RatingCutoffs.CleanTitle("Venomous Gladiator: Midnight Season 2"), "Retail rank one");
Same("Grievous Gladiator (3v3)", RatingCutoffs.CleanTitle("Grievous Gladiator: Season 14 (3v3)"), "Classic rank one");
Same("Hero of the Faction", RatingCutoffs.CleanTitle("[DNT] Hero of the Faction - Season 14"), "Classic RBG");
Same("Hero of the Horde: Venomous", RatingCutoffs.CleanTitle("Hero of the Horde: Venomous"), "Retail RBG");
Same("", RatingCutoffs.CleanTitle(null), "No name");
Console.WriteLine($"Passed {checks} rating cutoff checks.");
