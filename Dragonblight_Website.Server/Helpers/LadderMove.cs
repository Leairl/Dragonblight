namespace Dragonblight_Website.Server.Helpers;

//Where a player goes on a ladder when only their rating changed. Blizzard gives tied players the same
//rank and skips the ranks they fill (1, 1, 3), so a rank is one more than the number of players above.
public static class LadderMove
{
    //one player on a ladder: what decides the order, and the rank shown
    public readonly record struct Place(int Rating, int Rank);

    //The index the player ends up at and their rank there. "others" is the ladder without them, top first.
    //Ranks are taken from the neighbours, not from the index: a player the sync failed to store leaves a gap.
    public static (int Index, int Rank) Find(IReadOnlyList<Place> others, int oldRating, int newRating)
    {
        var index = 0;
        while (index < others.Count && others[index].Rating >= newRating)
        {
            index++;
        }
        if (index > 0 && others[index - 1].Rating == newRating)
        {
            var tied = others[index - 1];
            return (index, tied.Rank + Shift(tied.Rating, oldRating, newRating));
        }
        if (index < others.Count)
        {
            var below = others[index];
            return (index, below.Rank + Shift(below.Rating, oldRating, newRating) - 1);
        }
        if (index == 0)
        {
            return (0, 1);
        }
        //last on the ladder: under everyone who shares the rank above
        var above = others[index - 1];
        var sharing = others.Count(o => o.Rating == above.Rating);
        return (index, above.Rank + Shift(above.Rating, oldRating, newRating) + sharing);
    }

    //how far another player's rank moves: down one when the player passes them, up one when the player falls below
    public static int Shift(int otherRating, int oldRating, int newRating)
    {
        var shift = 0;
        if (newRating > otherRating)
        {
            shift++;
        }
        if (oldRating > otherRating)
        {
            shift--;
        }
        return shift;
    }
}
