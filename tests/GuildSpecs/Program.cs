using System.Collections.Concurrent;
using System.Net;
using System.Reflection;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Controllers;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

//The specs on guild pages: who is asked about and when, and looking them up in the background.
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

//---- the rules ----
var now = DateTimeOffset.UtcNow;
GuildSpecMember Member(int id, int level = 90) => new(id, "P" + id, "area-52", level);
Check(GuildSpecs.IsDue(null, now), "An unknown spec is due");
Check(!GuildSpecs.IsDue(new("Frost", now.AddHours(-47)), now) && GuildSpecs.IsDue(new("Frost", now.AddHours(-49)), now), "A spec is good for two days");
Check(!GuildSpecs.IsDue(new("", now.AddHours(-23)), now) && GuildSpecs.IsDue(new("", now.AddHours(-25)), now), "A hidden character is left alone for a day");
var known = new Dictionary<int, StoredSpec> { [1] = new("Frost", now.AddDays(-3)), [2] = new("Fire", now.AddDays(-9)), [3] = new("Arms", now), [4] = new("", now.AddDays(-3)) };
var due = GuildSpecs.Due([Member(1), Member(2), Member(3), Member(4), Member(5), Member(5), Member(6, 80)], known, 90, now);
Check(due.Select(m => m.Id).SequenceEqual([5, 4, 2, 1]), "Unknown members first, then the oldest; fresh, lower level and repeated ones are left out");

var pace = new CallPace(TimeSpan.FromMilliseconds(100), 3);
Check(pace.Take(now) == TimeSpan.Zero && pace.Take(now) == TimeSpan.FromMilliseconds(100) && pace.Take(now) == TimeSpan.FromMilliseconds(200), "Calls are spaced out");
Check(pace.Take(now.AddMinutes(59)) == null, "An hour's calls run out");
Check(pace.Take(now.AddMinutes(61)) == TimeSpan.Zero, "They come back as the hour passes");

//---- the lookup ----
string VersionedKey(string key) => (string)ProxyType().GetMethod("VersionedKey")!.Invoke(null, [key])!;
Type ProxyType() => typeof(IWarcraftRedisProxy).Assembly.GetType("WarcraftRedisProxy")!;
var values = new ConcurrentDictionary<string, RedisValue>();
var reads = 0;
var database = Stub.Create<IDatabase>((method, args) =>
{
    if (method.Name == "StringGetAsync" && args[0] is RedisKey[] keys)
    {
        Interlocked.Increment(ref reads);
        return Task.FromResult(keys.Select(k => values.GetValueOrDefault(k.ToString())).ToArray());
    }
    throw new NotSupportedException(method.Name);
});
var redis = Stub.Create<IConnectionMultiplexer>((method, _) =>
{
    if (method.Name == "GetDatabase")
    {
        return database;
    }
    throw new NotSupportedException(method.Name);
});
var asked = new ConcurrentQueue<string>();
var running = 0;
var mostAtOnce = 0;
//what Blizzard says about a name; null is a failure
Func<string, (int, string)?> blizzard = name => (int.Parse(name[1..]), "Frost");
var proxy = Stub.Create<IWarcraftRedisProxy>((method, args) =>
{
    if (method.Name == "GetProfileRegion")
    {
        return "profile-" + ((GameFlavor)args[1]!).NamespaceSegment() + args[0];
    }
    if (method.Name == "SaveToRedis")
    {
        values[(string)args[0]!] = RedisCompression.Pack((StoredSpec)args[1]!);
        return Task.CompletedTask;
    }
    if (method.Name == "AskCharacterSpec")
    {
        return Answer((string)args[1]!);
    }
    throw new NotSupportedException(method.Name);
});
async Task<(int CharacterId, string SpecName)?> Answer(string name)
{
    asked.Enqueue(name);
    lock (asked)
    {
        running++;
        mostAtOnce = Math.Max(mostAtOnce, running);
    }
    await Task.Delay(20);
    lock (asked)
    {
        running--;
    }
    return blizzard(name);
}
var provider = new ServiceCollection().AddScoped(_ => proxy).BuildServiceProvider();
GuildSpecService Service(int perHour = 100_000)
    => new(redis, provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<GuildSpecService>.Instance, new CallPace(TimeSpan.Zero, perHour));
async Task<Dictionary<int, string>> Finish(GuildSpecService service, string guild, List<GuildSpecMember> members, GameFlavor flavor = GameFlavor.Retail)
{
    for (var i = 0; i < 1000; i++)
    {
        var (names, pending) = await service.Get(guild, members, 90, "us", flavor);
        if (!pending)
        {
            return names;
        }
        await Task.Delay(10);
    }
    throw new Exception("The lookup of " + guild + " never ended");
}

