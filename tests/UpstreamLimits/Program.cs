using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Controllers;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using TwitchLib.Api.Core.Exceptions;
using Stream = TwitchLib.Api.Helix.Models.Streams.GetStreams.Stream;

//How much visitors can make the site ask of Twitch and Blizzard: the shared Twitch answers, and the guilds crawled
//for the Forever stats. No credentials, outside requests or Redis required.
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception(message);
    }
    checks++;
}

//---- one shared answer ----
var clock = new Clock();
SharedAnswer<string> Shared() => new(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10), TimeSpan.FromHours(1), clock);
var shared = Shared();
var asked = 0;
var gate = new TaskCompletionSource<string>();
Task<string> Slow()
{
    Interlocked.Increment(ref asked);
    return gate.Task;
}
var crowd = Enumerable.Range(0, 200).Select(_ => Task.Run(() => shared.Get(Slow))).ToArray();
await Task.Delay(200);
Check(asked == 1, "A crowd asks once");
gate.SetResult("first");
Check((await Task.WhenAll(crowd)).All(a => a == "first"), "Everyone in it gets the answer");
Task<string> Give(string value)
{
    asked++;
    return Task.FromResult(value);
}
Task<string> Fail()
{
    asked++;
    throw new HttpRequestException("down");
}
clock.Now += TimeSpan.FromSeconds(59);
Check(await shared.Get(() => Give("second")) == "first" && asked == 1, "It is kept for a minute");
clock.Now += TimeSpan.FromSeconds(1);
gate = new();
var refresh = shared.Get(Slow);
Check(await shared.Get(() => Give("other")) == "first" && asked == 2, "The last answer is given while someone asks again");
gate.SetResult("second");
Check(await refresh == "second", "The one asking gets the new one");
clock.Now += TimeSpan.FromSeconds(61);
Check(await shared.Get(Fail) == "second" && asked == 3, "The last good answer covers a failure");
Check(await shared.Get(Fail) == "second" && asked == 3, "A failure isn't followed by asking right away");
clock.Now += TimeSpan.FromSeconds(10);
Check(await shared.Get(() => Give("third")) == "third", "It is tried again soon after");
clock.Now += TimeSpan.FromMinutes(61);
async Task<bool> Throws(SharedAnswer<string> from)
{
    try
    {
        await from.Get(Fail);
        return false;
    }
    catch (InvalidOperationException)
    {
        return true;
    }
}
Check(await Throws(shared), "An answer over an hour old isn't given");
var down = Shared();
asked = 0;
Check(await Throws(down) && await Throws(down) && asked == 1, "Without any answer yet, a failure isn't followed by asking right away either");

//---- the Twitch controller ----
using var memory = new MemoryCache(new MemoryCacheOptions());
TwitchController Twitch(TwitchStreams streams, bool forever, params (string Key, string Value)[] settings)
{
    var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value))).Build();
    var context = new DefaultHttpContext();
    if (forever)
    {
        context.Request.Headers[GameFlavorRequest.HeaderName] = "forever";
    }
    return new TwitchController(NullLogger<TwitchController>.Instance, configuration, new TwitchService(configuration, null!, memory), null!, streams)
    {
        ControllerContext = new ControllerContext { HttpContext = context },
    };
}
var none = await Twitch(new TwitchStreams(), false).GetWowTwitchStreams();
Check(none.Result is BadRequestObjectResult, "Without credentials the answer is the one it was");
var filled = new TwitchStreams();
await filled.Top.Get(() => Task.FromResult<Stream[]?>([new Stream()]));
await filled.Forever.Get(() => Task.FromResult<Stream[]?>([]));
await filled.Supporters.Get(() => Task.FromResult<Stream[]?>([new Stream(), new Stream()]));
int Count(ActionResult<IEnumerable<Stream>> result) => ((IEnumerable<Stream>)((OkObjectResult)result.Result!).Value!).Count();
Check(Count(await Twitch(filled, false).GetWowTwitchStreams()) == 1 && Count(await Twitch(filled, true).GetWowTwitchStreams()) == 0
    && Count(await Twitch(filled, false).GetSupporterStreams()) == 2, "Each version gets its own kept answer, without asking Twitch");

