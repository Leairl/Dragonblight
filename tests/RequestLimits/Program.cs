using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Controllers;
using Dragonblight_Website.Server.Helpers;
using Dragonblight_Website.Server.Simulation;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

//What a visitor can send, how often, and what of it reaches Blizzard and Redis.
//No credentials, Blizzard requests or running Redis required.
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception(message);
    }
    checks++;
}

//---- names ----
string[] names = ["awakenx", "Ðreamx", "Çelestiél", "e\u0301lan", "Гордунни", "й", "и\u0306ван", "한글이름", "joe-gun", "zul'jin", "Quel’Thalas", "area 52", "area-52", "aggra-(português)", "pozzo-delleternità", "Страж Смерти", "azjol-nerub", "Dreadmaul-au"];
Check(names.All(RequestInput.IsName), "Every real name passes: " + string.Join(", ", names.Where(n => !RequestInput.IsName(n))));
string[] bad = ["a/b", "a\\b", "a?b", "a#b", "a%2fb", "a&b", "a@b", "a:b", "a*", "[ab]", "a\nb", "a\0", "..", ".", "a..b", "a,b", "a|b", "a\u202eb", "\ud800", "", new string('a', 65)];
Check(!bad.Any(RequestInput.IsName), "Nothing that means something in a URL or a Redis pattern does");
string[] brackets = ["2v2", "3v3", "5v5", "rbg", "shuffle", "blitz-overall", "shuffle-demonhunter-havoc", "blitz-deathknight-frost", "ARENA_3v3", "BATTLEGROUNDS", "SHUFFLE", "BLITZ"];
Check(brackets.All(RequestInput.IsBracket), "Every bracket");
Check(!new[] { "3v3/../x", "3v3?x=1", "3v3\n", "*", "shuffle-*", "3v3us", "anything", "0v0", "4v4", "\u0663v\u0663" }.Any(RequestInput.IsBracket), "Nothing else");
Check(RequestInput.Classes(["Mage", "Mage", "Death Knight:Frost", "Hunter:Beast Mastery"])!.Count == 3, "Each class once");
Check(RequestInput.Classes(["a_b*"]) == null && RequestInput.Classes([null!]) == null && RequestInput.Classes(Enumerable.Range(0, 61).Select(i => new string('a', i + 1)).ToList()) == null, "Not a class, and too many");

//---- a site with the real controllers ----
var blizzard = new Blizzard();
var values = new ConcurrentDictionary<string, RedisValue>();
var lists = new ConcurrentDictionary<string, List<string>>();
var hashes = new ConcurrentDictionary<string, string>();
var database = Stub.Create<IDatabase>((method, args) =>
{
    switch (method.Name)
    {
        case "get_Database":
            return 0;
        case "StringGetAsync" when args[0] is RedisKey[] keys:
            return Task.FromResult(keys.Select(k => values.GetValueOrDefault(k.ToString())).ToArray());
        case "StringGetAsync":
            return Task.FromResult(values.GetValueOrDefault(args[0]!.ToString()!));
        case "StringSetAsync":
            if (args.OfType<When>().FirstOrDefault() == When.NotExists)
            {
                return Task.FromResult(values.TryAdd(args[0]!.ToString()!, (RedisValue)args[1]!));
            }
            values[args[0]!.ToString()!] = (RedisValue)args[1]!;
            return Task.FromResult(true);
        case "KeyExistsAsync":
            return Task.FromResult(values.ContainsKey(args[0]!.ToString()!));
        case "KeyDelete":
            return values.TryRemove(args[0]!.ToString()!, out _);
        case "KeyDeleteAsync" when args[0] is RedisKey[] keys:
            return Task.FromResult((long)keys.Count(k => values.TryRemove(k.ToString(), out _)));
        case "KeyDeleteAsync":
            return Task.FromResult(values.TryRemove(args[0]!.ToString()!, out _));
        case "HashGetAsync":
            return Task.FromResult(RedisValue.Null);
        case "HashSetAsync":
            hashes[args[0] + "|" + args[1]] = args[2]!.ToString()!;
            return Task.FromResult(true);
        case "HashDeleteAsync":
            return Task.FromResult(false);
        case "HashGetAllAsync":
            return Task.FromResult(Array.Empty<HashEntry>());
        case "ListRangeAsync":
            return Task.FromResult(Array.Empty<RedisValue>());
        case "ListRemoveAsync":
            return Task.FromResult((long)lists.GetOrAdd(args[0]!.ToString()!, _ => []).RemoveAll(e => e == args[1]!.ToString()));
        case "ListRightPushAsync":
            lists.GetOrAdd(args[0]!.ToString()!, _ => []).Add(args[1]!.ToString()!);
            return Task.FromResult(1L);
        default:
            throw new NotSupportedException(method.Name);
    }
});
//a SCAN isn't supported here, so a refresh that made one would fail
var redis = Stub.Create<IConnectionMultiplexer>((method, _) =>
{
    if (method.Name == "GetDatabase")
    {
        return database;
    }
    throw new NotSupportedException(method.Name);
});
var proxyType = typeof(IWarcraftRedisProxy).Assembly.GetType("WarcraftRedisProxy")!;
var memory = new MemoryCache(new MemoryCacheOptions());
IWarcraftRedisProxy Proxy()
{
    var logger = typeof(NullLogger<>).MakeGenericType(proxyType).GetField("Instance")!.GetValue(null);
    return (IWarcraftRedisProxy)Activator.CreateInstance(proxyType, new WarcraftClient("site", "secret", new RateLimitedHttpClient(new HttpClient(blizzard))), redis, memory, logger)!;
}

