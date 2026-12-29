using System.Net;
using System.Text;

//one email's content, rendered as styled HTML and as plain text (for mail apps that don't show HTML).
//Everything passed in is plain text and is HTML-encoded here, so names people chose can't inject markup.
public sealed class EmailContent
{
    public required string Heading { get; init; }
    public List<string> Paragraphs { get; init; } = [];
    public string? ButtonLabel { get; init; }
    public string? ButtonUrl { get; init; }
    //small print under the button
    public string? Footnote { get; init; }
    //where the emails can be turned off, for those that keep coming
    public string? TurnOffUrl { get; init; }

    public EmailMessage To(string address, string subject)
    {
        return new EmailMessage(address, subject, Text(), Html(subject));
    }

    public string Text()
    {
        var sb = new StringBuilder();
        sb.Append(Heading).Append("\n\n");
        foreach (var p in Paragraphs)
        {
            sb.Append(p).Append("\n\n");
        }
        if (ButtonUrl != null)
        {
            sb.Append(ButtonLabel).Append(": ").Append(ButtonUrl).Append("\n\n");
        }
        if (Footnote != null)
        {
            sb.Append(Footnote).Append("\n\n");
        }
        if (TurnOffUrl != null)
        {
            sb.Append("Turn off these emails: ").Append(TurnOffUrl).Append("\n\n");
        }
        sb.Append("Dragonblight LFG");
        return sb.ToString();
    }

    //mail apps ignore most CSS in <style>, so everything that matters is inline, laid out with tables
    public string Html(string subject)
    {
        static string E(string s)
        {
            return WebUtility.HtmlEncode(s);
        }
        const string font = "font-family:Inter,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";
        const string text = "#c9d1e0";

        var body = new StringBuilder();
        foreach (var p in Paragraphs)
        {
            body.Append($"<p style=\"margin:0 0 16px;{font};font-size:15px;line-height:24px;color:{text}\">{E(p)}</p>");
        }
        if (ButtonUrl != null)
        {
            var url = E(ButtonUrl);
            body.Append("<table role=\"presentation\" cellpadding=\"0\" cellspacing=\"0\" style=\"margin:8px 0 20px\"><tr>"
                + $"<td style=\"border-radius:8px;background:#0090ff\"><a href=\"{url}\" target=\"_blank\" "
                + $"style=\"display:inline-block;padding:12px 24px;{font};font-size:15px;font-weight:600;color:#ffffff;text-decoration:none;border-radius:8px\">{E(ButtonLabel ?? "Open")}</a></td></tr></table>"
                + $"<p style=\"margin:0 0 16px;{font};font-size:12px;line-height:18px;color:#7b8499\">Button not working? Paste this link into your browser:<br>"
                + $"<a href=\"{url}\" style=\"color:#70b8ff;word-break:break-all\">{url}</a></p>");
        }
        if (Footnote != null)
        {
            body.Append($"<p style=\"margin:0;{font};font-size:13px;line-height:20px;color:#7b8499\">{E(Footnote)}</p>");
        }
        var footer = "Dragonblight LFG";
        if (TurnOffUrl != null)
        {
            footer = "You're getting this because you added this address to Dragonblight LFG. "
                + $"<a href=\"{E(TurnOffUrl)}\" style=\"color:#70b8ff\">Turn off these emails</a>";
        }
        //the hidden line inboxes show next to the subject
        var preview = E(Paragraphs.FirstOrDefault() ?? Heading);

        return $"""
            <!DOCTYPE html>
            <html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="dark"><meta name="supported-color-schemes" content="dark">
            <title>{E(subject)}</title></head>
            <body style="margin:0;padding:0;background:#0f1519">
            <div style="display:none;max-height:0;overflow:hidden;opacity:0">{preview}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#0f1519">
            <tr><td align="center" style="padding:32px 16px">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px">
                <tr><td style="padding:0 4px 18px;{font};font-size:20px;font-weight:700;letter-spacing:.06em;text-transform:uppercase;color:#ffffff">
                  Dragon<span style="color:#0090ff">blight</span></td></tr>
                <tr><td style="background:#1d2830;border:1px solid #2c3a44;border-radius:14px;overflow:hidden">
                  <div style="height:4px;background:#0090ff"></div>
                  <div style="padding:28px 28px 24px">
                    <h1 style="margin:0 0 18px;{font};font-size:22px;line-height:30px;font-weight:700;color:#ffffff">{E(Heading)}</h1>
                    {body}
                  </div>
                </td></tr>
                <tr><td style="padding:18px 4px 0;{font};font-size:12px;line-height:18px;color:#5d6578">
                  {footer}
                </td></tr>
              </table>
            </td></tr></table>
            </body></html>
            """;
    }
}
