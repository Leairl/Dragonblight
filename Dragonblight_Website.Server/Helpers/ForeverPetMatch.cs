//Tells whether two WoW: Forever characters are on one battle.net account. Collections belong to the account
//there, and every pet in them has an id of its own, so an account's characters all list the same pet ids and
//no one else's.
public static class ForeverPetMatch
{
    //The pets a character is filed under: the lowest ids, which are the account's oldest pets. New pets get higher
    //ids, so they never push a filed one out, and an account has to release dozens before two of its characters
    //read at different times have none in common.
    public const int MaxFiled = 50;

    //a missing id reads as 0, which every character would share
    public static int[] Filed(IEnumerable<int> petIds)
    {
        return petIds.Where(id => id > 0).Distinct().Order().Take(MaxFiled).ToArray();
    }

    //Half of the shorter list, not a single pet: characters read at different times can differ by a few pets,
    //and one pet that somehow moved between two accounts must not join them.
    public static bool SameAccount(IReadOnlyCollection<int> a, IReadOnlyCollection<int> b)
    {
        if (a.Count == 0 || b.Count == 0)
        {
            return false;
        }
        var shared = a.Intersect(b).Count();
        return shared > 0 && shared * 2 >= Math.Min(a.Count, b.Count);
    }
}
