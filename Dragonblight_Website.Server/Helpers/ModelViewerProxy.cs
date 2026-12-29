using System.Net;
using System.Text.RegularExpressions;
using AspNetCore.Proxy.Options;

namespace Dragonblight_Website.Server.Helpers;

//How /data passes requests for the model viewer's files on to Wowhead: which files, and which headers go either way
public static partial class ModelViewerProxy
{
    public const string ClientName = "ProxyClient";
    private const string Root = "https://wow.zamimg.com/";
    private const int MaxPathLength = 200;

    //everything else stays here, above all the login cookie and the visitor's address
    private static readonly HashSet<string> RequestHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Accept", "Accept-Encoding", "Accept-Language", "Range", "If-None-Match", "If-Modified-Since", "User-Agent",
    };
    private static readonly HashSet<string> ResponseHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Accept-Ranges", "Age", "Cache-Control", "Content-Encoding", "Content-Length", "Content-Range", "Content-Type",
        "Date", "ETag", "Expires", "Last-Modified", "Vary",
    };

    //the two viewer builds index.html loads and the models, textures and data they ask for
    [GeneratedRegex(@"\Amodelviewer/(?:live|mists)/(?:[A-Za-z0-9_-]+/)*[A-Za-z0-9_-]+(?:\.[A-Za-z0-9_-]+)+\z")]
    private static partial Regex FilePath();

    //the file's address at Wowhead, or null for anything the viewer doesn't use
    public static string? Address(string? path)
    {
        if (path == null || path.Length > MaxPathLength || !FilePath().IsMatch(path))
        {
            return null;
        }
        return Root + path;
    }

    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        UseCookies = false,
        AllowAutoRedirect = false,
        //no tracing headers
        ActivityHeadersPropagator = null,
    };

    public static IHttpProxyOptionsBuilder Options() => HttpProxyOptionsBuilder.Instance
        .WithShouldAddForwardedHeaders(false)
        .WithHttpClientName(ClientName)
        .WithBeforeSend((_, request) =>
        {
            request.Content = null;
            foreach (var name in request.Headers.Select(h => h.Key).Where(name => !RequestHeaders.Contains(name)).ToList())
            {
                request.Headers.Remove(name);
            }
            return Task.CompletedTask;
        })
        .WithAfterReceive((context, response) =>
        {
            //none of the viewer's files redirect
            if ((int)response.StatusCode is >= 300 and < 400 && response.StatusCode != HttpStatusCode.NotModified)
            {
                response.StatusCode = HttpStatusCode.NotFound;
            }
            foreach (var name in response.Headers.Select(h => h.Key).Where(name => !ResponseHeaders.Contains(name)).ToList())
            {
                response.Headers.Remove(name);
            }
            foreach (var name in response.Content.Headers.Select(h => h.Key).Where(name => !ResponseHeaders.Contains(name)).ToList())
            {
                response.Content.Headers.Remove(name);
            }
            //a page or an SVG opened from here can't run scripts as this site
            context.Response.Headers.ContentSecurityPolicy = "sandbox; default-src 'none'; frame-ancestors 'none'";
            return Task.CompletedTask;
        })
        //the package's own answer shows the error and where it happened
        .WithHandleFailure((context, _) =>
        {
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status502BadGateway;
            }
            return Task.CompletedTask;
        });
}
