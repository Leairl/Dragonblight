using Microsoft.EntityFrameworkCore;

//the only class that reads and writes LfgPostings. A posting is one of the player's characters (with its verified
//ratings) in a spec of its class, a bracket, the compositions they'd play and a note.
public class LfgPostingService(LfgDbContext db, LfgCharacterService characterStore, LfgBlizzardService blizzard, ILogger<LfgPostingService> logger)
{
    public const int MaxActivePerUser = 10;
    //only max-level characters can post (90 on retail and on MoP Classic)
    public const int PostingLevel = 90;
    //how a poster talks in games
    public static readonly string[] VoiceOptions = ["discord", "discord-mic", "in-game", "none"];

    public async Task<LfgPostingDto> Create(long userId, GameFlavor game, CreateLfgPostingRequest request)
    {
        var character = await characterStore.Own(userId, game, request.CharacterId);
        if (character.Level < PostingLevel)
        {
            throw new LfgException($"Only level {PostingLevel} characters can post; {character.Name} is level {character.Level}.");
        }

        var spec = LfgCatalog.Spec(game, character.ClassName, request.Spec.Trim());
        if (spec == null)
        {
            throw new LfgException($"{character.Name} is a {character.ClassName}; pick one of that class's specs.");
        }
        if (spec.Role == LfgRole.Tank)
        {
            throw new LfgException("LFG doesn't take tank specs; pick a healer or DPS spec.");
        }
        var (comps, problem) = LfgCatalog.CheckComps(game, request.Bracket, spec.Role, request.Comps);
        if (comps == null)
        {
            throw new LfgException(problem ?? "Those compositions can't be used.");
        }

        using var held = await LfgLock.Enter();
        var active = await db.Postings.CountAsync(p => p.UserId == userId && p.Status == LfgPostingStatus.Active);
        if (active >= MaxActivePerUser)
        {
            throw new LfgException($"You can have up to {MaxActivePerUser} postings. Close one first.");
        }
        var duplicate = await db.Postings.AnyAsync(p => p.UserId == userId && p.Status == LfgPostingStatus.Active
            && p.CharacterId == character.Id && p.Bracket == request.Bracket && p.Spec == spec.Name);
        if (duplicate)
        {
            throw new LfgException($"You already have a {Label(request.Bracket)} posting for {spec.Name} {character.Name}.");
        }

        string? note = null;
        if (!string.IsNullOrWhiteSpace(request.Note))
        {
            note = request.Note.Trim();
        }
        string? voice = null;
        if (!string.IsNullOrWhiteSpace(request.Voice))
        {
            voice = request.Voice.Trim().ToLowerInvariant();
            if (!VoiceOptions.Contains(voice))
            {
                throw new LfgException("Pick one of the voice options.");
            }
        }
        string? schedule = null;
        if (!string.IsNullOrWhiteSpace(request.Schedule))
        {
            schedule = request.Schedule.Trim();
        }
        var now = DateTimeOffset.UtcNow;
        var posting = new LfgPosting
        {
            UserId = userId,
            CharacterId = character.Id,
            Game = game,
            Bracket = request.Bracket,
            Spec = spec.Name,
            Role = spec.Role,
            Comps = LfgCatalog.CompsText(comps),
            Note = note,
            Voice = voice,
            Schedule = schedule,
            Status = LfgPostingStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Postings.Add(posting);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} posted {Game} {Spec} {Class} for {Bracket}", userId, game, spec.Name, character.ClassName, request.Bracket);
        var tags = await BattleTags([userId]);
        var xp = await characterStore.Experience(game, [userId]);
        return ToDto(posting, character, xp, tags.GetValueOrDefault(userId, ""), userId);
    }

