using System.Collections.Concurrent;
using System.Net;
using AspNetCore.Proxy;
using CORSProxy;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc.ApplicationParts;

//What /data passes on to Wowhead and back, against a stand-in for Wowhead that records what it receives, and the
//headers every answer carries. No requests to Wowhead.
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception(message);
    }
    checks++;
}

//---- a stand-in for Wowhead ----
var received = new ConcurrentQueue<(string Method, string Path, Dictionary<string, string> Headers, string Body)>();
var wowheadBuilder = WebApplication.CreateSlimBuilder();
wowheadBuilder.Logging.ClearProviders();
wowheadBuilder.WebHost.UseUrls("http://127.0.0.1:0");
var wowhead = wowheadBuilder.Build();
wowhead.Run(async context =>
{
    var body = await new StreamReader(context.Request.Body).ReadToEndAsync();
    received.Enqueue((context.Request.Method, context.Request.Path + context.Request.QueryString,
        context.Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase), body));
    var response = context.Response;
    response.Headers.SetCookie = "dragonblight_lfg=taken-over; Path=/";
    response.Headers.AccessControlAllowOrigin = "*";
    response.Headers.ETag = "\"abc\"";
    response.Headers.CacheControl = "public, max-age=300";
    response.Headers.StrictTransportSecurity = "max-age=1; includeSubDomains; preload";
    response.Headers.ContentSecurityPolicy = "default-src *";
    response.Headers["X-Amz-Cf-Id"] = "x";
    var path = context.Request.Path.Value!;
    if (path.EndsWith("moved.json"))
    {
        response.StatusCode = 301;
        response.Headers.Location = "https://elsewhere.example/";
        return;
    }
    if (path.EndsWith("dropped.json"))
    {
        context.Abort();
        return;
    }
    if (context.Request.Headers.IfNoneMatch == "\"abc\"")
    {
        response.StatusCode = 304;
        return;
    }
    if (context.Request.Headers.Range.Count > 0)
    {
        response.StatusCode = 206;
        response.Headers.ContentRange = "bytes 0-1/4";
        response.ContentType = "application/octet-stream";
        await response.WriteAsync("ab");
        return;
    }
    response.ContentType = path switch
    {
        _ when path.EndsWith(".html") => "text/html",
        _ when path.EndsWith(".svg") => "image/svg+xml",
        _ when path.EndsWith(".js") => "text/javascript",
        _ => "application/json",
    };
    response.ContentLength = 4;
    if (context.Request.Method != "HEAD")
    {
        await response.WriteAsync("abcd");
    }
});
await wowhead.StartAsync();

//---- the site's own proxy and headers, with the stand-in's address in place of Wowhead's ----
var webRoot = Directory.CreateTempSubdirectory("model-viewer-proxy").FullName;
File.WriteAllText(Path.Combine(webRoot, "index.html"), "<script>\n  first();\n</script><script src=\"https://code.jquery.com/x.js\"></script><p>home</p>");
File.WriteAllText(Path.Combine(webRoot, "icon.svg"), "<svg/>");
async Task<(WebApplication App, HttpClient Client)> StartSite(bool production)
{
    var environment = "Development";
    if (production)
    {
        environment = "Production";
    }
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { WebRootPath = webRoot, EnvironmentName = environment });
    builder.Logging.ClearProviders();
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Services.AddProxies();
    builder.Services.AddHttpClient(ModelViewerProxy.ClientName)
        .ConfigurePrimaryHttpMessageHandler(ModelViewerProxy.CreateHandler)
        .AddHttpMessageHandler(() => new ToStandIn(new Uri(wowhead.Urls.First())));
    builder.Services.AddSingleton(ModelViewerProxy.Options());
    builder.Services.AddControllers().ConfigureApplicationPartManager(parts =>
    {
        parts.ApplicationParts.Clear();
        parts.ApplicationParts.Add(new AssemblyPart(typeof(ProxyController).Assembly));
    });
    var app = builder.Build();
    app.UseSecurityHeaders(app.Environment);
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapControllers();
    app.MapFallbackToFile("/index.html");
    await app.StartAsync();
    return (app, new HttpClient(new SocketsHttpHandler { UseCookies = false, AllowAutoRedirect = false }) { BaseAddress = new Uri(app.Urls.First()) });
}
var (site, client) = await StartSite(production: true);