var service = Service();
var guild = Enumerable.Range(1, 40).Select(i => Member(i)).Append(Member(41, 80)).ToList();
values[VersionedKey("GetCharacterarea-52p1profile-us")] = RedisCompression.Pack(new CharacterProfileSummary { Id = 1, ActiveSpec = new PlayableSpecializationReference { Name = "Beast Mastery" } });
values[VersionedKey("GetCharacterarea-52p2profile-us")] = RedisCompression.Pack(new CharacterProfileSummary { Id = 999, ActiveSpec = new PlayableSpecializationReference { Name = "Arms" } });
blizzard = name =>
{
    if (name == "p3")
    {
        return (0, "");
    }
    if (name == "p4")
    {
        return (12345, "Arms");
    }
    if (name == "p5")
    {
        return null;
    }
    return (int.Parse(name[1..]), "Frost");
};
var visits = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => service.Get("area-52/one", guild, 90, "us", GameFlavor.Retail)));
Check(visits.All(v => v.Pending && v.Names.Count == 0), "Every visitor is told that the specs are on their way");
var names = await Finish(service, "area-52/one", guild);
Check(asked.Count == 39 && asked.Distinct().Count() == 39, "Visitors share one lookup, and each member is asked about once");
Check(!asked.Contains("p1") && names[1] == "Beast Mastery", "A cached profile saves the call");
Check(names[2] == "Frost", "A cached profile of another character isn't used");
Check(!asked.Contains("p41") && !names.ContainsKey(41), "Lower level members aren't asked about");
Check(names[3] == "" && names[4] == "", "A hidden character, and a name that is someone else's now, are remembered without a spec");
Check(!names.ContainsKey(5), "A failure isn't remembered");
Check(mostAtOnce <= 4, "Four calls at once at most");
reads = 0;
Check(!(await service.Get("area-52/one", guild, 90, "us", GameFlavor.Retail)).Pending && asked.Count == 39, "The one that failed isn't asked about again right away");
Check(reads == 1, "A page reads the stored specs in one go");
asked.Clear();
blizzard = name => (int.Parse(name[1..]), "Frost");
Check((await Finish(Service(), "area-52/one", guild))[5] == "Frost" && asked.Count == 1, "It is asked about later, and the hidden ones are not");

//an old spec is shown until the new one is there
values[VersionedKey("retail_GuildSpec-us-50")] = RedisCompression.Pack(new StoredSpec("Fire", now.AddDays(-5)));
var first = await service.Get("area-52/old", [Member(50)], 90, "us", GameFlavor.Retail);
Check(first.Pending && first.Names[50] == "Fire", "An old spec is shown while it is asked for again");
Check((await Finish(service, "area-52/old", [Member(50)]))[50] == "Frost", "The new one replaces it");

//Blizzard is down
asked.Clear();
blizzard = _ => null;
var down = await Finish(service, "area-52/down", Enumerable.Range(100, 200).Select(i => Member(i)).ToList());
Check(down.Count == 0 && asked.Count >= 10 && asked.Count < 20, "It gives up when Blizzard keeps failing");

//the limits
blizzard = name => (int.Parse(name[1..]), "Frost");
asked.Clear();
Check((await Finish(Service(25), "area-52/spent", Enumerable.Range(400, 100).Select(i => Member(i)).ToList())).Count <= 25 && asked.Count == 25, "It stops when the hour's calls are used up");
asked.Clear();
await Finish(service, "area-52/big", Enumerable.Range(1000, 1100).Select(i => Member(i)).ToList());
Check(asked.Count == GuildSpecs.MaxCalls, "One guild gets a thousand calls at most");
var crowd = Service();
var started = await Task.WhenAll(Enumerable.Range(0, 9).Select(g => crowd.Get("area-52/g" + g, Enumerable.Range(5000 + g * 100, 50).Select(i => Member(i)).ToList(), 90, "us", GameFlavor.Retail)));
Check(started.Count(s => s.Pending) == 5, "Five guilds at once at most");
for (var g = 0; g < 9; g++)
{
    await Finish(crowd, "area-52/g" + g, []);
}

//MoP Classic
asked.Clear();
values[VersionedKey("classic_characterSpecNamep1area-52us")] = RedisCompression.Pack("Combat");
values[VersionedKey("classic_characterSpecNamep2area-52us")] = RedisCompression.Pack("");
var classic = await Finish(service, "area-52/one", [Member(1), Member(2)], GameFlavor.MistsClassic);
Check(classic[1] == "Combat" && classic[2] == "Frost" && asked.Single() == "p2", "Classic has its own cached specs, and an empty one is asked about");
Check((await Finish(service, "area-52/none", [])).Count == 0, "A guild with nothing to look up is never pending");