    public async Task Close(long userId, long postingId)
    {
        using var held = await LfgLock.Enter();
        var posting = await db.Postings.FirstOrDefaultAsync(p => p.Id == postingId && p.UserId == userId);
        if (posting == null)
        {
            throw new LfgException("That posting isn't yours.");
        }
        posting.Status = LfgPostingStatus.Closed;
        posting.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    //the player's open postings in this game, newest first
    public async Task<List<LfgPostingDto>> Mine(long userId, GameFlavor game)
    {
        var list = await db.Postings.AsNoTracking()
            .Where(p => p.UserId == userId && p.Game == game && p.Status == LfgPostingStatus.Active)
            .OrderByDescending(p => p.CreatedAt)
            .ToListAsync();
        var characters = (await characterStore.ByIds(list.Select(p => p.CharacterId))).ToDictionary(c => c.Id);
        var tags = await BattleTags([userId]);
        var xp = await characterStore.Experience(game, [userId]);
        var result = new List<LfgPostingDto>();
        foreach (var p in list)
        {
            if (characters.TryGetValue(p.CharacterId, out var c))
            {
                result.Add(ToDto(p, c, xp, tags.GetValueOrDefault(userId, ""), userId));
            }
        }
        return result;
    }

    //the public board for one game: open postings of characters their owners still have, newest first
    //how recently a poster must have used the site for the "Active" filter
    public static readonly TimeSpan ActiveWindow = TimeSpan.FromHours(24);

    //dps: melee and ranged together (role names one of them); search: part of a character's name or realm, or of a
    //BattleTag for signed-in viewers; active: only posters who used the site within ActiveWindow
    public async Task<LfgBoardDto> Board(GameFlavor game, LfgBracket? bracket, LfgRole? role, bool dps, string? region,
        string[]? filter, int? minRating, string? search, bool active, LfgBoardSort sort, int page, int pageSize, long? viewerId)
    {
        var q = db.Postings.AsNoTracking().Where(p => p.Game == game && p.Status == LfgPostingStatus.Active);
        if (bracket != null)
        {
            q = q.Where(p => p.Bracket == bracket);
        }
        if (role != null)
        {
            q = q.Where(p => p.Role == role);
        }
        else if (dps)
        {
            q = q.Where(p => p.Role == LfgRole.Melee || p.Role == LfgRole.Ranged);
        }
        var postings = await q.OrderByDescending(p => p.CreatedAt).Take(1000).ToListAsync();

        //"Mage" takes every Mage, "Priest:Discipline" one spec
        var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in filter ?? [])
        {
            if (!string.IsNullOrWhiteSpace(f))
            {
                wanted.Add(f.Trim());
            }
        }

        //region, class and rating live on the character, so those filters run in memory over the (capped) list
        var characters = (await characterStore.ByIds(postings.Select(p => p.CharacterId))).ToDictionary(c => c.Id);
        var xp = await characterStore.Experience(game, postings.Select(p => p.UserId));
        var users = await Users(postings.Select(p => p.UserId));
        var activeSince = DateTimeOffset.UtcNow - ActiveWindow;
        string? term = null;
        if (!string.IsNullOrWhiteSpace(search))
        {
            term = search.Trim();
        }
        var rows = new List<(LfgPosting Posting, LfgCharacter Character, int Rating)>();
        foreach (var p in postings)
        {
            if (!characters.TryGetValue(p.CharacterId, out var c) || !c.Active)
            {
                continue;
            }
            if (!string.IsNullOrWhiteSpace(region) && c.Region != region)
            {
                continue;
            }
            if (wanted.Count > 0 && !wanted.Contains(c.ClassName) && !wanted.Contains(LfgCatalog.SpecKey(c.ClassName, p.Spec)))
            {
                continue;
            }
            var rating = LfgCharacterService.MatchRating(c, p.Bracket, xp);
            if (minRating != null && rating < minRating)
            {
                continue;
            }
            var user = users.GetValueOrDefault(p.UserId);
            if (active && (user == null || user.LastActiveAt < activeSince))
            {
                continue;
            }
            if (term != null && !Matches(term, c, user, viewerId != null))
            {
                continue;
            }
            rows.Add((p, c, rating));
        }
        //newest first already; highest rating first keeps newest first among equal ratings
        if (sort == LfgBoardSort.Rating)
        {
            rows = rows.OrderByDescending(x => x.Rating).ToList();
        }
        pageSize = Math.Clamp(pageSize, 1, 100);
        var shown = rows.Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToList();
        var items = shown.Select(x => BoardDto(x.Posting, x.Character, xp, users, viewerId)).ToList();
        //the example leads the first page while nothing is filtered
        var unfiltered = bracket == null && role == null && !dps && string.IsNullOrWhiteSpace(region) && wanted.Count == 0
            && minRating == null && term == null && !active;
        if (unfiltered && Math.Max(page, 1) == 1)
        {
            var example = await ExampleDto(game, viewerId);
            if (example != null)
            {
                items.Insert(0, example);
            }
        }
        return new LfgBoardDto { Items = items, Total = rows.Count };
    }