var builder = WebApplication.CreateBuilder();
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddControllers(options => options.Filters.Add<RequestInputFilter>())
    .AddApplicationPart(typeof(ProfileController).Assembly);
builder.Services.AddVisitorRateLimits();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton(redis);
builder.Services.AddScoped(_ => Proxy());
builder.Services.AddSingleton<LadderRefreshQueue>();
//these are never reached here
builder.Services.AddScoped(services => new HiddenProfileService(services.GetRequiredService<IWarcraftRedisProxy>(), null!, null!, null!, memory, NullLogger<HiddenProfileService>.Instance));
builder.Services.AddScoped(_ => new RatingHistoryService(null!));
builder.Services.AddScoped(_ => new SimulationService(null!, null!, null!, null!));
await using var app = builder.Build();
app.UseVisitorRateLimits();
app.MapControllers();
app.MapGet("/data/file", () => "file");
app.MapPost("/api/Supporter/PatreonWebhook/test", () => "ok");
await app.StartAsync();
using var http = new HttpClient { BaseAddress = new Uri(app.Urls.First()) };

async Task<HttpResponseMessage> Send(HttpMethod method, string url, string? visitor = null, object? body = null)
{
    var request = new HttpRequestMessage(method, url);
    request.Headers.Add("X-Game-Flavor", "retail");
    if (visitor != null)
    {
        request.Headers.Add("CF-Connecting-IP", visitor);
    }
    if (body != null)
    {
        request.Content = JsonContent.Create(body);
    }
    return await http.SendAsync(request);
}
async Task<int> Get(string url) => (int)(await Send(HttpMethod.Get, url)).StatusCode;
string Profile(string server, string name, string region = "us")
    => $"/api/Profile/GetProfile?server={Uri.EscapeDataString(server)}&characterName={Uri.EscapeDataString(name)}&region={Uri.EscapeDataString(region)}";

//---- what is refused before anything is asked ----
Check(await Get(Profile("dalaran", "../../../data/wow/token/index")) == 400, "A path in a name");
Check(await Get(Profile("..", "x")) == 400, "A folder up as the realm");
Check(await Get(Profile("dalaran", "a?namespace=dynamic-us")) == 400, "A query in a name");
foreach (var region in new[] { "classic-us", "forever-us", "x-us", "us&a=b", "us/", "kr" })
{
    Check(await Get(Profile("dalaran", "x", region)) == 400, "Region " + region);
}
Check(await Get("/api/PvpLeaderboard/GetLadders?skip=0&take=50&region=us&bracket=3v3*") == 400, "A bracket with a pattern");
Check(await Get("/api/Simulation/Compare?region=us&server=a&characterName=b&region2=us&server2=a%2fb&characterName2=c") == 400, "The second character too");
Check(blizzard.Asked.IsEmpty && values.IsEmpty, "None of it reached Blizzard or Redis");

