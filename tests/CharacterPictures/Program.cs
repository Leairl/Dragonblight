//Checks for the characters' pictures passed on as WebP: dotnet run --project tests/CharacterPictures
//With "serve <port>" it answers /api/Render with Blizzard's real pictures instead, to look at them.
using System.Net;
using System.Net.Http.Headers;
using SkiaSharp;

if (args.Length == 2 && args[0] == "serve")
{
    var site = Build("http://127.0.0.1:" + args[1], null);
    await site.RunAsync();
    return 0;
}

var passed = 0;
var failed = 0;
void Check(bool ok, string what)
{
    if (ok)
    {
        passed++;
        return;
    }
    failed++;
    Console.WriteLine("FAIL " + what);
}

static WebApplication Build(string url, HttpMessageHandler? blizzard)
{
    var builder = WebApplication.CreateBuilder();
    builder.Logging.ClearProviders();
    builder.WebHost.UseUrls(url);
    builder.Services.AddControllers();
    CharacterPictures.AddTo(builder.Services);
    if (blizzard != null)
    {
        builder.Services.AddHttpClient(CharacterPictures.ClientName).ConfigurePrimaryHttpMessageHandler(() => blizzard);
    }
    var app = builder.Build();
    app.MapControllers();
    return app;
}

static byte[] Png(int width, int height)
{
    using var bitmap = new SKBitmap(width, height);
    bitmap.Erase(SKColors.Transparent);
    using (var canvas = new SKCanvas(bitmap))
    {
        using var paint = new SKPaint { Color = SKColors.Red };
        canvas.DrawRect(width / 4f, height / 4f, width / 2f, height / 2f, paint);
    }
    using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
    return data.ToArray();
}

//---- which addresses ----
const string root = "https://render.worldofwarcraft.com/";
foreach (var path in new[] { "us/character/daggerspine/206/160660174-main-raw", "classic-us/character/arugal-au/57/21048889-main-raw", "forever-us/character/6934/46/1669934-main-raw", "forever-eu/character/46/1669934-main-raw" })
{
    Check(CharacterPictures.Address(path + ".webp") == root + path + ".png", path + " is a character's picture");
}
foreach (var path in new[]
{
    null, "", ".webp", "us/character/daggerspine/206/160660174-main-raw.png", "us/character/daggerspine/206/160660174-avatar.webp",
    "../us/character/a/1/2-main-raw.webp", "us/character/../1/2-main-raw.webp", "us/character/a%2f/1/2-main-raw.webp", "us/character/a@evil.example/1/2-main-raw.webp",
    "https://evil.example/us/character/a/1/2-main-raw.webp", "xx/character/a/1/2-main-raw.webp", "us/character/a/1/2-main-raw.webp\n", "us/character/a/1/2-main-raw.webp?x=.webp",
    "us/character/" + new string('a', 200) + "/1/2-main-raw.webp",
})
{
    Check(CharacterPictures.Address(path) == null, "refused: " + path);
}

//---- the pictures ----
var webp = CharacterPictures.Convert(Png(1600, 1200));
using (var codec = SKCodec.Create(SKData.CreateCopy(webp)))
{
    Check(codec.EncodedFormat == SKEncodedImageFormat.Webp && codec.Info.Width == 1600 && codec.Info.Height == 1200, "WebP of the same size");
    using var bitmap = SKBitmap.Decode(codec);
    Check(bitmap.GetPixel(5, 5).Alpha == 0 && bitmap.GetPixel(800, 600).Alpha == 255 && bitmap.GetPixel(800, 600).Red > 240, "what was see-through still is");
}
Check(CharacterPictures.Convert(Png(3000, 10)) == null, "a picture that is too wide isn't opened");
Check(CharacterPictures.Convert("not a picture"u8.ToArray()) == null, "a file that isn't a picture is refused");