    public async Task<LfgPostingDto?> ExampleDto(GameFlavor game, long? viewerId)
    {
        var example = await blizzard.Example(game);
        if (example == null)
        {
            return null;
        }
        var c = example.Character;
        var xp = new ClassExperience(new() { [(c.UserId, c.ClassName)] = new ClassBest(c.Best2v2, c.Best3v3, c.Best5v5) });
        var dto = ToDto(example.Posting, c, xp, "", viewerId);
        dto.Mine = false;
        dto.Example = true;
        return dto;
    }

    //one open posting for the board's player card, or null when it's closed or in another game
    public async Task<LfgPostingDto?> One(GameFlavor game, long postingId, long? viewerId)
    {
        var p = await db.Postings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == postingId && x.Game == game && x.Status == LfgPostingStatus.Active);
        if (p == null)
        {
            return null;
        }
        var c = (await characterStore.ByIds([p.CharacterId])).FirstOrDefault();
        if (c == null || !c.Active)
        {
            return null;
        }
        var xp = await characterStore.Experience(game, [p.UserId]);
        var users = await Users([p.UserId]);
        return BoardDto(p, c, xp, users, viewerId);
    }

    //a posting as visitors see it: BattleTags are how players reach each other, so only signed-in players get them
    private static LfgPostingDto BoardDto(LfgPosting p, LfgCharacter c, ClassExperience xp, Dictionary<long, LfgUser> users, long? viewerId)
    {
        var user = users.GetValueOrDefault(p.UserId);
        var tag = "";
        if (viewerId != null && user != null)
        {
            tag = user.BattleTag;
        }
        var dto = ToDto(p, c, xp, tag, viewerId);
        dto.LastActiveAt = user?.LastActiveAt;
        if (viewerId == null && user != null)
        {
            dto.LastActiveAt = Hour(user.LastActiveAt);
        }
        return dto;
    }

    //the exact time is the same on all of a player's postings, which would tell signed-out visitors whose they are
    private static DateTimeOffset Hour(DateTimeOffset time)
    {
        return new DateTimeOffset(time.UtcTicks - time.UtcTicks % TimeSpan.TicksPerHour, TimeSpan.Zero);
    }

    private static bool Matches(string term, LfgCharacter c, LfgUser? user, bool signedIn)
    {
        if (c.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || c.RealmName.Contains(term, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }
        //signed-out visitors don't see BattleTags, so they can't find players by them either
        return signedIn && user != null && user.BattleTag.Contains(term, StringComparison.OrdinalIgnoreCase);
    }

    private Task<Dictionary<long, LfgUser>> Users(IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        return db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id);
    }

    private Task<Dictionary<long, string>> BattleTags(IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        return db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.BattleTag);
    }

    public static LfgPostingDto ToDto(LfgPosting p, LfgCharacter c, ClassExperience xp, string battleTag, long? viewerId)
    {
        return new LfgPostingDto
        {
            Id = p.Id,
            Bracket = p.Bracket,
            Spec = p.Spec,
            Role = p.Role,
            Comps = LfgCatalog.ParseComps(p.Comps),
            Note = p.Note,
            Voice = p.Voice,
            Schedule = p.Schedule,
            Status = p.Status,
            Character = LfgCharacterService.ToDto(c, xp),
            BattleTag = battleTag,
            MatchRating = LfgCharacterService.MatchRating(c, p.Bracket, xp),
            Mine = viewerId == p.UserId,
            CreatedAt = p.CreatedAt,
        };
    }

    public static string Label(LfgBracket bracket)
    {
        if (bracket == LfgBracket.TwoVsTwo)
        {
            return "2v2";
        }
        return "3v3";
    }
}