//---- pages and filters ----
string Ladder(int skip, int take) => $"/api/PvpLeaderboard/GetLadders?skip={skip}&take={take}&region=us&bracket=3v3";
Check(await Get(Ladder(0, 50)) == 200 && await Get(Ladder(5000, 50)) == 200, "The rankings' pages");
Check(await Get(Ladder(0, 1000000)) == 400 && await Get(Ladder(-1, 50)) == 400 && await Get(Ladder(0, 0)) == 400, "A whole ladder at once, or before its start");
async Task<int> Filtered(object classes, int take = 50)
    => (int)(await Send(HttpMethod.Post, $"/api/PvpLeaderboard/GetLadderFiltered?skip=0&take={take}&region=us&bracket=3v3", null, classes)).StatusCode;
Check(await Filtered(new[] { "Mage", "Death Knight:Frost" }) == 200, "The class filter");
Check(await Filtered(new[] { "Mage" }, 5000) == 400 && await Filtered(new[] { "*" }) == 400, "Too many rows, or not a class");
Check(await Filtered(Enumerable.Repeat("Mage", 40000)) is 400 or 413, "A big body");

//---- a character that exists ----
blizzard.Characters["area-52/ðreamx"] = (7, "Ðreamx", "area-52");
Check(await Get(Profile("area-52", "Ðreamx", "US")) == 200, "An accent, and a region in capitals");
Check(blizzard.Asked.Any(u => u.StartsWith("https://us.api.blizzard.com/profile/wow/character/area-52/%C3%B0reamx?namespace=profile-us&")), "The same URL as before");
Check(lists["retail_CachedCharacters"].SequenceEqual(["ðreamx,area-52,profile-us"]), "It is in the search");
blizzard.Characters["area 52/ðreamx"] = (7, "Ðreamx", "area-52");
Check(await Get(Profile("area 52", "Ðreamx")) == 200, "Another spelling Blizzard takes");
Check(lists["retail_CachedCharacters"].SequenceEqual(["ðreamx,area-52,profile-us"]), "is not another entry in the list kept for good");

//---- one that doesn't ----
blizzard.Asked.Clear();
Check(await Get("/api/PvpStat/GetPvPCurrentRating?server=dalaran&characterName=nobody&region=us") == 200, "Its ratings are zeros");
var first = blizzard.Asked.Count(u => u.Contains("/nobody"));
for (var i = 0; i < 5; i++)
{
    await Get("/api/PvpStat/GetPvPCurrentRating?server=dalaran&characterName=nobody&region=us");
}
Check(first == 1 && blizzard.Asked.Count(u => u.Contains("/nobody")) == 1, "Blizzard is asked for it once, not once a bracket each time");

//---- items ----
var gear = string.Join("&", Enumerable.Range(1, 19).Select(i => "item_ids=" + i));
blizzard.Asked.Clear();
Check(await Get("/api/DisplayId/GetDisplayInfos?" + gear) == 200, "A full set of gear");
Check(blizzard.Asked.Count(u => u.Contains("/item/")) == 19, "is asked for once each");
Check(await Get("/api/DisplayId/GetDisplayInfos?" + gear) == 200 && blizzard.Asked.Count(u => u.Contains("/item/")) == 19, "and what Blizzard doesn't have not again at once");
Check(await Get("/api/DisplayId/GetDisplayInfos?" + string.Join("&", Enumerable.Range(1, 200).Select(i => "item_ids=" + i))) == 400, "Not 200 at once");

