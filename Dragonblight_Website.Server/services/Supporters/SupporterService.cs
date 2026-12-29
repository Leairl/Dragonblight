using System.Security.Cryptography;
using Dragonblight_Website.Server.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;

//who is a supporter (see SupporterLink), and a player's Patreon and Twitch settings
public class SupporterService(LfgDbContext db, LfgAccountService accounts, PatreonService patreon, TwitchService twitch,
    IWarcraftRedisProxy warcraft, IMemoryCache cache, ILogger<SupporterService> logger)
{
    private const string PatreonState = "supporter_state";
    private const string TwitchState = "supporter_twitch_state";
    private const string StatePath = "/api/Supporter";
    private const string UsersKey = "supporter-users";
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);
    //how often Patreon is asked about each connected player, how soon after connecting or a webhook, and after a failed try
    private static readonly TimeSpan CheckEvery = TimeSpan.FromDays(1);
    private static readonly TimeSpan CheckSoon = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan CheckAfterFailure = TimeSpan.FromHours(1);
    //how long a patron who can't be asked about anymore stays one without a webhook: this far past their next charge,
    //which sends one, or longer than a yearly membership when Patreon didn't say when that is
    private static readonly TimeSpan ChargeGrace = TimeSpan.FromDays(40);
    private static readonly TimeSpan UncheckedLimit = TimeSpan.FromDays(400);
    private const int ChecksPerRun = 20;

    public async Task<SupporterStatus> Status(long? userId)
    {
        var status = new SupporterStatus { PatreonAvailable = patreon.Available, TwitchAvailable = twitch.Available };
        if (userId == null || await accounts.Find(userId.Value) == null)
        {
            return status;
        }
        var link = await db.Supporters.AsNoTracking().FirstOrDefaultAsync(s => s.UserId == userId);
        status.SignedIn = true;
        status.IsSupporter = await IsSupporter(userId.Value);
        if (link != null)
        {
            status.PatreonLinked = link.PatreonUserId != null;
            status.PatreonReconnect = link.PatreonUserId != null && link.PatreonToken == null;
            status.TwitchLogin = link.TwitchLogin;
        }
        return status;
    }

    //read from the database each time, so a change made elsewhere shows at once
    public async Task<bool> IsSupporter(long userId)
    {
        cache.Remove(UsersKey);
        return (await SupporterUsers()).Contains(userId);
    }

    //supporters: everyone who has what a supporter has, the developers too
    private record BadgeUsers(HashSet<long> Supporters, HashSet<long> Developers);

    private async Task<HashSet<long>> SupporterUsers()
    {
        return (await GetBadgeUsers()).Supporters;
    }

    //every player who is a supporter right now: the active patrons, and the owners of the named characters, going by the
    //characters Battle.net listed on their account
    private async Task<BadgeUsers> GetBadgeUsers()
    {
        if (cache.TryGetValue<BadgeUsers>(UsersKey, out var cached) && cached != null)
        {
            return cached;
        }
        var supporters = (await db.Supporters.AsNoTracking().Where(s => s.IsPatron).Select(s => s.UserId).ToListAsync()).ToHashSet();
        var developers = new HashSet<long>();
        var named = SupporterCharacters.All.Concat(DeveloperCharacters.All).Select(c => (long)c.Id).ToList();
        var candidates = await db.Characters.AsNoTracking()
            .Where(c => c.Active && c.Game == GameFlavor.Retail && named.Contains(c.BlizzardId))
            .Select(c => new { c.UserId, c.BlizzardId, c.Region })
            .ToListAsync();
        foreach (var c in candidates)
        {
            var badge = NamedBadge(c.BlizzardId, c.Region);
            if (badge != AccountBadge.None)
            {
                supporters.Add(c.UserId);
            }
            if (badge == AccountBadge.Developer)
            {
                developers.Add(c.UserId);
            }
        }
        var users = new BadgeUsers(supporters, developers);
        cache.Set(UsersKey, users, TimeSpan.FromMinutes(1));
        return users;
    }

    //the badge of a character named by hand, by Blizzard's id
    public static AccountBadge NamedBadge(long blizzardId, string region)
    {
        bool IsIn(NamedCharacter[] named) => named.Any(s => s.Id == blizzardId && s.Region == region);
        if (IsIn(DeveloperCharacters.All))
        {
            return AccountBadge.Developer;
        }
        if (IsIn(SupporterCharacters.All))
        {
            return AccountBadge.Supporter;
        }
        return AccountBadge.None;
    }

    private static AccountBadge BadgeOf(IReadOnlyCollection<long> userIds, BadgeUsers users)
    {
        if (userIds.Any(users.Developers.Contains))
        {
            return AccountBadge.Developer;
        }
        if (userIds.Any(users.Supporters.Contains))
        {
            return AccountBadge.Supporter;
        }
        return AccountBadge.None;
    }

    //The badge on every character of a supporter's or developer's account: the ones Battle.net listed when they signed in,
    //and any other that shares its alt list with one of those, except the ones their owner hid from alt lists. Asked on
    //every profile view, so the cheap checks come first.
    public async Task<AccountBadge> GetBadge(string server, string characterName, string region, GameFlavor flavor)
    {
        region = region.ToLowerInvariant();
        var slug = LfgCharacterService.Slug(server);
        var name = HiddenAlts.Name(characterName);
        var id = await warcraft.GetCharacterId(slug, name, region, flavor);
        if (flavor == GameFlavor.Retail)
        {
            var named = NamedBadge(id, region);
            if (named != AccountBadge.None)
            {
                return named;
            }
        }
        var users = await GetBadgeUsers();
        var supporters = users.Supporters;
        var rows = await db.Characters.AsNoTracking()
            .Where(c => c.Active && c.Game == flavor && c.Region == region && (c.BlizzardId == id || c.RealmSlug == slug) && (c.HiddenFromAlts || supporters.Contains(c.UserId)))
            .Select(c => new { c.UserId, c.BlizzardId, c.RealmSlug, c.Name, c.HiddenFromAlts })
            .ToListAsync();
        //by name only when one of the two has no id
        var own = rows.Where(c => (id > 0 && c.BlizzardId == id)
            || ((id == 0 || c.BlizzardId == 0) && c.RealmSlug == slug && HiddenAlts.Name(c.Name) == name)).ToList();
        //the badge would show whose alt it is, which its owner chose to hide
        if (own.Any(c => c.HiddenFromAlts))
        {
            return AccountBadge.None;
        }
        var listed = BadgeOf(own.Select(c => c.UserId).ToList(), users);
        if (listed == AccountBadge.Developer || await IsDeveloper(server, characterName, region, flavor))
        {
            return AccountBadge.Developer;
        }
        if (listed == AccountBadge.Supporter || await warcraft.IsSupporter(server, characterName, region, flavor))
        {
            return AccountBadge.Supporter;
        }
        if (supporters.Count == 0)
        {
            return AccountBadge.None;
        }
        var ids = await warcraft.GetAltIds(server, characterName, region, flavor);
        if (ids.Count == 0)
        {
            return AccountBadge.None;
        }
        var owners = await db.Characters.AsNoTracking()
            .Where(c => supporters.Contains(c.UserId) && c.Active && c.Game == flavor && c.Region == region && ids.Contains(c.BlizzardId))
            .Select(c => c.UserId)
            .ToListAsync();
        return BadgeOf(owners, users);
    }

    //a character whose alt list can't be read can still be a supporter's
    private async Task<bool> IsDeveloper(string server, string characterName, string region, GameFlavor flavor)
    {
        try
        {
            return await warcraft.IsDeveloper(server, characterName, region, flavor);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not check whether {CharacterName} on {Server} is a developer's", characterName, server);
            return false;
        }
    }

    //the same for Forever, which has no realms: the account is told by the stored alt list, and its characters are
    //matched by Blizzard's id. Nothing waits for Blizzard; a character that was never filed has no badge until it is.
    public async Task<AccountBadge> GetForeverBadge(string characterSlug, string region)
    {
        var users = await GetBadgeUsers();
        if (users.Supporters.Count == 0)
        {
            return AccountBadge.None;
        }
        var found = await warcraft.GetForeverAlts(characterSlug, region, false);
        if (found == null)
        {
            return AccountBadge.None;
        }
        var ids = found.Alts.Select(a => (long)a.Id).Append(found.Self.Id).ToList();
        var rows = await db.Characters.AsNoTracking()
            .Where(c => c.Active && c.Game == GameFlavor.Forever && c.Region == region && ids.Contains(c.BlizzardId))
            .Select(c => new BadgeRow(c.BlizzardId, c.UserId, c.HiddenFromAlts))
            .ToListAsync();
        if (ForeverBadge(found.Self.Id, rows, users.Developers))
        {
            return AccountBadge.Developer;
        }
        if (ForeverBadge(found.Self.Id, rows, users.Supporters))
        {
            return AccountBadge.Supporter;
        }
        return AccountBadge.None;
    }

    //a character listed by Battle.net on a player's account
    public record BadgeRow(long BlizzardId, long UserId, bool HiddenFromAlts);

    //true when any of an account's characters is a supporter's, unless the one looked at is hidden: the badge would
    //show whose alt it is
    public static bool ForeverBadge(long selfId, IReadOnlyCollection<BadgeRow> rows, IReadOnlySet<long> supporters)
    {
        if (rows.Any(r => r.BlizzardId == selfId && r.HiddenFromAlts))
        {
            return false;
        }
        return rows.Any(r => supporters.Contains(r.UserId));
    }

    //the Twitch ids of the channels of everyone who is a supporter right now
    public async Task<List<string>> TwitchIds()
    {
        var users = await SupporterUsers();
        var links = await db.Supporters.AsNoTracking()
            .Where(s => users.Contains(s.UserId) && s.TwitchUserId != null)
            .Select(s => new { s.TwitchUserId, s.TwitchLogin })
            .ToListAsync();
        var blocked = links.Where(s => twitch.IsBlocked(s.TwitchUserId, s.TwitchLogin)).Select(s => s.TwitchUserId!).ToList();
        if (blocked.Count > 0)
        {
            //unlinked too, so the channel is free for its owner once it is off the list
            await db.Supporters.Where(s => s.TwitchUserId != null && blocked.Contains(s.TwitchUserId))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TwitchUserId, (string?)null)
                    .SetProperty(x => x.TwitchLogin, (string?)null)
                    .SetProperty(x => x.TwitchTyped, true));
        }
        return links.Select(s => s.TwitchUserId!).Except(blocked).ToList();
    }

    private string RedirectUri(string callback)
    {
        return accounts.SiteUrl() + "/api/Supporter/" + callback;
    }

    //what a player takes along to Patreon or Twitch. It comes back with them, and only works once, for the same player,
    //in the same browser and on the same site
    private string StartState(string kind, long userId, string? flavor, HttpResponse response)
    {
        //the version of the game goes along, so the player comes back to the account page they left
        if (flavor != "classic" && flavor != "forever")
        {
            flavor = "retail";
        }
        var state = flavor + "-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        cache.Set($"{kind}:{state}", userId, StateLifetime);
        response.Cookies.Append(kind, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = StateLifetime,
            Path = StatePath,
        });
        return state;
    }

    private void FinishState(string kind, long userId, HttpContext context, string? state)
    {
        var cookie = context.Request.Cookies[kind];
        context.Response.Cookies.Delete(kind, new CookieOptions { Path = StatePath });
        if (string.IsNullOrEmpty(state) || cookie != state || !cache.TryGetValue<long>($"{kind}:{state}", out var startedBy))
        {
            throw new SupporterException("That expired or wasn't started here.", 400);
        }
        cache.Remove($"{kind}:{state}");
        if (startedBy != userId)
        {
            throw new SupporterException("That was started by another player.", 400);
        }
    }

    //Patreon's page to connect an account
    public string StartPatreon(long userId, string? flavor, HttpResponse response)
    {
        if (!patreon.Available)
        {
            throw new SupporterException("Patreon isn't set up on this site.", 404);
        }
        return patreon.AuthorizeUrl(StartState(PatreonState, userId, flavor, response), RedirectUri("PatreonCallback"));
    }

    public async Task CompletePatreon(long userId, HttpContext context, string? state, string? code)
    {
        FinishState(PatreonState, userId, context, state);
        if (string.IsNullOrEmpty(code) || !patreon.Available)
        {
            throw new SupporterException("Patreon wasn't connected.", 400);
        }
        var tokens = await patreon.Exchange(code, RedirectUri("PatreonCallback"));
        var identity = await patreon.Identity(tokens.AccessToken);

        var link = await FindOrAdd(userId);
        var now = DateTimeOffset.UtcNow;
        link.PatreonUserId = identity.UserId;
        link.PatreonToken = patreon.Protect(tokens.RefreshToken);
        link.IsPatron = identity.IsPatron;
        link.PatreonCheckedAt = now;
        link.PatreonNextChargeAt = identity.NextCharge;
        //soon, because a webhook that came in before this was saved had nobody to apply to
        link.PatreonNextCheckAt = now + CheckSoon;
        await SaveUnique("That Patreon account is already connected to another player.");
        cache.Remove(UsersKey);
        logger.LogInformation("User {UserId} connected Patreon, active patron: {IsPatron}", userId, identity.IsPatron);
        await FillTwitch(userId, identity.Twitch);
    }

    public async Task DisconnectPatreon(long userId)
    {
        var link = await db.Supporters.FirstOrDefaultAsync(s => s.UserId == userId);
        if (link == null)
        {
            return;
        }
        link.PatreonUserId = null;
        link.PatreonToken = null;
        link.IsPatron = false;
        link.PatreonCheckedAt = null;
        link.PatreonNextCheckAt = null;
        link.PatreonNextChargeAt = null;
        if (!link.TwitchTyped)
        {
            //it came from the Patreon account
            link.TwitchUserId = null;
            link.TwitchLogin = null;
        }
        await db.SaveChangesAsync();
        cache.Remove(UsersKey);
    }

    //the channel on their Patreon account, unless they connected or removed one themselves. Best effort.
    private async Task FillTwitch(long userId, PatreonTwitch? found)
    {
        if (found == null || !twitch.Available)
        {
            return;
        }
        try
        {
            var link = await db.Supporters.AsNoTracking().FirstAsync(s => s.UserId == userId);
            if (link.TwitchTyped || (link.TwitchUserId != null && link.TwitchUserId == found.Id) || (link.TwitchLogin != null && link.TwitchLogin == found.Login))
            {
                return;
            }
            TwitchChannel? channel;
            if (found.Id != null)
            {
                channel = await twitch.FindById(found.Id);
            }
            else
            {
                channel = await twitch.FindByLogin(found.Login!);
            }
            if (channel == null || twitch.IsBlocked(channel.Id, channel.Login) || await db.Supporters.AnyAsync(s => s.TwitchUserId == channel.Id && s.UserId != userId))
            {
                return;
            }
            await db.Supporters.Where(s => s.UserId == userId && !s.TwitchTyped)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.TwitchUserId, channel.Id).SetProperty(x => x.TwitchLogin, channel.Login));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not fill in the Twitch channel of user {UserId}", userId);
        }
    }

    //Twitch's page, where the player says which channel is theirs. Supporters only
    public async Task<string> StartTwitch(long userId, string? flavor, HttpResponse response)
    {
        if (!twitch.Available)
        {
            throw new SupporterException("Twitch isn't set up on this site.", 404);
        }
        if (!await IsSupporter(userId))
        {
            throw new SupporterException("Only supporters can add a Twitch channel.", 403);
        }
        return twitch.AuthorizeUrl(StartState(TwitchState, userId, flavor, response), RedirectUri("TwitchCallback"));
    }

    //the channel the player signed in to Twitch with. It is theirs, so nobody else keeps it
    public async Task CompleteTwitch(long userId, HttpContext context, string? state, string? code)
    {
        FinishState(TwitchState, userId, context, state);
        if (string.IsNullOrEmpty(code) || !twitch.Available || !await IsSupporter(userId))
        {
            throw new SupporterException("Twitch wasn't connected.", 400);
        }
        var channel = await twitch.OwnChannel(code, RedirectUri("TwitchCallback"));
        if (channel == null || twitch.IsBlocked(channel.Id, channel.Login))
        {
            throw new SupporterException("That channel can't be linked.", 403);
        }
        var taken = await db.Supporters.Where(s => s.TwitchUserId == channel.Id && s.UserId != userId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.TwitchUserId, (string?)null).SetProperty(x => x.TwitchLogin, (string?)null));
        var link = await FindOrAdd(userId);
        link.TwitchUserId = channel.Id;
        link.TwitchLogin = channel.Login;
        link.TwitchTyped = true;
        await SaveUnique("Already linked");
        logger.LogInformation("User {UserId} connected Twitch, taken back from another player: {Taken}", userId, taken > 0);
    }

    //anyone can, still a supporter or not
    public async Task RemoveTwitch(long userId)
    {
        await db.Supporters.Where(s => s.UserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.TwitchUserId, (string?)null)
                .SetProperty(x => x.TwitchLogin, (string?)null)
                .SetProperty(x => x.TwitchTyped, true));
    }

    //applies what a signed webhook says; the same webhook twice changes nothing more
    public async Task ApplyWebhook(PatreonMembership membership)
    {
        var now = DateTimeOffset.UtcNow;
        //webhooks can arrive late or out of order, so Patreon is asked again soon after
        var changed = await db.Supporters.Where(s => s.PatreonUserId == membership.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsPatron, membership.IsPatron)
                .SetProperty(x => x.PatreonCheckedAt, now)
                .SetProperty(x => x.PatreonNextChargeAt, membership.NextCharge)
                .SetProperty(x => x.PatreonNextCheckAt, now + CheckSoon));
        cache.Remove(UsersKey);
        if (changed > 0)
        {
            logger.LogInformation("Patreon webhook: active patron: {IsPatron}", membership.IsPatron);
        }
    }

    //asks Patreon again about the players whose turn it is, in case a webhook was missed
    public async Task CheckPatrons()
    {
        if (!patreon.Available)
        {
            return;
        }
        var now = DateTimeOffset.UtcNow;
        var limit = now - UncheckedLimit;
        var chargeLimit = now - ChargeGrace;
        var lapsed = await db.Supporters
            .Where(s => s.IsPatron && s.PatreonToken == null && (s.PatreonCheckedAt < limit
                || (s.PatreonNextChargeAt < chargeLimit && s.PatreonCheckedAt < chargeLimit)))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsPatron, false));
        if (lapsed > 0)
        {
            cache.Remove(UsersKey);
        }
        var due = await db.Supporters.AsNoTracking()
            .Where(s => s.PatreonToken != null && s.PatreonNextCheckAt <= now)
            .OrderBy(s => s.PatreonNextCheckAt)
            .Take(ChecksPerRun)
            .ToListAsync();
        foreach (var link in due)
        {
            try
            {
                await CheckPatron(link);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not check the Patreon account of user {UserId}", link.UserId);
                await db.Supporters.Where(s => s.UserId == link.UserId)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.PatreonNextCheckAt, DateTimeOffset.UtcNow + CheckAfterFailure));
                if (ex is PatreonException { Status: System.Net.HttpStatusCode.TooManyRequests })
                {
                    return;
                }
            }
        }
    }

    private async Task CheckPatron(SupporterLink link)
    {
        var token = patreon.Unprotect(link.PatreonToken!);
        PatreonTokens tokens;
        try
        {
            if (token == null)
            {
                throw new PatreonException("The stored token can't be read", System.Net.HttpStatusCode.Unauthorized, true);
            }
            tokens = await patreon.Refresh(token);
        }
        catch (PatreonException ex) when (ex.Refused)
        {
            //webhooks still say when they stop or start paying
            logger.LogInformation("Patreon no longer answers for user {UserId}", link.UserId);
            await db.Supporters.Where(s => s.UserId == link.UserId && s.PatreonToken == link.PatreonToken)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.PatreonToken, (string?)null).SetProperty(x => x.PatreonNextCheckAt, (DateTimeOffset?)null));
            return;
        }
        //the old token no longer works, so the new one is saved before anything else can fail
        var stored = patreon.Protect(tokens.RefreshToken);
        var saved = await db.Supporters.Where(s => s.UserId == link.UserId && s.PatreonToken == link.PatreonToken)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PatreonToken, stored));
        if (saved == 0)
        {
            //disconnected, or connected again, meanwhile
            return;
        }
        var identity = await patreon.Identity(tokens.AccessToken);
        var now = DateTimeOffset.UtcNow;
        //not when a webhook came in meanwhile: that one is newer
        await db.Supporters.Where(s => s.UserId == link.UserId && s.PatreonUserId == identity.UserId && s.PatreonCheckedAt == link.PatreonCheckedAt)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.IsPatron, identity.IsPatron)
                .SetProperty(x => x.PatreonCheckedAt, now)
                .SetProperty(x => x.PatreonNextChargeAt, identity.NextCharge)
                .SetProperty(x => x.PatreonNextCheckAt, now + CheckEvery));
        cache.Remove(UsersKey);
        await FillTwitch(link.UserId, identity.Twitch);
    }

    private async Task<SupporterLink> FindOrAdd(long userId)
    {
        var link = await db.Supporters.FirstOrDefaultAsync(s => s.UserId == userId);
        if (link == null)
        {
            link = new SupporterLink { UserId = userId };
            db.Supporters.Add(link);
        }
        return link;
    }

    private async Task SaveUnique(string message)
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new SupporterException(message, 409);
        }
    }
}
