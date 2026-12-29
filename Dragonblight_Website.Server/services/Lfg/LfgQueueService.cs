using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

//the only class that reads and writes LfgQueueEntries, LfgGroups, LfgGroupMembers and LfgGroupMessages.
//A posting joins the queue. When 2 (2v2) or 3 (3v3) queued players in the same game and region make a group with
//exactly one healer, where for each of them the others are one of the compositions they listed, and their ratings
//are no further apart than any of their rating ranges allow, they're proposed as a group. The group waits until
//everyone accepts; if anyone declines it falls apart, and the others go back into the queue, keeping their place.
public partial class LfgQueueService(LfgDbContext db, LfgCharacterService characterStore, LfgEmailService email,
    LfgLimits limits, ILogger<LfgQueueService> logger)
{
    private const int CandidateLimit = 200;

    //after someone declines a group, or closes a formed one, they and its other players aren't put together again for
    //this long; much longer once the same two had it happen twice
    private static readonly TimeSpan ApartAfterOne = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan ApartAfterMore = TimeSpan.FromHours(24);
    private const int DeclinesForMore = 2;
    //how long someone who declined waits before queueing again: by how many times they did in the last hours
    private static readonly TimeSpan DeclineMemory = TimeSpan.FromHours(6);
    private static readonly TimeSpan[] DeclineWaits =
        [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1)];

    private const int LongestMessage = 2000;
    private const int MessagesShown = 200;
    private static readonly LfgLimit MessagesPerMinute = new(20, TimeSpan.FromMinutes(1));
    private static readonly LfgLimit MessagesPerDay = new(1000, TimeSpan.FromDays(1));

    //the rating ranges a player can pick: how far apart the group's ratings may be
    public const int DefaultRange = 100;
    public static readonly int[] Ranges = [100, 150, 200, 300, 400, 500];

    private static int CheckRange(int? range)
    {
        if (range == null)
        {
            return DefaultRange;
        }
        if (!Ranges.Contains(range.Value))
        {
            throw new LfgException($"Pick a rating range of {string.Join(", ", Ranges)}.");
        }
        return range.Value;
    }

    public static int Size(LfgBracket bracket)
    {
        if (bracket == LfgBracket.TwoVsTwo)
        {
            return 2;
        }
        return 3;
    }

    //puts one of the player's open postings in the queue, and looks for a group right away
    public async Task Enqueue(long userId, GameFlavor game, long postingId, int? ratingRange)
    {
        var range = CheckRange(ratingRange);
        using var held = await LfgLock.Enter();
        db.ChangeTracker.Clear();
        var posting = await db.Postings.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == postingId && p.UserId == userId && p.Game == game && p.Status == LfgPostingStatus.Active);
        if (posting == null)
        {
            throw new LfgException("That isn't one of your open postings.");
        }
        if (await Busy(userId, game, posting.Bracket))
        {
            throw new LfgException($"You're already queued or in a group for {LfgPostingService.Label(posting.Bracket)}. Leave or close that first.");
        }
        await CheckDeclines(userId);
        var character = await characterStore.Own(userId, game, posting.CharacterId);
        var xp = await characterStore.Experience(game, [userId]);

        var entry = new LfgQueueEntry
        {
            PostingId = posting.Id,
            UserId = userId,
            Game = game,
            Bracket = posting.Bracket,
            Region = character.Region,
            Role = posting.Role,
            SpecKey = LfgCatalog.SpecKey(character.ClassName, posting.Spec),
            //the verified rating the posting shows: the character's CR, else its class's XP
            Rating = LfgCharacterService.MatchRating(character, posting.Bracket, xp),
            Comps = posting.Comps,
            RatingRange = range,
            Status = LfgQueueStatus.Queued,
            QueuedAt = DateTimeOffset.UtcNow,
        };
        db.QueueEntries.Add(entry);
        await db.SaveChangesAsync();
        logger.LogInformation("User {UserId} queued posting {PostingId} for {Game} {Bracket} at {Rating}", userId, posting.Id, game, posting.Bracket, entry.Rating);
        await Match(entry.Id);
    }

    //someone who keeps declining waits longer each time before they can queue again
    private async Task CheckDeclines(long userId)
    {
        var now = DateTimeOffset.UtcNow;
        var since = now - DeclineMemory;
        var declines = await (from m in db.GroupMembers.AsNoTracking()
                              join g in db.Groups.AsNoTracking() on m.GroupId equals g.Id
                              where m.UserId == userId && m.Accepted == false && g.Status == LfgGroupStatus.Disbanded && g.FormedAt == null && g.ClosedAt > since
                              orderby g.ClosedAt descending
                              select g.ClosedAt!.Value).ToListAsync();
        if (declines.Count == 0)
        {
            return;
        }
        var wait = declines[0] + DeclineWaits[Math.Min(declines.Count, DeclineWaits.Length) - 1] - now;
        if (wait > TimeSpan.Zero)
        {
            throw new LfgException($"You declined a group. You can queue again in {Duration(wait)}.");
        }
    }

    private static string Duration(TimeSpan time)
    {
        var seconds = (int)Math.Ceiling(time.TotalSeconds);
        var count = seconds;
        var unit = "second";
        if (seconds > 60)
        {
            count = (seconds + 59) / 60;
            unit = "minute";
        }
        if (count == 1)
        {
            return $"1 {unit}";
        }
        return $"{count} {unit}s";
    }

    //searching, or in a group that's forming or formed, in this game and bracket
    private async Task<bool> Busy(long userId, GameFlavor game, LfgBracket bracket)
    {
        var entries = await db.QueueEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.Game == game && e.Bracket == bracket && e.Status != LfgQueueStatus.Left)
            .Select(e => new { e.Status, e.GroupId })
            .ToListAsync();
        if (entries.Any(e => e.Status == LfgQueueStatus.Queued))
        {
            return true;
        }
        var groupIds = entries.Where(e => e.GroupId != null).Select(e => e.GroupId!.Value).ToList();
        return await db.Groups.AnyAsync(g => groupIds.Contains(g.Id) && g.Status != LfgGroupStatus.Disbanded);
    }

    //widens or narrows the range of an entry still searching, and looks for a group again
    public async Task SetRange(long userId, long entryId, int ratingRange)
    {
        var range = CheckRange(ratingRange);
        using var held = await LfgLock.Enter();
        db.ChangeTracker.Clear();
        var entry = await db.QueueEntries.FirstOrDefaultAsync(e => e.Id == entryId && e.UserId == userId);
        if (entry == null)
        {
            throw new LfgException("That queue entry isn't yours.");
        }
        if (entry.Status != LfgQueueStatus.Queued)
        {
            throw new LfgException("You can only change the range while searching.");
        }
        entry.RatingRange = range;
        await db.SaveChangesAsync();
        await Match(entry.Id);
    }

    //leaves the queue, or declines a group that hasn't formed yet
    public async Task Leave(long userId, long entryId)
    {
        using var held = await LfgLock.Enter();
        db.ChangeTracker.Clear();
        var entry = await db.QueueEntries.FirstOrDefaultAsync(e => e.Id == entryId && e.UserId == userId);
        if (entry == null)
        {
            throw new LfgException("That queue entry isn't yours.");
        }
        if (entry.Status == LfgQueueStatus.Queued)
        {
            entry.Status = LfgQueueStatus.Left;
            await db.SaveChangesAsync();
            return;
        }
        if (entry.Status == LfgQueueStatus.Matched && entry.GroupId != null)
        {
            var group = await db.Groups.FirstAsync(g => g.Id == entry.GroupId);
            if (group.Status == LfgGroupStatus.Proposed)
            {
                await Disband(group, [userId], "declined");
                return;
            }
            if (group.Status == LfgGroupStatus.Formed)
            {
                throw new LfgException("Your group has formed. Close it from the group page when you're done.");
            }
        }
    }

    //a closed posting stops searching and declines a group still forming; a formed group stays
    public async Task LeaveForPosting(long userId, long postingId)
    {
        var entries = await db.QueueEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.PostingId == postingId && e.Status != LfgQueueStatus.Left)
            .ToListAsync();
        foreach (var e in entries)
        {
            try
            {
                await Leave(userId, e.Id);
            }
            catch (LfgException)
            {
                //a formed group stays as it is
            }
        }
    }

    //the player's entries that still matter: searching, or in a group that's forming or formed
    public async Task<List<LfgQueueEntryDto>> Mine(long userId)
    {
        var entries = await db.QueueEntries.AsNoTracking()
            .Where(e => e.UserId == userId && e.Status != LfgQueueStatus.Left)
            .OrderByDescending(e => e.QueuedAt)
            .ToListAsync();
        var groupIds = entries.Where(e => e.GroupId != null).Select(e => e.GroupId!.Value).ToList();
        var groups = await db.Groups.AsNoTracking().Where(g => groupIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id);
        var answers = await db.GroupMembers.AsNoTracking()
            .Where(m => groupIds.Contains(m.GroupId) && m.UserId == userId)
            .ToDictionaryAsync(m => m.GroupId, m => m.Accepted);
        var result = new List<LfgQueueEntryDto>();
        foreach (var e in entries)
        {
            LfgGroupStatus? groupStatus = null;
            bool? accepted = null;
            if (e.GroupId != null && groups.TryGetValue(e.GroupId.Value, out var g))
            {
                groupStatus = g.Status;
                accepted = answers.GetValueOrDefault(g.Id);
            }
            //a group a member closed is finished business
            if (e.Status != LfgQueueStatus.Queued && groupStatus != LfgGroupStatus.Proposed && groupStatus != LfgGroupStatus.Formed)
            {
                continue;
            }
            result.Add(new LfgQueueEntryDto
            {
                Id = e.Id,
                PostingId = e.PostingId,
                Flavor = LfgCatalog.FlavorSegment(e.Game),
                Bracket = e.Bracket,
                SpecKey = e.SpecKey,
                Rating = e.Rating,
                RatingRange = e.RatingRange,
                Status = e.Status,
                GroupId = e.GroupId,
                GroupStatus = groupStatus,
                Accepted = accepted,
                QueuedAt = e.QueuedAt,
            });
        }
        return result;
    }

    //tries every queued entry, oldest first; the background job calls this, since players who weren't a fit
    //(or groups that fell apart) can make new matches possible
    public async Task MatchAll()
    {
        var ids = await db.QueueEntries.AsNoTracking().Where(e => e.Status == LfgQueueStatus.Queued)
            .OrderBy(e => e.QueuedAt).Select(e => e.Id).Take(1000).ToListAsync();
        foreach (var id in ids)
        {
            await TryMatch(id);
        }
    }

    //looks for a group that includes this entry and proposes the first one found, favouring the longest waiting
    public async Task<long?> TryMatch(long entryId)
    {
        using var held = await LfgLock.Enter();
        return await Match(entryId);
    }

    //the same, for whoever already holds LfgLock
    private async Task<long?> Match(long entryId)
    {
        db.ChangeTracker.Clear();
        var entry = await db.QueueEntries.FirstOrDefaultAsync(e => e.Id == entryId);
        if (entry == null || entry.Status != LfgQueueStatus.Queued)
        {
            return null;
        }
        //the group's spread can't be wider than this player's range; the others' ranges are checked in Find
        var gap = entry.RatingRange;
        var candidates = await db.QueueEntries
            .Where(e => e.Status == LfgQueueStatus.Queued && e.Id != entry.Id && e.UserId != entry.UserId
                && e.Game == entry.Game && e.Bracket == entry.Bracket && e.Region == entry.Region
                && e.Rating >= entry.Rating - gap && e.Rating <= entry.Rating + gap)
            .OrderBy(e => e.QueuedAt).Take(CandidateLimit).ToListAsync();

        if (candidates.Count == 0)
        {
            return null;
        }
        var apart = await Apart(candidates.Select(c => c.UserId).Append(entry.UserId));
        var found = Find(entry.Game, entry, candidates, Size(entry.Bracket), apart);
        if (found == null)
        {
            return null;
        }
        var members = found;

        var group = new LfgGroup
        {
            Game = entry.Game,
            Bracket = entry.Bracket,
            Region = entry.Region,
            Status = LfgGroupStatus.Proposed,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Groups.Add(group);
        await db.SaveChangesAsync();

        var postingIds = members.Select(m => m.PostingId).ToList();
        var postings = await db.Postings.AsNoTracking().Where(p => postingIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        var characters = (await characterStore.ByIds(postings.Values.Select(p => p.CharacterId))).ToDictionary(c => c.Id);
        foreach (var m in members)
        {
            var posting = postings[m.PostingId];
            var character = characters[posting.CharacterId];
            m.Status = LfgQueueStatus.Matched;
            m.GroupId = group.Id;
            db.GroupMembers.Add(new LfgGroupMember
            {
                GroupId = group.Id,
                EntryId = m.Id,
                UserId = m.UserId,
                CharacterId = character.Id,
                CharacterName = character.Name,
                RealmName = character.RealmName,
                RealmSlug = character.RealmSlug,
                ClassName = character.ClassName,
                Spec = posting.Spec,
                Role = m.Role,
                Rating = m.Rating,
            });
        }
        await db.SaveChangesAsync();
        logger.LogInformation("LFG group {GroupId} proposed: entries {Entries}", group.Id, string.Join(", ", members.Select(m => m.Id)));
        await email.Matched(group, members.Select(m => m.UserId));
        return group.Id;
    }

    //the pairs of these players who aren't put together for now, because one of them declined or closed a group with
    //the other in it. Two who only happened to be in such a group still can be.
    private async Task<HashSet<(long, long)>> Apart(IEnumerable<long> userIds)
    {
        var ids = userIds.Distinct().ToList();
        var now = DateTimeOffset.UtcNow;
        var since = now - ApartAfterMore;
        var rows = await (from m in db.GroupMembers.AsNoTracking()
                          join g in db.Groups.AsNoTracking() on m.GroupId equals g.Id
                          where ids.Contains(m.UserId) && g.Status == LfgGroupStatus.Disbanded && g.ClosedAt > since
                          select new { m.GroupId, m.UserId, m.Accepted, Formed = g.FormedAt != null, ClosedAt = g.ClosedAt!.Value }).ToListAsync();
        var declines = new Dictionary<(long, long), int>();
        var apart = new HashSet<(long, long)>();
        foreach (var group in rows.GroupBy(r => r.GroupId))
        {
            foreach (var quit in group.Where(r => r.Accepted == false))
            {
                foreach (var other in group.Where(r => r.UserId != quit.UserId))
                {
                    var pair = Pair(quit.UserId, other.UserId);
                    if (quit.ClosedAt > now - ApartAfterOne)
                    {
                        apart.Add(pair);
                    }
                    //partners who play, close the group and queue again later aren't kept apart for longer
                    if (quit.Formed)
                    {
                        continue;
                    }
                    declines[pair] = declines.GetValueOrDefault(pair) + 1;
                    if (declines[pair] >= DeclinesForMore)
                    {
                        apart.Add(pair);
                    }
                }
            }
        }
        return apart;
    }

    private static (long, long) Pair(long a, long b)
    {
        return (Math.Min(a, b), Math.Max(a, b));
    }

    //the first set of players (this entry plus size-1 others, in queue order) with exactly one healer, where for
    //every player the others are one of the compositions they listed, with ratings no further apart than any
    //member's rating range. apart: the players who can't be together (see Apart)
    public static List<LfgQueueEntry>? Find(GameFlavor game, LfgQueueEntry entry, List<LfgQueueEntry> candidates, int size, HashSet<(long, long)>? apart = null)
    {
        apart ??= [];
        candidates = candidates.Where(c => !apart.Contains(Pair(entry.UserId, c.UserId))).ToList();
        foreach (var team in Teams(entry, candidates, size))
        {
            if (team.Max(m => m.Rating) - team.Min(m => m.Rating) > team.Min(m => m.RatingRange))
            {
                continue;
            }
            if (team.Count(m => m.Role == LfgRole.Healer) != 1)
            {
                continue;
            }
            if (size == 3 && apart.Contains(Pair(team[1].UserId, team[2].UserId)))
            {
                continue;
            }
            var everyoneWants = team.All(a =>
            {
                var others = team.Where(b => b != a).Select(b => b.SpecKey).ToList();
                return Wants(game, LfgCatalog.ParseComps(a.Comps), others);
            });
            if (everyoneWants)
            {
                return team;
            }
        }
        return null;
    }

    private static IEnumerable<List<LfgQueueEntry>> Teams(LfgQueueEntry entry, List<LfgQueueEntry> candidates, int size)
    {
        if (size == 2)
        {
            foreach (var a in candidates)
            {
                yield return [entry, a];
            }
            yield break;
        }
        for (var i = 0; i < candidates.Count; i++)
        {
            for (var j = i + 1; j < candidates.Count; j++)
            {
                if (candidates[i].UserId != candidates[j].UserId)
                {
                    yield return [entry, candidates[i], candidates[j]];
                }
            }
        }
    }

    //whether one of these compositions is exactly these other players, in any order
    public static bool Wants(GameFlavor game, IEnumerable<List<string>> comps, IReadOnlyList<string> others)
    {
        foreach (var comp in comps)
        {
            if (comp.Count != others.Count)
            {
                continue;
            }
            if (comp.Count == 1 && SlotTakes(game, comp[0], others[0]))
            {
                return true;
            }
            if (comp.Count == 2)
            {
                var straight = SlotTakes(game, comp[0], others[0]) && SlotTakes(game, comp[1], others[1]);
                var crossed = SlotTakes(game, comp[0], others[1]) && SlotTakes(game, comp[1], others[0]);
                if (straight || crossed)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static bool SlotTakes(GameFlavor game, string slot, string specKey)
    {
        if (slot == LfgCatalog.AnyHealer)
        {
            return LfgCatalog.RoleOf(game, specKey) == LfgRole.Healer;
        }
        if (slot == LfgCatalog.AnyDps)
        {
            var role = LfgCatalog.RoleOf(game, specKey);
            return role != null && role != LfgRole.Healer;
        }
        return string.Equals(slot, specKey, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<LfgGroupDto> Respond(long userId, long groupId, bool accept)
    {
        using var held = await LfgLock.Enter();
        db.ChangeTracker.Clear();
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId);
        var member = await db.GroupMembers.FirstOrDefaultAsync(m => m.GroupId == groupId && m.UserId == userId);
        if (group == null || member == null)
        {
            throw new LfgException("You aren't in that group.");
        }
        if (group.Status != LfgGroupStatus.Proposed)
        {
            throw new LfgException("This group isn't waiting for answers any more.");
        }
        if (!accept)
        {
            await Disband(group, [userId], "declined");
            return await Group(groupId, userId);
        }

        member.Accepted = true;
        member.RespondedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
        var members = await db.GroupMembers.Where(m => m.GroupId == groupId).ToListAsync();
        if (members.All(m => m.Accepted == true))
        {
            group.Status = LfgGroupStatus.Formed;
            group.FormedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            logger.LogInformation("LFG group {GroupId} formed", group.Id);
            await email.Formed(group, members.Select(m => m.UserId));
        }
        return await Group(groupId, userId);
    }

    //a member ends the group: one still forming is declined, a formed one simply ends
    public async Task<LfgGroupDto> Close(long userId, long groupId)
    {
        using var held = await LfgLock.Enter();
        db.ChangeTracker.Clear();
        var group = await MemberGroup(userId, groupId);
        if (group.Status == LfgGroupStatus.Proposed)
        {
            await Disband(group, [userId], "declined");
        }
        else if (group.Status == LfgGroupStatus.Formed)
        {
            var who = await db.Users.Where(u => u.Id == userId).Select(u => u.BattleTag).FirstOrDefaultAsync();
            await db.GroupMembers.Where(m => m.GroupId == groupId && m.UserId == userId).ExecuteUpdateAsync(s => s.SetProperty(m => m.Accepted, false));
            await Disband(group, null, $"closed by {who}");
        }
        return await Group(groupId, userId);
    }

    //ends a group. removed: who leaves the queue (declined); everyone else goes back into the queue.
    //null keeps every entry as it is (a formed group that ended). For whoever holds LfgLock.
    private async Task Disband(LfgGroup group, IReadOnlyCollection<long>? removed, string why)
    {
        group.Status = LfgGroupStatus.Disbanded;
        group.ClosedAt = DateTimeOffset.UtcNow;
        group.ClosedReason = why;
        var requeued = new List<long>();
        if (removed != null)
        {
            foreach (var m in await db.GroupMembers.Where(m => m.GroupId == group.Id && removed.Contains(m.UserId)).ToListAsync())
            {
                m.Accepted = false;
                m.RespondedAt = group.ClosedAt;
            }
            var entries = await db.QueueEntries.Where(e => e.GroupId == group.Id).ToListAsync();
            foreach (var e in entries)
            {
                e.GroupId = null;
                if (removed.Contains(e.UserId))
                {
                    e.Status = LfgQueueStatus.Left;
                }
                else
                {
                    e.Status = LfgQueueStatus.Queued;
                    requeued.Add(e.Id);
                }
            }
        }
        await db.SaveChangesAsync();
        logger.LogInformation("LFG group {GroupId} disbanded: {Why}", group.Id, why);
        foreach (var id in requeued)
        {
            await Match(id);
        }
    }

    //one group, for one of its members
    public async Task<LfgGroupDto> Group(long groupId, long viewerId)
    {
        var group = await db.Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Id == groupId);
        var members = await db.GroupMembers.AsNoTracking().Where(m => m.GroupId == groupId).OrderBy(m => m.Id).ToListAsync();
        if (group == null || !members.Any(m => m.UserId == viewerId))
        {
            throw new LfgException("You aren't in that group.");
        }
        //BattleTags only once everyone has said yes
        var tags = new Dictionary<long, string>();
        if (group.Status == LfgGroupStatus.Formed)
        {
            var ids = members.Select(m => m.UserId).ToList();
            tags = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.BattleTag);
        }
        string? invite = null;
        if (group.Status == LfgGroupStatus.Formed)
        {
            invite = group.DiscordInviteUrl;
        }
        var answers = new Dictionary<long, bool?>();
        foreach (var m in members)
        {
            answers[m.Id] = m.Accepted;
            //who declined or closed it is for the queue to know; the others aren't told
            if (m.Accepted == false)
            {
                answers[m.Id] = null;
            }
        }
        return new LfgGroupDto
        {
            Id = group.Id,
            Flavor = LfgCatalog.FlavorSegment(group.Game),
            Bracket = group.Bracket,
            Region = group.Region,
            Status = group.Status,
            Members = members.Select(m => new LfgGroupMemberDto
            {
                CharacterName = m.CharacterName,
                RealmName = m.RealmName,
                RealmSlug = m.RealmSlug,
                ClassName = m.ClassName,
                Spec = m.Spec,
                Role = m.Role,
                Rating = m.Rating,
                Accepted = answers[m.Id],
                IsMe = m.UserId == viewerId,
                BattleTag = tags.GetValueOrDefault(m.UserId),
            }).ToList(),
            DiscordInviteUrl = invite,
            CreatedAt = group.CreatedAt,
            FormedAt = group.FormedAt,
            ClosedAt = group.ClosedAt,
            ClosedReason = group.ClosedReason,
        };
    }

    //a member shares the group's Discord invite, or clears it
    public async Task<LfgGroupDto> SetDiscord(long userId, LfgGroupDiscordRequest request)
    {
        using var held = await LfgLock.Enter();
        db.ChangeTracker.Clear();
        var group = await FormedGroup(userId, request.GroupId);
        string? invite = null;
        if (!string.IsNullOrWhiteSpace(request.InviteUrl))
        {
            invite = request.InviteUrl.Trim();
            if (!DiscordInvite().IsMatch(invite))
            {
                throw new LfgException("Paste a Discord invite link, like https://discord.gg/abc123.");
            }
        }
        group.DiscordInviteUrl = invite;
        await db.SaveChangesAsync();
        return await Group(group.Id, userId);
    }

    public async Task<List<LfgGroupMessageDto>> Messages(long userId, long groupId)
    {
        await FormedGroup(userId, groupId, allowClosed: true);
        var newest = await db.GroupMessages.AsNoTracking().Where(m => m.GroupId == groupId)
            .OrderByDescending(m => m.CreatedAt).ThenByDescending(m => m.Id).Take(MessagesShown)
            .Select(m => new LfgGroupMessageDto
            {
                Id = m.Id,
                AuthorName = m.AuthorName,
                Body = m.Body,
                Mine = m.AuthorId == userId,
                CreatedAt = m.CreatedAt,
            }).ToListAsync();
        newest.Reverse();
        return newest;
    }

    public async Task<List<LfgGroupMessageDto>> PostMessage(long userId, LfgGroupMessageRequest request)
    {
        var group = await FormedGroup(userId, request.GroupId);
        var body = request.Body.Trim();
        if (body.Length == 0)
        {
            throw new LfgException("Write a message first.");
        }
        if (body.Length > LongestMessage)
        {
            throw new LfgException("That message is too long.");
        }
        if (limits.Take($"chat:{group.Id}:{userId}", MessagesPerMinute) != null || limits.Take($"chat-day:{userId}", MessagesPerDay) != null)
        {
            throw new LfgException("Too many messages. Wait a minute.");
        }
        var author = await db.Users.Where(u => u.Id == userId).Select(u => u.BattleTag).FirstAsync();
        db.GroupMessages.Add(new LfgGroupMessage
        {
            GroupId = group.Id,
            AuthorId = userId,
            AuthorName = author,
            Body = body,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync();
        return await Messages(userId, group.Id);
    }

    private async Task<LfgGroup> MemberGroup(long userId, long groupId)
    {
        var group = await db.Groups.FirstOrDefaultAsync(g => g.Id == groupId);
        if (group == null || !await db.GroupMembers.AnyAsync(m => m.GroupId == groupId && m.UserId == userId))
        {
            throw new LfgException("You aren't in that group.");
        }
        return group;
    }

    //the chat and Discord are for the members once everyone accepted; a closed group's chat can still be read
    private async Task<LfgGroup> FormedGroup(long userId, long groupId, bool allowClosed = false)
    {
        var group = await MemberGroup(userId, groupId);
        if (group.Status == LfgGroupStatus.Formed)
        {
            return group;
        }
        if (group.Status == LfgGroupStatus.Proposed)
        {
            throw new LfgException("The chat opens once everyone has accepted.");
        }
        if (allowClosed && group.FormedAt != null)
        {
            return group;
        }
        throw new LfgException("This group is closed.");
    }

    [GeneratedRegex(@"^https://(discord\.gg|discord\.com/invite)/[A-Za-z0-9-]{2,40}/?$")]
    private static partial Regex DiscordInvite();
}