//---- the requests ----
var blizzardSide = new Blizzard(Png(400, 300));
await using var app = Build("http://127.0.0.1:0", blizzardSide);
await app.StartAsync();
using var visitor = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };
const string picture = "/api/Render/us/character/daggerspine/206/160660174-main-raw.webp";

var together = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => visitor.GetAsync(picture)));
Check(together.All(a => a.StatusCode == HttpStatusCode.OK && a.Content.Headers.ContentType?.MediaType == "image/webp"), "every visitor gets the picture");
Check(blizzardSide.Calls == 1, "visitors who come together cost one call");
Check(together[0].Headers.CacheControl is { Public: true, MaxAge.TotalMinutes: 10 }, "Cloudflare and browsers keep it for ten minutes");
var again = new HttpRequestMessage(HttpMethod.Get, picture);
again.Headers.IfNoneMatch.Add(together[0].Headers.ETag!);
Check((await visitor.SendAsync(again)).StatusCode == HttpStatusCode.NotModified, "a browser that has the picture isn't sent it again");
Check(blizzardSide.Calls == 1, "a picture that was just checked isn't asked for again");

var missing = await visitor.GetAsync(picture.Replace("160660174", "404"));
Check(missing.StatusCode == HttpStatusCode.NotFound && missing.Headers.CacheControl?.NoStore == true, "a missing picture is not found, and nobody keeps that");
Check((await visitor.GetAsync("/api/Render/us/character/a/1/2-avatar.webp")).StatusCode == HttpStatusCode.NotFound && blizzardSide.Calls == 2, "another address never reaches Blizzard");
Check((await visitor.GetAsync(picture.Replace("160660174", "500"))).StatusCode == HttpStatusCode.NotFound, "an error at Blizzard is not found");

var pictures = app.Services.GetRequiredService<CharacterPictures>();
var before = blizzardSide.Calls;
pictures.Prepare(root + "us/character/daggerspine/206/77-main-raw.png");
pictures.Prepare("https://evil.example/us/character/daggerspine/206/78-main-raw.png");
pictures.Prepare(null);
Check((await visitor.GetAsync(picture.Replace("160660174", "77"))).IsSuccessStatusCode && blizzardSide.Calls == before + 1, "a prepared picture is ready, and only Blizzard's are prepared");

//---- one visitor asking for hundreds ----
using var greedy = new HttpClient { BaseAddress = visitor.BaseAddress };
var flood = Enumerable.Range(0, 300).Select(i => greedy.GetAsync(picture.Replace("160660174", "9000" + i))).ToList();
await Task.Delay(150);
var clock = System.Diagnostics.Stopwatch.StartNew();
await visitor.GetAsync(picture.Replace("160660174", "78"));
Check(clock.Elapsed.TotalSeconds < 4.5, $"another visitor is answered soon, after {clock.Elapsed.TotalSeconds:0.0} s");
var answers = await Task.WhenAll(flood);
Check(answers.All(a => a.StatusCode is HttpStatusCode.OK or HttpStatusCode.NotFound) && answers.Any(a => a.StatusCode == HttpStatusCode.NotFound), "what is too much is not found");
Check((await visitor.GetAsync(picture.Replace("160660174", "79"))).IsSuccessStatusCode, "afterwards pictures come as before");

Console.WriteLine($"{passed} checks passed");
if (failed > 0)
{
    Console.WriteLine($"{failed} FAILED");
    return 1;
}
return 0;

class Blizzard(byte[] png) : HttpMessageHandler
{
    public int Calls;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken stop)
    {
        Interlocked.Increment(ref Calls);
        await Task.Delay(100, stop);
        if (request.RequestUri!.AbsolutePath.Contains("/404-"))
        {
            return new HttpResponseMessage(HttpStatusCode.Forbidden);
        }
        if (request.RequestUri.AbsolutePath.Contains("/500-"))
        {
            throw new HttpRequestException("broken");
        }
        var answer = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(png) };
        answer.Headers.ETag = new EntityTagHeaderValue("\"abc\"");
        return answer;
    }
}