//---- the guild page ----
asked.Clear();
var ladder = new RatedCharacterList(now, [new RatedCharacter { Id = 9001, Name = "P9001", RealmSlug = "area-52", ClassName = "Mage", SpecName = "Arcane", Person = "id-9001", SeenAt = now, Ratings = [] }]);
GuildMember Row(int id, int level) => new() { Rank = 1, Character = new GuildCharacter { Id = id, Name = "P" + id, Level = level } };
var pageProxy = Stub.Create<IWarcraftRedisProxy>((method, _) => method.Name switch
{
    "GetGuild" => Task.FromResult<Guild?>(new Guild { Name = "Page" }),
    "GetGuildRoster" => Task.FromResult<GuildRoster?>(new GuildRoster { Members = [Row(9001, 90), Row(9002, 90), Row(9003, 70)] }),
    "GetNameLists" => Task.FromResult<ForeverNameLists?>(new ForeverNameLists()),
    "GetRedisData" => Task.FromResult<RatedCharacterList?>(ladder),
    _ => throw new NotSupportedException(method.Name),
});
var memory = new MemoryCache(new MemoryCacheOptions());
var controller = new GuildController(NullLogger<GuildController>.Instance, pageProxy, new GuildRankingService(redis, memory, pageProxy, NobodyHidden.Scopes(), NullLogger<GuildRankingService>.Instance), service)
{
    ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
};
async Task<GuildPage> Page() => (GuildPage)((OkObjectResult)(await controller.GetGuild("us", "area-52", "page")).Result!).Value!;
var page = await Page();
Check(page.SpecsPending && page.Members.Single(m => m.Name == "P9001").SpecName == "Arcane", "The page has the ladder's specs at once");
for (var i = 0; i < 100 && page.SpecsPending; i++)
{
    await Task.Delay(10);
    page = await Page();
}
Check(!page.SpecsPending && page.Members.Single(m => m.Name == "P9002").SpecName == "Frost", "Asking again gives the rest");
Check(page.Members.Single(m => m.Name == "P9003").SpecName == "" && asked.Single() == "p9002", "Only the highest level member who isn't on a ladder was asked about");

//---- Blizzard's answers ----
var http = new FakeBlizzard();
var client = new WarcraftClient("id", "secret", Region.US, Locale.en_US, new RateLimitedHttpClient(new HttpClient(http)));
var nullLogger = Activator.CreateInstance(typeof(NullLogger<>).MakeGenericType(ProxyType()))!;
var real = (IWarcraftRedisProxy)Activator.CreateInstance(ProxyType(), client, redis, new MemoryCache(new MemoryCacheOptions()), nullLogger)!;
http.Body = """{"id":7,"name":"Ann","active_spec":{"name":"Beast Mastery","id":253}}""";
Check(await real.AskCharacterSpec("area-52", "ann", "us", GameFlavor.Retail) == (7, "Beast Mastery"), "Retail's spec is on the profile");
http.Body = """{"character":{"name":"Ann","id":8},"active_specialization":{"name":"Combat","id":260}}""";
Check(await real.AskCharacterSpec("area-52", "ann", "us", GameFlavor.MistsClassic) == (8, "Combat"), "Classic's is with the talents");
Check(http.LastUrl.Contains("/ann/specializations?namespace=profile-classic-us"), "Classic asks the classic namespace");
http.Status = HttpStatusCode.NotFound;
http.Body = """{"code":404,"type":"BLZWEBAPI00000404","detail":"Not Found"}""";
Check(await real.AskCharacterSpec("area-52", "ann", "us", GameFlavor.Retail) == (0, ""), "Not found is an answer");
foreach (var status in new[] { HttpStatusCode.TooManyRequests, HttpStatusCode.InternalServerError, HttpStatusCode.Forbidden })
{
    http.Status = status;
    http.Body = "Downstream Error";
    Check(await real.AskCharacterSpec("area-52", "ann", "us", GameFlavor.Retail) == null, "Any other error is no answer");
}

Console.WriteLine($"{checks} checks passed");

public class FakeBlizzard : HttpMessageHandler
{
    public HttpStatusCode Status = HttpStatusCode.OK;
    public string Body = "";
    public string LastUrl = "";

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.AbsolutePath == "/oauth/token")
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"t","token_type":"bearer","expires_in":86400}""") });
        }
        LastUrl = request.RequestUri.ToString();
        return Task.FromResult(new HttpResponseMessage(Status) { Content = new StringContent(Body) });
    }
}

//nobody hid a character
public class NobodyHidden() : LfgCharacterService(null!)
{
    public static IServiceScopeFactory Scopes()
    {
        return new ServiceCollection().AddScoped<LfgCharacterService, NobodyHidden>().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    public override Task<HiddenAlts> HiddenFromAlts(GameFlavor game, string region) => Task.FromResult(new HiddenAlts([]));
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
