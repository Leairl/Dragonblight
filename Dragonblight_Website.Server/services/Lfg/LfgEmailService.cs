using System.Globalization;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

//LFG's emails: the address a player adds (Battle.net doesn't share theirs) and the queue's news. An address only gets
//match emails once its owner confirmed it from the link we sent, so nobody can have them sent to someone else.
public class LfgEmailService(LfgDbContext db, LfgAccountService accounts, EmailQueue email, IOptions<EmailOptions> options,
    LfgLimits limits, ILogger<LfgEmailService> logger)
{
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromHours(24);
    //confirmation links, for each player and for each address whoever asks. Kept apart from the player's row, so
    //removing the email doesn't start them over
    private static readonly LfgLimit LinkPause = new(1, TimeSpan.FromMinutes(1));
    private static readonly LfgLimit LinksPerDay = new(5, TimeSpan.FromDays(1));
    //one player's links to one address, so a single player can't use up what it gets a day and keep its owner out
    private static readonly LfgLimit LinksToOne = new(2, TimeSpan.FromDays(1));
    //the queue's emails to one player
    private static readonly LfgLimit MatchEmails = new(6, TimeSpan.FromHours(1));
    private const int LongestAddress = 254;

    public bool Available => EmailSender.IsConfigured(options.Value);

    //sends a confirmation link to the address; it becomes the player's once they confirm it there
    public async Task SetEmail(long userId, string address)
    {
        address = BareAddress(address);
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        if (string.Equals(user.Email, address, StringComparison.OrdinalIgnoreCase))
        {
            throw new LfgException("That's already your email.");
        }
        var mailbox = Mailbox(address);
        var reached = limits.TakeAll(
            ($"email-user:{userId}", [LinksPerDay, LinkPause]),
            ($"email-to:{mailbox}", [LinksPerDay, LinkPause]),
            ($"email-pair:{userId}:{mailbox}", [LinksToOne]));
        if (reached == LinkPause)
        {
            throw new LfgException("We just sent a link. Wait a minute before asking for another.");
        }
        if (reached != null)
        {
            throw new LfgException("Too many links today. Try again tomorrow.");
        }
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
        user.PendingEmail = address;
        user.EmailTokenHash = Hash(token);
        user.EmailTokenExpiresAt = DateTimeOffset.UtcNow + LinkLifetime;
        await db.SaveChangesAsync();

        var link = accounts.SiteUrl() + ConfirmPage(token);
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

    //the page with the button that confirms the address. The token goes after the #, which browsers never send: it
    //stays out of the logs and of what other sites see
    public static string ConfirmPage(string token)
    {
        return "/retail/account#confirm-email=" + Uri.EscapeDataString(token);
    }

    //the address by itself, without a name around it ("Someone <a@b.com>"), more addresses or line breaks
    private static string BareAddress(string text)
    {
        text = text.Trim();
        var plain = text.Length <= LongestAddress && !text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || "<>()[],;:\\\"".Contains(c));
        if (!plain || !MailAddress.TryCreate(text, out var parsed) || parsed.Address != text)
        {
            throw new LfgException("That isn't an email address.");
        }
        return text;
    }

    //What is counted as the same address: a+1@b.com and a+2@b.com arrive in one mailbox, Gmail ignores dots, and a
    //domain can be written in other letters that mean the same. Only for counting; the email goes to what was typed.
    public static string Mailbox(string address)
    {
        address = address.Normalize(NormalizationForm.FormKC).ToLowerInvariant();
        var at = address.LastIndexOf('@');
        var name = address[..at].Split('+')[0];
        var domain = address[(at + 1)..].TrimEnd('.');
        try
        {
            domain = new IdnMapping().GetAscii(domain).ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            //not a name that can be written that way, so it counts as typed
        }
        if (domain is "gmail.com" or "googlemail.com")
        {
            return name.Replace(".", "") + "@gmail.com";
        }
        return name + "@" + domain;
    }

    //the player pressed the button on that page; returns false when it's unknown or expired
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
        var players = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.Email != null).Select(u => new { u.Id, Email = u.Email! }).ToListAsync();
        if (players.Count == 0)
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
            TurnOffUrl = $"{site}/{LfgCatalog.FlavorSegment(group.Game)}/account",
        };
        foreach (var player in players)
        {
            if (limits.Take($"match-email:{player.Id}", MatchEmails) != null)
            {
                logger.LogInformation("LFG user {UserId} has had enough match emails for now", player.Id);
                continue;
            }
            Send(player.Email, subject, withLink);
        }
    }

    private void Send(string address, string subject, EmailContent content)
    {
        if (!email.Enqueue(content.To(address, subject)))
        {
            logger.LogWarning("Too many emails are waiting: {Subject} wasn't sent", subject);
        }
    }

    private static string Hash(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }
}
