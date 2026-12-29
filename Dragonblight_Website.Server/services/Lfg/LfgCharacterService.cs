using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

//reads LfgCharacters. The rows come from the player's Battle.net account and their ratings from Blizzard
//(LfgBlizzardService writes them); players can't add or edit characters themselves.
public partial class LfgCharacterService(LfgDbContext db)
{
    //the player's characters in this game: rated ones first, then by level and name
    public async Task<List<LfgCharacter>> Characters(long userId, GameFlavor game)
    {
        var list = await db.Characters.AsNoTracking()
            .Where(c => c.UserId == userId && c.Game == game && c.Active)
            .ToListAsync();
        return list.OrderByDescending(c => Math.Max(c.Rating2v2, c.Rating3v3))
            .ThenByDescending(c => Math.Max(c.Best2v2, c.Best3v3))
            .ThenByDescending(c => c.Level)
            .ThenBy(c => c.Name)
            .ToList();
    }

    //XP per player and class: the highest personal rating among their characters of that class in this game
    public async Task<ClassExperience> Experience(GameFlavor game, IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        var rows = await db.Characters.AsNoTracking()
            .Where(c => ids.Contains(c.UserId) && c.Game == game && c.Active)
            .Select(c => new { c.UserId, c.ClassName, c.Best2v2, c.Best3v3, c.Best5v5 })
            .ToListAsync();
        var best = rows.GroupBy(c => (c.UserId, c.ClassName))
            .ToDictionary(g => g.Key, g => new ClassBest(g.Max(c => c.Best2v2), g.Max(c => c.Best3v3), g.Max(c => c.Best5v5)));
        return new ClassExperience(best);
    }

    public Task<List<LfgCharacter>> ByIds(IEnumerable<long> ids)
    {
        var set = ids.Distinct().ToList();
        return db.Characters.AsNoTracking().Where(c => set.Contains(c.Id)).ToListAsync();
    }

    //one of the player's own characters in any game, not removed: profile icons can come from any of them
    public async Task<LfgCharacter> OwnAnyGame(long userId, long characterId)
    {
        var row = await db.Characters.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == characterId && c.UserId == userId && c.Active);
        if (row == null)
        {
            throw new LfgException("That character isn't on your Battle.net account. Sign in again to bring in new characters.");
        }
        return row;
    }

    //one of the player's own characters in this game, not removed
    public async Task<LfgCharacter> Own(long userId, GameFlavor game, long characterId)
    {
        var row = await db.Characters.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == characterId && c.UserId == userId && c.Game == game && c.Active);
        if (row == null)
        {
            throw new LfgException("That character isn't on your Battle.net account. Sign in again to bring in new characters.");
        }
        return row;
    }

    //the owner shows or hides one of their characters on the profiles' alt lists
    public async Task SetHiddenFromAlts(long userId, GameFlavor game, long characterId, bool hidden)
    {
        var row = await db.Characters.FirstOrDefaultAsync(c => c.Id == characterId && c.UserId == userId && c.Game == game && c.Active);
        if (row == null)
        {
            throw new LfgException("That character isn't on your Battle.net account.");
        }
        row.HiddenFromAlts = hidden;
        await db.SaveChangesAsync();
    }

    //the characters in one game and region their owners hid from alt lists, as "realm-slug/name" in lower case
    public async Task<HashSet<string>> HiddenFromAlts(GameFlavor game, string region)
    {
        var rows = await db.Characters.AsNoTracking()
            .Where(c => c.Game == game && c.Region == region && c.Active && c.HiddenFromAlts)
            .Select(c => new { c.RealmSlug, c.Name })
            .ToListAsync();
        return rows.Select(c => AltKey(c.RealmSlug, c.Name)).ToHashSet();
    }

    //the same characters by Blizzard's id
    public async Task<HashSet<long>> HiddenIdsFromAlts(GameFlavor game, string region)
    {
        var ids = await db.Characters.AsNoTracking()
            .Where(c => c.Game == game && c.Region == region && c.Active && c.HiddenFromAlts)
            .Select(c => c.BlizzardId)
            .ToListAsync();
        return ids.ToHashSet();
    }

    public static string AltKey(string realmSlug, string name)
    {
        return realmSlug.ToLowerInvariant() + "/" + name.ToLowerInvariant();
    }

    //the rating a posting is shown by: the character's current rating in the bracket, else its class's XP
    public static int MatchRating(LfgCharacter c, LfgBracket bracket, ClassExperience xp)
    {
        var best = xp.For(c);
        if (bracket == LfgBracket.TwoVsTwo)
        {
            if (c.Rating2v2 > 0)
            {
                return c.Rating2v2;
            }
            return best.Best2v2;
        }
        if (c.Rating3v3 > 0)
        {
            return c.Rating3v3;
        }
        return best.Best3v3;
    }

    //the realm as profile links spell it: lower case, spaces to dashes, no apostrophes ("Mal'Ganis" -> "malganis")
    public static string Slug(string realm)
    {
        return Spaces().Replace(realm.Trim().ToLowerInvariant().Replace("'", ""), "-");
    }

    public static LfgCharacterDto ToDto(LfgCharacter c, ClassExperience xp)
    {
        var best = xp.For(c);
        return new LfgCharacterDto
        {
            Id = c.Id,
            Name = c.Name,
            Level = c.Level,
            RealmName = c.RealmName,
            RealmSlug = c.RealmSlug,
            Region = c.Region,
            ClassName = c.ClassName,
            Rating2v2 = c.Rating2v2,
            Rating3v3 = c.Rating3v3,
            Best2v2 = best.Best2v2,
            Best3v3 = best.Best3v3,
            Best5v5 = best.Best5v5,
            RatingsUpdatedAt = c.RatingsUpdatedAt,
            HiddenFromAlts = c.HiddenFromAlts,
        };
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}

//the XP of each player's classes (see LfgCharacterService.Experience)
public class ClassExperience(Dictionary<(long UserId, string ClassName), ClassBest> best)
{
    //the best of the character's class on its owner's account, never below the character's own
    public ClassBest For(LfgCharacter c)
    {
        var found = best.GetValueOrDefault((c.UserId, c.ClassName)) ?? new ClassBest(0, 0, 0);
        return new ClassBest(Math.Max(found.Best2v2, c.Best2v2), Math.Max(found.Best3v3, c.Best3v3), Math.Max(found.Best5v5, c.Best5v5));
    }
}

//the highest personal rating per bracket
public record ClassBest(int Best2v2, int Best3v3, int Best5v5);