bool TokenKeptAfter(Exception exception)
{
    memory.Set("twitch-app-token", "token");
    typeof(TwitchController).GetMethod("ForgetRefusedToken", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(Twitch(filled, false), [exception]);
    return memory.TryGetValue("twitch-app-token", out _);
}
Check(!TokenKeptAfter(new BadScopeException("401")) && !TokenKeptAfter(new TokenExpiredException("401")), "A refused token is forgotten");
Check(TokenKeptAfter(new HttpRequestException("down")) && TokenKeptAfter(new InternalServerErrorException("500")) && TokenKeptAfter(new TaskCanceledException()), "Any other failure keeps it");

//---- guilds waiting to be crawled ----
var queue = new ForeverStatsQueue();
Parallel.For(0, 50, _ => queue.QueueGuild("us", "same"));
Check(queue.Reader.Count == 1, "A guild is queued once");
queue.QueueGuild("eu", "same");
queue.QueueGuild("us", "");
Check(queue.Reader.Count == 2, "The same name in the other region is another guild, and no name is none");
for (var i = 0; i < 1000; i++)
{
    queue.QueueGuild("us", "guild-" + i);
}
Check(queue.Reader.Count == 100, "At most 100 wait");
var total = 0;
while (queue.Reader.TryRead(out _))
{
    total++;
}
queue.QueueGuild("us", "guild-999");
Check(queue.Reader.Count == 1, "A guild there was no room for can be queued later");
for (var i = 1000; i < 3000; i++)
{
    while (queue.Reader.TryRead(out _))
    {
        total++;
    }
    queue.QueueGuild("us", "guild-" + i);
}
total += queue.Reader.Count;
Check(total == 300, "At most 300 an hour, " + total);

//---- the crawl ----
var members = Enumerable.Range(1, 30).Select(i => new { character = new { id = i, name = "P" + i, surname = "Ðreamx", slug = "p" + i + "-ðreamx", level = 60 } });
var roster = JsonSerializer.Deserialize<ForeverGuildRoster>(JsonSerializer.Serialize(new { members }))!;
var guild = JsonSerializer.Deserialize<ForeverGuild>("""{"name":"Olympus Prime","ruleset":{"id":1,"name":"Normal"}}""")!;
var sample = new ConcurrentDictionary<string, ForeverStatsCharacter>();
var specCalls = new ConcurrentBag<string>();
var blizzardDown = false;
var searched = new List<string>();
var profiles = 0;
var proxy = Stub.Create<IWarcraftRedisProxy>((method, a) =>
{
    switch (method.Name)
    {
        case "GetForeverNameLists": return Task.FromResult<ForeverNameLists?>(new ForeverNameLists());
        case "GetForeverGuild": return Task.FromResult<ForeverGuild?>(guild);
        case "GetForeverGuildRoster": return Task.FromResult<ForeverGuildRoster?>(roster);
        case "GetForeverStatsCharacters": return Task.FromResult(sample.Values.ToList());
        case "ForeverCachedCharacters": return Task.FromResult(searched.ToList());
        case "GetForeverCharacter":
            Interlocked.Increment(ref profiles);
            return Task.FromResult<ForeverCharacterProfile?>(null);
        case "SaveForeverStatsCharacters":
            foreach (var c in (IEnumerable<ForeverStatsCharacter>)a[0]!)
            {
                sample[c.Slug] = JsonSerializer.Deserialize<ForeverStatsCharacter>(JsonSerializer.Serialize(c))!;
            }
            return Task.CompletedTask;
        case "GetForeverSpecName":
            specCalls.Add((string)a[0]!);
            if (blizzardDown)
            {
                return Task.FromResult<string?>(null);
            }
            return Task.FromResult<string?>("Arms");
        case "RemoveForeverStatsCharacters" or "SaveForeverStatsSummary": return Task.CompletedTask;
    }
    throw new NotSupportedException(method.Name);
});
ForeverStatsService Service(int calls) => new(proxy, new ForeverStatsBudget { Visitors = new CallPace(TimeSpan.Zero, calls), Hourly = new CallPace(TimeSpan.Zero, calls) }, NullLogger<ForeverStatsService>.Instance);

blizzardDown = true;
await Service(5).CrawlGuildNow("us", "olympus-prime", default);
Check(specCalls.Count == 5 && sample.Count == 30 && sample.Values.All(c => !c.SpecChecked), "Failed calls count too, and leave the characters to be tried again");
blizzardDown = false;
specCalls.Clear();
var service = Service(20);
await service.CrawlGuildNow("us", "olympus-prime", default);
Check(specCalls.Count == 20 && sample.Count == 30 && sample.Values.Count(c => c.SpecChecked) == 20, "The calls stop at the hour's share, with the whole roster still in the sample");
await service.CrawlGuildNow("us", "olympus-prime", default);
Check(specCalls.Count == 20, "Crawling more doesn't get more");
await Service(100).CrawlGuildNow("us", "olympus-prime", default);
Check(specCalls.Count == 30 && specCalls.Distinct().Count() == 30 && sample.Values.All(c => c.SpecName == "Arms"), "A later crawl asks only about the ones left");
await Service(100).CrawlGuildNow("us", "olympus-prime", default);
Check(specCalls.Count == 30, "Nobody is asked about again within three days");
sample["p7-ðreamx"].SpecCheckedAt = DateTimeOffset.UtcNow.AddDays(-4);
sample["p8-ðreamx"].SpecCheckedAt = null;
await Service(100).CrawlGuildNow("us", "olympus-prime", default);
Check(specCalls.Count == 32, "After that, and for records from before the time was kept, they are");
searched.AddRange(Enumerable.Range(0, 6000).Select(i => "c" + i + ",us"));
await Service(100).Run(default);
Check(profiles == 5000, "The hourly run looks at the 5,000 latest searches");
Console.WriteLine($"Passed {checks} upstream limit checks.");

class Clock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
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
