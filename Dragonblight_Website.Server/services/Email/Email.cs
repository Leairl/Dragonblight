using System.Net;
using System.Net.Mail;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

//the mail server emails go through: any SMTP server, such as Resend (smtp.resend.com, user "resend", the API key as
//the password) or Gmail (smtp.gmail.com with an app password). With no Host, no emails go out;
//a development run writes them to the log.
public class EmailOptions
{
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    public string? User { get; set; }
    public string? Password { get; set; }
    //the sender, e.g. "Dragonblight <lfg@yourdomain.com>"; Resend only sends from a domain verified with it
    public string From { get; set; } = "Dragonblight <no-reply@localhost>";
    //where replies go, e.g. the site's Gmail address
    public string? ReplyTo { get; set; }
}

//Text is the plain-text version; Html, when set, is the styled one most mail apps show
public record EmailMessage(string To, string Subject, string Text, string? Html = null);

//emails wait here and are sent in the background, so a slow or broken mail server never holds up a page
public class EmailQueue
{
    public const int Capacity = 5000;
    //one address can't fill the queue and keep everyone else's emails out
    public const int WaitingPerAddress = 5;

    private readonly Channel<EmailMessage> channel = Channel.CreateBounded<EmailMessage>(Capacity);
    private readonly Dictionary<string, int> waiting = new(StringComparer.OrdinalIgnoreCase);

    //false when it wasn't taken: too many are waiting for this address, or in all. What already waits is never dropped.
    public bool Enqueue(EmailMessage message)
    {
        lock (waiting)
        {
            var count = waiting.GetValueOrDefault(message.To);
            if (count >= WaitingPerAddress || !channel.Writer.TryWrite(message))
            {
                return false;
            }
            waiting[message.To] = count + 1;
            return true;
        }
    }

    public async IAsyncEnumerable<EmailMessage> ReadAll([EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var message in channel.Reader.ReadAllAsync(ct))
        {
            lock (waiting)
            {
                var left = waiting.GetValueOrDefault(message.To) - 1;
                if (left > 0)
                {
                    waiting[message.To] = left;
                }
                else
                {
                    waiting.Remove(message.To);
                }
            }
            yield return message;
        }
    }
}

public class EmailSender(EmailQueue queue, Microsoft.Extensions.Options.IOptions<EmailOptions> options,
    IHostEnvironment environment, ILogger<EmailSender> logger) : BackgroundService
{
    private readonly EmailOptions opt = options.Value;

    public static bool IsConfigured(EmailOptions options)
    {
        return !string.IsNullOrWhiteSpace(options.Host);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var message in queue.ReadAll(stoppingToken))
        {
            try
            {
                if (!IsConfigured(opt))
                {
                    //the whole email, with its links, is only for the log of a development run
                    if (!environment.IsDevelopment())
                    {
                        logger.LogWarning("Email is off (Email:Host is empty): {Subject} wasn't sent", message.Subject);
                        continue;
                    }
                    logger.LogInformation("Email (not sent, Email:Host is empty) to {To}: {Subject}\n{Text}",
                        message.To, message.Subject, message.Text);
                    continue;
                }
                using var client = new SmtpClient(opt.Host, opt.Port) { EnableSsl = true };
                if (!string.IsNullOrWhiteSpace(opt.User))
                {
                    client.Credentials = new NetworkCredential(opt.User, opt.Password);
                }
                using var mail = new MailMessage
                {
                    From = new MailAddress(opt.From),
                    Subject = message.Subject,
                    Body = message.Text,
                    BodyEncoding = System.Text.Encoding.UTF8,
                    SubjectEncoding = System.Text.Encoding.UTF8,
                };
                if (!string.IsNullOrWhiteSpace(opt.ReplyTo))
                {
                    mail.ReplyToList.Add(opt.ReplyTo);
                }
                //multipart/alternative: the plain text first, the styled HTML after it (preferred by mail apps)
                if (message.Html != null)
                {
                    mail.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                        message.Html, System.Text.Encoding.UTF8, System.Net.Mime.MediaTypeNames.Text.Html));
                }
                //one address: Add(string) would take a list of them
                mail.To.Add(new MailAddress(message.To));
                await client.SendMailAsync(mail, stoppingToken);
                logger.LogInformation("Email sent: {Subject}", message.Subject);
            }
            catch (SmtpException ex)
            {
                //the mail server refused it (Resend refuses senders on a domain it hasn't verified); the site carries on
                logger.LogWarning("Couldn't send email: {Subject}. The mail server said: {Reason}",
                    message.Subject, ex.InnerException?.Message ?? ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Couldn't send email: {Subject}", message.Subject);
            }
        }
    }
}