async Task<HttpResponseMessage> Send(string method, string path, params (string Name, string Value)[] headers)
{
    var request = new HttpRequestMessage(new HttpMethod(method), path);
    foreach (var (name, value) in headers)
    {
        request.Headers.TryAddWithoutValidation(name, value);
    }
    return await client.SendAsync(request);
}
string Header(HttpResponseMessage response, string name)
{
    if (response.Headers.TryGetValues(name, out var values) || response.Content.Headers.TryGetValues(name, out values))
    {
        return string.Join(" | ", values);
    }
    return "";
}

//---- what leaves ----
const string file = "/data/modelviewer/live/meta/character/4.json";
var answer = await Send("GET", file,
    ("Cookie", "dragonblight_lfg=secret"), ("Authorization", "Bearer secret"), ("CF-Connecting-IP", "203.0.113.9"),
    ("CF-IPCountry", "US"), ("X-Real-IP", "203.0.113.9"), ("X-Forwarded-For", "203.0.113.9"), ("Forwarded", "for=203.0.113.9"),
    ("Referer", "https://dragonblight.io/retail/profile/us/x/y"), ("Origin", "https://dragonblight.io"), ("X-Anything", "secret"),
    ("traceparent", "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01"), ("baggage", "a=secret"),
    ("Accept", "application/json"), ("Accept-Encoding", "gzip, br"), ("Accept-Language", "en"), ("User-Agent", "Browser/1.0"));
Check(answer.StatusCode == HttpStatusCode.OK && await answer.Content.ReadAsStringAsync() == "abcd", "A file of the viewer loads");
Check(received.TryDequeue(out var seen) && seen.Path == "/modelviewer/live/meta/character/4.json", "It is asked for at its own address");
Check(!seen.Headers.ContainsKey("Cookie") && !seen.Headers.Values.Any(v => v.Contains("secret")), "The login cookie stays here");
Check(!seen.Headers.Values.Any(v => v.Contains("203.0.113.9") || v.Contains("dragonblight")), "So do the visitor's address and the page they are on");
Check(seen.Headers.Keys.Order(StringComparer.Ordinal).SequenceEqual(["Accept", "Accept-Encoding", "Accept-Language", "Host", "User-Agent"]), "Only the headers the files need are sent: " + string.Join(", ", seen.Headers.Keys));

//---- what comes back ----
Check(Header(answer, "Set-Cookie") == "", "Wowhead can't set cookies here");
Check(Header(answer, "Access-Control-Allow-Origin") == "" && Header(answer, "X-Amz-Cf-Id") == "", "Its other headers are dropped");
Check(Header(answer, "ETag") == "\"abc\"" && Header(answer, "Cache-Control").Contains("max-age=300") && Header(answer, "Content-Type") == "application/json", "The ones for caching stay");
Check(Header(answer, "Strict-Transport-Security") == "max-age=31536000" && Header(answer, "X-Content-Type-Options") == "nosniff", "This site's own headers win");
foreach (var name in new[] { "page.html", "image.svg", "viewer/viewer.min.js" })
{
    var filePolicy = Header(await Send("GET", "/data/modelviewer/live/" + name), "Content-Security-Policy");
    Check(filePolicy.StartsWith("sandbox;") && !filePolicy.Contains('|') && !filePolicy.Contains("default-src *"), name + " can't run as this site");
}

//---- caching and parts of files ----
var unchanged = await Send("GET", file, ("If-None-Match", "\"abc\""));
Check(unchanged.StatusCode == HttpStatusCode.NotModified && Header(unchanged, "ETag") == "\"abc\"", "An unchanged file isn't sent again");
var part = await Send("GET", file, ("Range", "bytes=0-1"));
Check(part.StatusCode == HttpStatusCode.PartialContent && Header(part, "Content-Range") == "bytes 0-1/4", "Part of a file can be asked for");
var head = await Send("HEAD", file);
Check(head.StatusCode == HttpStatusCode.OK && head.Content.Headers.ContentLength == 4, "HEAD works");

//---- failures ----
var moved = await Send("GET", "/data/modelviewer/live/moved.json");
Check(moved.StatusCode == HttpStatusCode.NotFound && Header(moved, "Location") == "", "A redirect isn't followed or passed on");
var dropped = await Send("GET", "/data/modelviewer/live/dropped.json");
Check(dropped.StatusCode == HttpStatusCode.BadGateway && (await dropped.Content.ReadAsStringAsync()) == "", "A failure shows nothing about the server");

