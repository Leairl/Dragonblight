using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;

//The alt list's rules: which brackets to ask Blizzard for, ladder ratings beside exact ones, and what is pending.
//No credentials, Blizzard requests or running Redis required.
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception(message);
    }
    checks++;
}

LadderBracket Spec(string ladder, string className, string specName, int id) => new()
{
    Slug = LadderNames.ForSpec(ladder, className, specName),
    Ladder = ladder,
    ClassName = className,
    SpecName = specName,
    SpecId = id
};
GuildRating OnLadder(string ladder, int rating) => new(GuildScoring.BracketOf(ladder), ladder, rating, 1, 1);
CharacterPvpSummary Summary(params string[] brackets) => new()
{
    Brackets = brackets.Select(b => new Self { Href = new Uri("https://us.api.blizzard.com/profile/wow/character/area-52/bob/pvp-bracket/" + b + "?namespace=profile-us") }).ToArray()
};

var brackets = GameFlavor.Retail.Brackets();
List<LadderBracket> ladderBrackets =
[
    new LadderBracket { Slug = "2v2", Ladder = "2v2" },
    new LadderBracket { Slug = "shuffle-overall", Ladder = "shuffle" },
    Spec("shuffle", "Rogue", "Subtlety", 261),
    Spec("blitz", "Rogue", "Subtlety", 261),
    Spec("shuffle", "Rogue", "Outlaw", 260),
    Spec("shuffle", "Mage", "Frost", 64),
];
var now = new DateTimeOffset(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);

//---- the brackets to ask for ----
var played = AltRatings.PlayedBrackets(Summary("2v2", "shuffle-rogue-subtlety"));
Check(played.SetEquals(["2v2", "shuffle-rogue-subtlety"]), "The brackets are read from their links");
Check(AltRatings.PlayedBrackets(new CharacterPvpSummary()).Count == 0, "A summary without brackets has none");
Check(AltRatings.PlayedBrackets(new CharacterPvpSummary { Brackets = [new Self()] }).Count == 0, "A link that is missing is skipped");

var rogue = AltRatings.SpecBrackets(ladderBrackets, "Rogue");
Check(rogue.Count == 3 && rogue.All(b => b.ClassName == "Rogue"), "Only the class's own spec ladders");
Check(AltRatings.SpecBrackets(ladderBrackets, null).Count == 0, "No spec ladders without a class");

Check(AltRatings.BracketsToAsk(played, brackets, rogue, []).SequenceEqual(["2v2", "shuffle-rogue-subtlety"]), "Only the played brackets are asked for");
Check(AltRatings.BracketsToAsk([], brackets, rogue, []).Count == 0, "Nothing is asked for a character without PvP");
Check(AltRatings.BracketsToAsk(null, brackets, rogue, []).Count == brackets.Count + 3, "Everything is asked for when the played brackets aren't known");
Check(AltRatings.BracketsToAsk(played, brackets, rogue, [OnLadder("3v3", 1800), OnLadder("shuffle-overall", 1700)])
    .SequenceEqual(["2v2", "3v3", "shuffle-rogue-subtlety"]), "A bracket whose ladder lists the character is asked for too");

//---- Blizzard's answers: 0 is unplayed, left out is unknown ----
var complete = AltRatings.FromAnswers([("2v2", 1500), ("shuffle-rogue-subtlety", 1600), ("blitz-rogue-subtlety", 0)], brackets, rogue);
Check(complete.Ratings.Keys.ToHashSet().SetEquals(brackets), "A complete answer has every bracket");
Check(complete.Ratings["2v2"] == 1500 && complete.Ratings["3v3"] == 0, "A bracket that wasn't played is 0");
Check(complete.SoloRatings.Single() is { SpecId: 261, Ladder: "shuffle", Rating: 1600 }, "A spec without a rating isn't listed");
var partial = AltRatings.FromAnswers([("2v2", 1500), ("3v3", null), ("shuffle-rogue-subtlety", null)], brackets, rogue);
Check(!partial.Ratings.ContainsKey("3v3") && partial.Ratings["2v2"] == 1500, "A bracket Blizzard didn't answer for is left out");
Check(partial.SoloRatings.Count == 0, "So is a spec");

