using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Dragonblight_Website.Server.Helpers;

//Sent with every answer: the API, the static files and index.html
public static partial class SecurityHeaders
{
    //Keeps other sites from framing this one. X-Frame-Options isn't sent from here because Nginx already does.
    private const string NoFraming = "frame-ancestors 'self'";

    [GeneratedRegex(@"<script>(.*?)</script>", RegexOptions.Singleline)]
    private static partial Regex InlineScripts();

    //The site's Content-Security-Policy, and the only place to change it: a new outside host has to be added here, or
    //the browser won't load from it. index.html's own scripts are allowed by their hash, read from the page being served.
    public static string ContentSecurityPolicy(string indexHtml)
    {
        var hashes = InlineScripts().Matches(indexHtml.ReplaceLineEndings("\n"))
            .Select(script => " 'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(script.Groups[1].Value))) + "'");
        return string.Join("; ",
            "default-src 'self'",
            "base-uri 'none'",
            "object-src 'none'",
            "form-action 'self'",
            NoFraming,
            //jQuery, Wowhead's tooltips and model viewer, and the visitor statistics Cloudflare adds to every page
            "script-src 'self'" + string.Concat(hashes) + " 'wasm-unsafe-eval' https://code.jquery.com https://wow.zamimg.com https://nether.wowhead.com https://static.cloudflareinsights.com",
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com https://wow.zamimg.com",
            "font-src 'self' data: https://fonts.gstatic.com https://wow.zamimg.com",
            //blue posts show pictures from any host
            "img-src 'self' data: blob: https:",
            "media-src 'self' blob: https://wow.zamimg.com",
            "connect-src 'self' blob: https://nether.wowhead.com https://wow.zamimg.com https://cloudflareinsights.com",
            "worker-src 'self' blob:",
            "frame-src https://player.twitch.tv");
    }

    //Development has Swagger's pages and no built index.html, so the full policy is only for production
    private static string PolicyFor(IWebHostEnvironment environment)
    {
        var index = environment.WebRootFileProvider.GetFileInfo("index.html");
        if (!environment.IsProduction() || !index.Exists)
        {
            return NoFraming;
        }
        using var reader = new StreamReader(index.CreateReadStream());
        return ContentSecurityPolicy(reader.ReadToEnd());
    }

    //goes on before the static files, which answer without calling what comes after them
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app, IWebHostEnvironment environment)
    {
        var policy = PolicyFor(environment);
        var production = environment.IsProduction();
        return app.Use((context, next) =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
            headers.ContentSecurityPolicy = policy;
            if (production)
            {
                //not UseHsts: Nginx passes requests on over http, and UseHsts only answers https ones
                headers.StrictTransportSecurity = "max-age=31536000";
            }
            return next(context);
        });
    }
}