//---- what isn't passed on ----
received.Clear();
foreach (var method in new[] { "POST", "PUT", "DELETE", "PATCH", "OPTIONS" })
{
    Check((await Send(method, file)).StatusCode == HttpStatusCode.MethodNotAllowed, method + " is refused");
}
foreach (var path in new[]
{
    "/data/", "/data/js/tooltips.js", "/data/images/wow/icons/large/x.jpg", "/data/modelviewer/", "/data/modelviewer/live/", "/data/modelviewer/live",
    "/data/modelviewer/classic/meta/character/4.json", "/data/modelviewer/live/viewer", "/data//evil.example/x.js", "/data/@evil.example/x.js",
    "/data/modelviewer/live/%2e%2e/%2e%2e/js/x.js", "/data/modelviewer/live/..%2f..%2fjs/x.js", "/data/modelviewer/live/..%5cx.js",
    "/data/modelviewer/live/x.json%0d%0aCookie:a", "/data/modelviewer/live/x.json%3fa=1", "/data/modelviewer/live/" + new string('a', 300) + ".json",
})
{
    Check((await Send("GET", path)).StatusCode == HttpStatusCode.NotFound, path + " is refused");
}
Check(received.IsEmpty, "Nothing refused reaches Wowhead");
await Send("GET", file + "?a=secret");
Check(received.TryDequeue(out seen) && !seen.Path.Contains('?'), "The query stays here");

//---- every file the two viewers were seen asking for ----
foreach (var path in new[]
{
    "modelviewer/live/viewer/viewer.min.js", "modelviewer/mists/deployment/viewer/c3f890f/viewer.min.js",
    "modelviewer/live/meta/armor/1/687453.json", "modelviewer/live/meta/item/674696.json", "modelviewer/live/meta/itemvisual/2.json",
    "modelviewer/live/meta/charactercustomization/4.json", "modelviewer/mists/meta/npc/1.json", "modelviewer/mists/meta/object/1.json",
    "modelviewer/live/m2/137457.m2", "modelviewer/live/skin/484625.skin", "modelviewer/live/skel/2138633.skel", "modelviewer/live/bone/1053783.bone",
    "modelviewer/live/anim/1.anim", "modelviewer/mists/textures/120427.webp", "modelviewer/live/textures/1.png",
})
{
    Check(ModelViewerProxy.Address(path) == "https://wow.zamimg.com/" + path, path + " is let through");
}

//---- the rest of the site ----
var policy = SecurityHeaders.ContentSecurityPolicy(File.ReadAllText(Path.Combine(webRoot, "index.html")));
var firstHash = "'sha256-" + Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData("\n  first();\n"u8)) + "'";
Check(policy.Contains(firstHash) && policy.Split("'sha256-").Length == 2, "The page's own inline script is allowed by its hash, and nothing else is");
Check(!policy.Split("script-src")[1].Split(';')[0].Contains("unsafe-inline") && !policy.Contains("'unsafe-eval'"), "Injected scripts aren't allowed");
Check(SecurityHeaders.ContentSecurityPolicy("<script>\r\n  first();\r\n</script>").Contains(firstHash), "Windows line endings hash the way a browser reads them");
Check(policy.Split("script-src")[1].Split(';')[0].Contains("https://static.cloudflareinsights.com") && policy.Split("connect-src")[1].Split(';')[0].Contains("https://cloudflareinsights.com"),
    "Cloudflare's visitor statistics are allowed");
foreach (var path in new[] { "/", "/index.html", "/icon.svg", "/retail/profile/us/area-52/x", "/api/nothing-here" })
{
    var page = await Send("GET", path);
    Check(page.IsSuccessStatusCode && Header(page, "X-Content-Type-Options") == "nosniff" && Header(page, "Content-Security-Policy") == policy
        && Header(page, "Referrer-Policy") == "strict-origin-when-cross-origin" && Header(page, "Permissions-Policy") != "" && Header(page, "Strict-Transport-Security") != ""
        && Header(page, "X-Frame-Options") == "", path + " carries the site's headers, and leaves X-Frame-Options to Nginx");
}
await site.StopAsync();
(site, client) = await StartSite(production: false);
Check(Header(await Send("GET", "/"), "Strict-Transport-Security") == "", "Browsers aren't told to insist on https in development");
Check(Header(await Send("GET", "/"), "Content-Security-Policy") == "frame-ancestors 'self'", "Development keeps to the short policy");
await site.StopAsync();
await wowhead.StopAsync();
Directory.Delete(webRoot, true);
Console.WriteLine($"Passed {checks} model viewer proxy checks.");

class ToStandIn(Uri address) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri!.GetLeftPart(UriPartial.Authority) != "https://wow.zamimg.com")
        {
            throw new Exception("Asked " + request.RequestUri);
        }
        request.RequestUri = new Uri(address, request.RequestUri.PathAndQuery);
        return base.SendAsync(request, token);
    }
}
