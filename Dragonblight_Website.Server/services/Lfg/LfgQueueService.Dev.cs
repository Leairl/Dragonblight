using Microsoft.EntityFrameworkCore;

//only on a local development run (LfgController checks): puts the signed-in player in a found group with two made-up
//players, a Restoration Druid and a Frost Mage around 2500, to see the group page without a real match
public partial class LfgQueueService
{
    private record TestPlayer(long BattleNetId, string BattleTag, string Name, string ClassName, string Spec, LfgRole Role,
        int Rating, int Best, string[] Comp);

    private static readonly TestPlayer[] TestPlayers =
    [
        new(-2500001, "Treeform#2510", "Treeform", "Druid", "Restoration", LfgRole.Healer, 2510, 2640,
            [LfgCatalog.SpecKey("Mage", "Frost"), LfgCatalog.AnyDps]),
        new(-2500002, "Frostbyte#2490", "Frostbyte", "Mage", "Frost", LfgRole.Ranged, 2490, 2575,
            [LfgCatalog.SpecKey("Druid", "Restoration"), LfgCatalog.AnyDps]),
    ];

    public async Task<long> DevTestMatch(long userId, GameFlavor game)
    {
        var posting = await db.Postings.FirstOrDefaultAsync(p => p.UserId == userId && p.Game == game && p.Status == LfgPostingStatus.Active);
        if (posting == null)
        {
            throw new LfgException("Post a character first.");
        }
        var character = await db.Characters.FirstAsync(c => c.Id == posting.CharacterId);
        var now = DateTimeOffset.UtcNow;

        //2v2 has room for one of them: the druid for a DPS, the mage for a healer
        var players = TestPlayers.ToList();
        if (posting.Bracket == LfgBracket.TwoVsTwo)
        {
            var wanted = LfgRole.Healer;
            if (posting.Role == LfgRole.Healer)
            {
                wanted = LfgRole.Ranged;
            }
            players = players.Where(p => p.Role == wanted).ToList();
        }

        var group = new LfgGroup { Game = game, Bracket = posting.Bracket, Region = character.Region, Status = LfgGroupStatus.Proposed, CreatedAt = now };
        db.Groups.Add(group);
        await db.SaveChangesAsync();

        //the player's own place: their waiting queue entry for this posting, or a new one
        var entry = await db.QueueEntries.FirstOrDefaultAsync(e => e.PostingId == posting.Id && e.Status == LfgQueueStatus.Queued);
        var xp = await characterStore.Experience(game, [userId]);
        var rating = LfgCharacterService.MatchRating(character, posting.Bracket, xp);
        if (entry == null)
        {
            entry = NewEntry(posting, character.Region, LfgCatalog.SpecKey(character.ClassName, posting.Spec), rating, now);
            db.QueueEntries.Add(entry);
        }
        entry.Status = LfgQueueStatus.Matched;
        entry.GroupId = group.Id;
        await db.SaveChangesAsync();
        db.GroupMembers.Add(Member(group.Id, entry, character, posting.Spec, rating, null, now));

        foreach (var p in players)
        {
            var (testPosting, testCharacter) = await TestPosting(p, game, character.Region, posting.Bracket, now);
            var testEntry = NewEntry(testPosting, character.Region, LfgCatalog.SpecKey(p.ClassName, p.Spec), p.Rating, now);
            testEntry.Status = LfgQueueStatus.Matched;
            testEntry.GroupId = group.Id;
            db.QueueEntries.Add(testEntry);
            await db.SaveChangesAsync();
            //they've already accepted, so the group waits only on the player
            db.GroupMembers.Add(Member(group.Id, testEntry, testCharacter, p.Spec, p.Rating, true, now));
        }
        await db.SaveChangesAsync();
        logger.LogInformation("LFG dev test group {GroupId} for user {UserId}", group.Id, userId);
        return group.Id;
    }

    //the made-up player's account, character and open posting, made the first time and kept up to date after
    private async Task<(LfgPosting, LfgCharacter)> TestPosting(TestPlayer p, GameFlavor game, string region, LfgBracket bracket, DateTimeOffset now)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.BattleNetId == p.BattleNetId);
        if (user == null)
        {
            user = new LfgUser { BattleNetId = p.BattleNetId, BattleTag = p.BattleTag, CreatedAt = now, LastSignInAt = now };
            db.Users.Add(user);
        }
        user.LastActiveAt = now;
        await db.SaveChangesAsync();

        var character = await db.Characters.FirstOrDefaultAsync(c => c.UserId == user.Id && c.Game == game && c.Region == region && c.Name == p.Name);
        if (character == null)
        {
            character = new LfgCharacter
            {
                UserId = user.Id,
                Game = game,
                Region = region,
                Name = p.Name,
                RealmName = "Area 52",
                RealmSlug = "area-52",
                ClassName = p.ClassName,
            };
            db.Characters.Add(character);
        }
        character.Active = true;
        character.Level = LfgPostingService.PostingLevel;
        character.Rating3v3 = p.Rating;
        character.Best3v3 = p.Best;
        character.Rating2v2 = p.Rating - 120;
        character.Best2v2 = p.Best - 90;
        character.RatingsUpdatedAt = now;
        await db.SaveChangesAsync();

        var posting = await db.Postings.FirstOrDefaultAsync(x => x.CharacterId == character.Id && x.Bracket == bracket && x.Status == LfgPostingStatus.Active);
        if (posting == null)
        {
            var comps = new List<List<string>> { p.Comp.ToList() };
            if (bracket == LfgBracket.TwoVsTwo)
            {
                comps = [[p.Comp[0]]];
            }
            posting = new LfgPosting
            {
                UserId = user.Id,
                CharacterId = character.Id,
                Game = game,
                Bracket = bracket,
                Spec = p.Spec,
                Role = p.Role,
                Comps = LfgCatalog.CompsText(comps),
                Voice = "discord",
                Status = LfgPostingStatus.Active,
                CreatedAt = now,
                UpdatedAt = now,
            };
            db.Postings.Add(posting);
            await db.SaveChangesAsync();
        }
        return (posting, character);
    }

    private static LfgQueueEntry NewEntry(LfgPosting posting, string region, string specKey, int rating, DateTimeOffset now)
    {
        return new LfgQueueEntry
        {
            PostingId = posting.Id,
            UserId = posting.UserId,
            Game = posting.Game,
            Bracket = posting.Bracket,
            Region = region,
            Role = posting.Role,
            SpecKey = specKey,
            Rating = rating,
            Comps = posting.Comps,
            RatingRange = DefaultRange,
            Status = LfgQueueStatus.Queued,
            QueuedAt = now,
        };
    }

    private static LfgGroupMember Member(long groupId, LfgQueueEntry entry, LfgCharacter c, string spec, int rating, bool? accepted, DateTimeOffset now)
    {
        DateTimeOffset? responded = null;
        if (accepted != null)
        {
            responded = now;
        }
        return new LfgGroupMember
        {
            GroupId = groupId,
            EntryId = entry.Id,
            UserId = entry.UserId,
            CharacterId = c.Id,
            CharacterName = c.Name,
            RealmName = c.RealmName,
            RealmSlug = c.RealmSlug,
            ClassName = c.ClassName,
            Spec = spec,
            Role = entry.Role,
            Rating = rating,
            Accepted = accepted,
            RespondedAt = responded,
        };
    }
}