blizzard.Asked.Clear();
blizzard.Down = true;
Check(await Get("/api/DisplayId/GetDisplayInfos?item_ids=7001") == 200, "Blizzard has a bad moment");
blizzard.Down = false;
await Get("/api/DisplayId/GetDisplayInfos?item_ids=7001");
Check(blizzard.Asked.Count(u => u.Contains("/item/7001")) == 2, "and the item is asked for again right after it");

//---- the refresh ----
async Task<int> Refresh(string server, string name, string? visitor = null)
    => (int)(await Send(HttpMethod.Post, $"/api/Profile/RefreshCharacter?server={Uri.EscapeDataString(server)}&characterName={Uri.EscapeDataString(name)}&region=us", visitor)).StatusCode;
values["v6:GetCharacterRatingarea-52ðreamx3v3profile-us"] = "1";
values["v6:GetCharacterRatingarea-52other3v3profile-us"] = "1";
Check(await Refresh("area-52", "ðreamx") == 204, "A refresh");
Check(!values.ContainsKey("v6:GetCharacterRatingarea-52ðreamx3v3profile-us") && values.ContainsKey("v6:GetCharacterRatingarea-52other3v3profile-us"), "drops the character's ratings and nobody else's");
Check(await Refresh("area-52", "Ðreamx") == 429 && await Refresh("Area 52", "ðreamx") == 429 && await Refresh("area-52ð", "reamx") == 429, "Another spelling isn't another character");
Check(await Refresh("area-52", "*") == 400, "A pattern is no name");
var queue = app.Services.GetRequiredService<LadderRefreshQueue>();
Check(queue.Add("a", "b", "us", GameFlavor.Retail) && !queue.Add("a", "b", "us", GameFlavor.Retail), "Waits once");
for (var i = 0; i < 1000; i++)
{
    queue.Add("a", "b" + i, "us", GameFlavor.Retail);
}
Check(!queue.Add("a", "last", "us", GameFlavor.Retail), "The queue has an end");

//---- how often ----
async Task<List<HttpResponseMessage>> Many(int times, string url, string? visitor)
{
    var answers = new ConcurrentBag<HttpResponseMessage>();
    await Parallel.ForEachAsync(Enumerable.Range(0, times), new ParallelOptions { MaxDegreeOfParallelism = 32 }, async (_, _) => answers.Add(await Send(HttpMethod.Get, url, visitor)));
    return answers.ToList();
}
Check((await Many(3000, Ladder(0, 50), null)).All(r => r.IsSuccessStatusCode), "Nobody is limited while the visitor's address isn't known");
Check((await Many(3000, Ladder(0, 50), "10.0.0.5")).All(r => r.IsSuccessStatusCode), "or is a proxy's");
Check((await Many(1000, Ladder(0, 50), "203.0.113.9")).All(r => r.IsSuccessStatusCode), "A busy office is fine");
var refused = (await Many(6000, Ladder(0, 50), "203.0.113.10")).Where(r => r.StatusCode == HttpStatusCode.TooManyRequests).ToList();
Check(refused.Count > 1000 && refused.All(r => r.Headers.RetryAfter?.Delta >= TimeSpan.FromSeconds(1)), "A flood is refused, with when to try again");
Check((await Send(HttpMethod.Get, Ladder(0, 50), "203.0.113.11")).IsSuccessStatusCode, "and only the flooder is");
Check((await Send(HttpMethod.Get, "/data/file", "203.0.113.10")).IsSuccessStatusCode, "The model viewer's files aren't counted");
Check((await Send(HttpMethod.Post, "/api/Supporter/PatreonWebhook/test", "203.0.113.10")).IsSuccessStatusCode, "nor is Patreon");
var refreshes = new List<int>();
for (var i = 0; i < 30; i++)
{
    refreshes.Add(await Refresh("dalaran", "alt" + (char)('a' + i % 26) + (char)('a' + i / 26), "203.0.113.12"));
}
Check(refreshes.Take(20).All(s => s == 204) && refreshes.Contains(429), "Twenty characters refreshed at once, not any number");
await app.StopAsync();