//---- what is stored ----
StoredAlt Stored(TimeSpan age) => new()
{
    Id = 1,
    Name = "Bob",
    Realm = "area-52",
    ClassName = "Rogue",
    Ratings = new() { ["2v2"] = 1500, ["3v3"] = 0, ["rbg"] = 0 },
    SoloRatings = [AltRatings.Solo(rogue[0], 1600)],
    Season = 42,
    CheckedAt = now - age
};
Check(!AltRatings.IsUsable(null, 42, now), "An alt that isn't stored is unknown");
Check(AltRatings.IsUsable(Stored(TimeSpan.FromDays(2)), 42, now), "An old alt can still be shown");
Check(!AltRatings.IsUsable(Stored(TimeSpan.FromDays(8)), 42, now), "But not after a week");
Check(!AltRatings.IsUsable(Stored(TimeSpan.Zero), 43, now), "Last season's ratings aren't this season's");
Check(AltRatings.IsUsable(Stored(TimeSpan.Zero), 0, now), "A season that couldn't be read doesn't throw the ratings away");
Check(AltRatings.IsUsable(Stored(TimeSpan.Zero) with { Missing = true, Season = 0 }, 42, now), "A missing character stays missing");
Check(!AltRatings.IsStale(Stored(TimeSpan.FromHours(11)), now) && AltRatings.IsStale(Stored(TimeSpan.FromHours(13)), now), "Checked again after twelve hours");

//---- ladder ratings beside exact ones ----
List<GuildRating> ladder = [OnLadder("2v2", 1700), OnLadder("shuffle-rogue-subtlety", 1900), OnLadder("blitz-overall", 2000)];
var exact = AltRatings.Show(Stored(TimeSpan.FromHours(4)), null, ladder, ladderBrackets, now);
Check(exact.Ratings["2v2"] == 1500 && exact.SoloRatings.Single().Rating == 1600 && !exact.Pending, "Exact ratings are kept over the ladders'");

var old = Stored(TimeSpan.FromDays(2));
var overlaid = AltRatings.Show(old, null, ladder, ladderBrackets, now);
Check(overlaid.Ratings["2v2"] == 1700 && overlaid.Ratings["3v3"] == 0, "After a day the ladders' ratings go over the stored ones");
Check(overlaid.SoloRatings.Single().Rating == 1900 && !overlaid.Pending, "A spec's rating is replaced, not listed twice");
Check(old.Ratings["2v2"] == 1500 && old.SoloRatings.Single().Rating == 1600, "The stored alt isn't changed by showing it");

var onlyLadder = AltRatings.Show(null, "Rogue", ladder, ladderBrackets, now);
Check(onlyLadder.Pending && onlyLadder.ClassName == "Rogue" && onlyLadder.Ratings["2v2"] == 1700, "Ladder ratings alone are pending");
Check(!onlyLadder.Ratings.ContainsKey("3v3"), "A bracket the ladders don't list isn't called unplayed");
Check(onlyLadder.SoloRatings.Single() is { SpecId: 261, Ladder: "shuffle", Rating: 1900 }, "An overall ladder has no spec to show");
var nothing = AltRatings.Show(null, null, [], ladderBrackets, now);
Check(nothing.Pending && nothing.ClassName == null && nothing.Ratings.Count == 0 && nothing.SoloRatings.Count == 0,
    "Nothing known is pending, without a class or a rating");
Check(AltRatings.Show(Stored(TimeSpan.Zero) with { Incomplete = true }, null, [], ladderBrackets, now).Pending, "A rating Blizzard didn't answer is pending");

Console.WriteLine($"{checks} checks passed");
