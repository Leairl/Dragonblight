using Dragonblight_Website.Server.Helpers;
using Place = Dragonblight_Website.Server.Helpers.LadderMove.Place;

var checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }

//ranks worked out from scratch, the way Blizzard does it: one more than the number of players above
List<Place> Ranked(IEnumerable<int> ratings)
{
    var sorted = ratings.OrderByDescending(r => r).ToList();
    return sorted.Select(r => new Place(r, 1 + sorted.Count(o => o > r))).ToList();
}

//moving one player must give the same ladder as ranking everyone again
var random = new Random(7);
for (var round = 0; round < 5000; round++)
{
    var ratings = Enumerable.Range(0, random.Next(1, 30)).Select(_ => random.Next(100, 112)).ToList();
    var ladder = Ranked(ratings);
    var index = random.Next(ladder.Count);
    var oldRating = ladder[index].Rating;
    var newRating = random.Next(98, 114);
    var others = ladder.ToList();
    others.RemoveAt(index);
    var place = LadderMove.Find(others, oldRating, newRating);
    var moved = others.Select(o => o with { Rank = o.Rank + LadderMove.Shift(o.Rating, oldRating, newRating) }).ToList();
    moved.Insert(place.Index, new Place(newRating, place.Rank));
    if (!moved.SequenceEqual(Ranked(others.Select(o => o.Rating).Append(newRating))))
    {
        throw new Exception($"{string.Join(",", ladder.Select(l => l.Rating))}: {oldRating} to {newRating} gave {string.Join(" ", moved)}");
    }
}
checks++;

//rank 3 is missing: the sync couldn't store that player
Place[] gap = [new(3000, 1), new(2900, 2), new(2700, 4), new(2600, 5)];
Check(LadderMove.Find([gap[0], gap[1], gap[2]], 2600, 2750) == (2, 4), "A gap in the stored ladder must not change the ranks below it");
Check(LadderMove.Shift(2700, 2600, 2750) == 1, "A player who is passed moves down one");
Check(LadderMove.Find([], 2000, 2100) == (0, 1), "The only player is first");
Console.WriteLine($"Passed {checks} ladder move checks.");