//---- the limit on Blizzard's side ----
async Task<HttpResponseMessage> Ask(string id, bool visitor)
{
    RateLimitedHttpClient.ForVisitor = visitor;
    //a client a request, as the site makes them
    using var client = new RateLimitedHttpClient(new HttpClient(new Quick()), 20);
    return await client.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://us.api.blizzard.com/x"), id);
}
var time = Stopwatch.StartNew();
await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => Ask("shared", true)));
Check(time.Elapsed > TimeSpan.FromSeconds(1.5), "Clients with the same key share its limit");
time.Restart();
await Task.WhenAll(Enumerable.Range(0, 15).Select(i => Ask("own" + i, true)));
Check(time.Elapsed < TimeSpan.FromSeconds(1), "and those with another don't");
var background = Enumerable.Range(0, 60).Select(_ => Ask("busy", false)).ToList();
await Task.Delay(100);
time.Restart();
await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Ask("busy", true)));
Check(time.Elapsed < TimeSpan.FromSeconds(1) && background.Count(t => !t.IsCompleted) > 20, "Visitors go ahead of background work");
Check((await Task.WhenAll(background)).All(r => r.IsSuccessStatusCode), "which gets done all the same");
//one visitor asks for far more than there is, another for a page
async Task<HttpResponseMessage> AskAs(string? who)
{
    RateLimitedHttpClient.Visitor = who;
    return await Ask("flooded", true);
}
var flood = Enumerable.Range(0, 1200).Select(_ => AskAs("203.0.113.1")).ToList();
await Task.Delay(100);
Check(flood.Count(t => t.IsCompleted && t.Result.StatusCode == HttpStatusCode.TooManyRequests) is > 200 and < 300, "The flooder's own line has an end");
time.Restart();
Check((await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => AskAs("203.0.113.2")))).All(r => r.IsSuccessStatusCode) && time.Elapsed < TimeSpan.FromSeconds(4), $"Everyone else waits for a moment, not for the whole flood: {time.Elapsed}");
Check(flood.Count(t => !t.IsCompleted) > 700, "which is still waiting");
Console.WriteLine($"{checks} checks passed");

public class Quick : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
}

public class Blizzard : HttpMessageHandler
{
    //"realm/name" as asked, to the character it is; anything else is a 404
    public ConcurrentDictionary<string, (int Id, string Name, string Realm)> Characters { get; } = [];
    public ConcurrentQueue<string> Asked { get; } = [];
    public volatile bool Down;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/token"))
        {
            return Task.FromResult(Json(HttpStatusCode.OK, "{\"access_token\":\"t\",\"token_type\":\"bearer\",\"expires_in\":86399}"));
        }
        Asked.Enqueue(request.RequestUri.AbsoluteUri);
        if (Down)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        }
        if (path.EndsWith("/pvp-season/index"))
        {
            return Task.FromResult(Json(HttpStatusCode.OK, "{\"seasons\":[],\"current_season\":{\"id\":40}}"));
        }
        if (path.EndsWith("/pvp-leaderboard/index"))
        {
            return Task.FromResult(Json(HttpStatusCode.OK, "{\"leaderboards\":[{\"name\":\"3v3\"}]}"));
        }
        var parts = Uri.UnescapeDataString(path).Split('/');
        if (parts.Length == 6 && Characters.TryGetValue(parts[^2] + "/" + parts[^1], out var character))
        {
            return Task.FromResult(Json(HttpStatusCode.OK, $"{{\"id\":{character.Id},\"name\":\"{character.Name}\",\"realm\":{{\"slug\":\"{character.Realm}\"}}}}"));
        }
        return Task.FromResult(Json(HttpStatusCode.NotFound, "{\"code\":404,\"type\":\"BLZWEBAPI00000404\",\"detail\":\"Not Found\"}"));
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string text)
        => new(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
}

public class Stub : DispatchProxy
{
    private Func<MethodInfo, object?[], object?> _handler = null!;

    public static T Create<T>(Func<MethodInfo, object?[], object?> handler) where T : class
    {
        var proxy = Create<T, Stub>();
        ((Stub)(object)proxy)._handler = handler;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args) => _handler(method!, args ?? []);
}
