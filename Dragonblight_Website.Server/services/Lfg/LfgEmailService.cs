using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

//LFG's emails: the address a player adds (Battle.net doesn't share theirs) and the queue's news. An address only gets
//match emails once its owner opened the confirmation link, so nobody can have them sent to someone else.
public class LfgEmailService(LfgDbContext db, LfgAccountService accounts, EmailQueue email, IOptions<EmailOptions> options,
    ILogger<LfgEmailService> logger)
{
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(24);
    //a new confirmation link no sooner than this after the last one
    private static readonly TimeSpan ResendAfter = TimeSpan.FromMinutes(1);

    public bool Available => EmailSender.IsConfigured(options.Value);

    //sends a confirmation link to the address; it becomes the player's once they open it
    public async Task SetEmail(long userId, string address)
    {
        address = address.Trim();
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        if (string.Equals(user.Email, address, StringComparison.OrdinalIgnoreCase))
        {
            throw new LfgException("That's already your email.");
        }
        if (user.EmailTokenExpiresAt != null && user.EmailTokenExpiresAt - LinkLifetime + ResendAfter > DateTimeOffset.UtcNow)
        {
            throw new LfgException("We just sent a link. Wait a minute before asking for another.");
        }
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        user.PendingEmail = address;
        user.EmailTokenHash = Hash(token);
        user.EmailTokenExpiresAt = DateTimeOffset.UtcNow + LinkLifetime;
        await db.SaveChangesAsync();

        var link = $"{accounts.SiteUrl()}/api/Lfg/ConfirmEmail?token={token}";
        Send(address, "Confirm your email for Dragonblight LFG", new EmailContent
        {
            Heading = "Confirm your email",
            Paragraphs =
            [
                $"{user.BattleTag} asked Dragonblight LFG to email this address when the queue finds them a group.",
                "Open the link below to confirm it. It works for 24 hours.",
            ],
            ButtonLabel = "Confirm my email",
            ButtonUrl = link,
            Footnote = "Didn't ask for this? Ignore this email and nothing will be sent to you.",
        });
        logger.LogInformation("LFG user {UserId} asked to confirm a new email", userId);
    }

    //the player opened the link; returns false when it's unknown or expired
    public async Task<bool> Confirm(string token)
    {
        var hash = Hash(token);
        var user = await db.Users.FirstOrDefaultAsync(u => u.EmailTokenHash == hash);
        if (user == null || user.PendingEmail == null || user.EmailTokenExpiresAt < DateTimeOffset.UtcNow)
        {
            return false;
        }
        user.Email = user.PendingEmail;
        user.PendingEmail = null;
        user.EmailTokenHash = null;
        user.EmailTokenExpiresAt = null;
        await db.SaveChangesAsync();
        logger.LogInformation("LFG user {UserId} confirmed their email", user.Id);
        return true;
    }

    public async Task RemoveEmail(long userId)
    {
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        user.Email = null;
        user.PendingEmail = null;
        user.EmailTokenHash = null;
        user.EmailTokenExpiresAt = null;
        await db.SaveChangesAsync();
    }

    //the queue found a group: it waits for everyone to accept
    public async Task Matched(LfgGroup group, IEnumerable<long> userIds)
    {
        var bracket = LfgPostingService.Label(group.Bracket);
        await SendToMembers(group, userIds, $"We found you a {bracket} group", new EmailContent
        {
            Heading = $"Your {bracket} group is ready to accept",
            Paragraphs =
            [
                "The LFG queue matched you with players whose compositions and ratings fit yours.",
                "Accept it on the group page. It waits for everyone; if anyone declines, the others go back into the queue.",
            ],
            ButtonLabel = "See your group",
        });
    }

    //everyone accepted
    public async Task Formed(LfgGroup group, IEnumerable<long> userIds)
    {
        var bracket = LfgPostingService.Label(group.Bracket);
        await SendToMembers(group, userIds, $"Your {bracket} group is formed", new EmailContent
        {
            Heading = "Your group is formed",
            Paragraphs =
            [
                "Everyone accepted. Your group page now shows each player's BattleTag.",
                "Add each other in game, chat on the group page, or share a Discord invite there.",
            ],
            ButtonLabel = "Open your group",
        });
    }

    private async Task SendToMembers(LfgGroup group, IEnumerable<long> userIds, string subject, EmailContent content)
    {
        var ids = userIds.Distinct().ToList();
        var addresses = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.Email != null).Select(u => u.Email!).ToListAsync();
        if (addresses.Count == 0)
        {
            return;
        }
        string site;
        try
        {
            site = accounts.SiteUrl();
        }
        catch (LfgException)
        {
            logger.LogWarning("LFG emails need Lfg:PublicUrl for their links; none sent for group {GroupId}", group.Id);
            return;
        }
        var withLink = new EmailContent
        {
            Heading = content.Heading,
            Paragraphs = content.Paragraphs,
            ButtonLabel = content.ButtonLabel,
            ButtonUrl = $"{site}/{LfgCatalog.FlavorSegment(group.Game)}/lfg/groups/{group.Id}",
            Footnote = content.Footnote,
        };
        foreach (var address in addresses)
        {
            Send(address, subject, withLink);
        }
    }

    private void Send(string address, string subject, EmailContent content)
    {
        email.Enqueue(content.To(address, subject));
    }

    private static string Hash(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
