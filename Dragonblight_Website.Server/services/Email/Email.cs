using System.Net;
using System.Net.Mail;
using System.Threading.Channels;

//the mail server emails go through: any SMTP server, such as Resend (smtp.resend.com, user "resend", the API key as
//the password) or Gmail (smtp.gmail.com with an app password). With no Host, emails are only written to the log.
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
    private readonly Channel<EmailMessage> channel = Channel.CreateBounded<EmailMessage>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropOldest });

    public void Enqueue(EmailMessage message)
    {
        channel.Writer.TryWrite(message);
    }

    public IAsyncEnumerable<EmailMessage> ReadAll(CancellationToken ct)
    {
        return channel.Reader.ReadAllAsync(ct);
    }
}

public class EmailSender(EmailQueue queue, Microsoft.Extensions.Options.IOptions<EmailOptions> options,
    ILogger<EmailSender> logger) : BackgroundService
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
                    //no mail server yet: write it to the log so it can still be followed in development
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
                mail.To.Add(message.To);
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
