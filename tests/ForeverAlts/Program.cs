using System.Net;
using System.Reflection;
using System.Text;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Controllers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

//Forever alt tracking: which characters count as one account, and how they are filed and found.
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

//---- the matching rules ----
Check(ForeverPetMatch.Filed([5, 0, 3, -1, 5, 9]).SequenceEqual([3, 5, 9]), "Missing and repeated ids must not be filed");
Check(ForeverPetMatch.Filed([]).Length == 0, "No pets files nothing");
var collector = Enumerable.Range(1, 300).ToArray();
Check(ForeverPetMatch.Filed(collector).Length == ForeverPetMatch.MaxFiled, "A big collection must be capped");
Check(ForeverPetMatch.Filed(collector.Append(9999)).SequenceEqual(ForeverPetMatch.Filed(collector)), "A new pet must not push out a filed one");
Check(ForeverPetMatch.SameAccount(ForeverPetMatch.Filed(collector), ForeverPetMatch.Filed(collector.Skip(20))), "Released pets must not split an account");
Check(ForeverPetMatch.SameAccount([1, 2, 3], [1, 2, 3]), "The same pets are one account");
Check(ForeverPetMatch.SameAccount([1], [1, 2, 3, 4, 5, 6]), "A character read before the later pets is still the same account");
Check(!ForeverPetMatch.SameAccount([1, 2, 3], [4, 5, 6]), "Different pets are different accounts");
Check(!ForeverPetMatch.SameAccount([1, 2, 3, 4], [4, 5, 6, 7, 8]), "One shared pet among several must not join two accounts");
Check(!ForeverPetMatch.SameAccount([], []), "Characters without pets must not match each other");

//---- filing and finding ----
var values = new Dictionary<string, RedisValue>();
var sets = new Dictionary<string, HashSet<string>>();
var hashes = new Dictionary<string, string>();
var expiries = new HashSet<string>();
var database = Stub.Create<IDatabase>((method, args) =>
{
    lock (values)
    {
        switch (method.Name)
        {
            case "KeyExistsAsync":
                return Task.FromResult(values.ContainsKey(((RedisKey)args[0]!).ToString()));
            case "StringGetAsync" when args[0] is RedisKey[] keys:
                return Task.FromResult(keys.Select(k => values.GetValueOrDefault(k.ToString())).ToArray());
            case "StringGetAsync":
                return Task.FromResult(values.GetValueOrDefault(((RedisKey)args[0]!).ToString()));
            case "StringSetAsync":
                values[((RedisKey)args[0]!).ToString()] = (RedisValue)args[1]!;
                return Task.FromResult(true);
            case "SetAddAsync":
                var added = ((RedisKey)args[0]!).ToString();
                sets.TryAdd(added, []);
                return Task.FromResult(sets[added].Add(args[1]!.ToString()!));
            case "SetRemoveAsync":
                return Task.FromResult(sets.GetValueOrDefault(((RedisKey)args[0]!).ToString())?.Remove(args[1]!.ToString()!) == true);
            case "SetMembersAsync":
                return Task.FromResult((sets.GetValueOrDefault(((RedisKey)args[0]!).ToString()) ?? []).Select(m => (RedisValue)m).ToArray());
            case "SetCombineAsync":
                return Task.FromResult(((RedisKey[])args[1]!).SelectMany(k => sets.GetValueOrDefault(k.ToString()) ?? []).Distinct().Select(m => (RedisValue)m).ToArray());
            case "HashSetAsync":
                foreach (var entry in (HashEntry[])args[1]!)
                {
                    hashes[entry.Name.ToString()] = entry.Value.ToString();
                }
                return Task.CompletedTask;
            case "HashGetAsync" when args[1] is RedisValue[] fields:
                return Task.FromResult(fields.Select(f => (RedisValue)hashes.GetValueOrDefault(f.ToString())).ToArray());
            case "HashGetAsync":
                return Task.FromResult((RedisValue)hashes.GetValueOrDefault(args[1]!.ToString()!));
            case "KeyExpireAsync":
                return Task.FromResult(expiries.Add(((RedisKey)args[0]!).ToString()));
            default:
                throw new NotSupportedException(method.Name);
        }
    }
});
var redis = Stub.Create<IConnectionMultiplexer>((method, _) =>
{
    if (method.Name == "GetDatabase")
    {
        return database;
    }
    throw new NotSupportedException(method.Name);
});
var handler = new BlizzardHandler();
using var http = new HttpClient(handler);
using var limited = new RateLimitedHttpClient(http);
using var memory = new MemoryCache(new MemoryCacheOptions());
var proxyType = typeof(ForeverCharacterController).Assembly.GetType("WarcraftRedisProxy")!;
var logger = typeof(NullLogger<>).MakeGenericType(proxyType).GetField("Instance")!.GetValue(null);
var proxy = (IWarcraftRedisProxy)Activator.CreateInstance(proxyType, new WarcraftClient("test-id", "test-secret", limited), redis, memory, logger)!;

ForeverStatsCharacter Sample(int id, string slug, string region, int level)
{
    var names = slug.Split('-');
    return new ForeverStatsCharacter
    {
        CharacterId = id, Region = region, Slug = slug, Name = names[0], Surname = names[1], Level = level,
        RulesetName = "Normal", Faction = "HORDE", ClassName = "Mage", RaceName = "Orc", SpecName = "", GuildSlug = "g",
    };
}
//a browser refresh in the test: Blizzard is asked again
void ForgetCachedPets()
{
    lock (values)
    {
        foreach (var key in values.Keys.Where(k => k.Contains("GetForeverPets")).ToList())
        {
            values.Remove(key);
        }
    }
}

handler.Characters["us/main-one"] = (1, [11, 12, 13]);
handler.Characters["us/alt-two"] = (2, [11, 12, 13]);
handler.Characters["us/alt-three"] = (3, [11]);
handler.Characters["us/other-four"] = (4, [21, 13, 22, 23]);
handler.Characters["us/bare-five"] = (5, []);
handler.Characters["us/bare-six"] = (6, []);
handler.Characters["eu/main-one"] = (1, [31, 11, 12, 13]);
var sample = new[]
{
    Sample(2, "alt-two", "us", 20), Sample(3, "alt-three", "us", 60), Sample(4, "other-four", "us", 60), Sample(5, "bare-five", "us", 60),
    Sample(1, "main-one", "eu", 60), Sample(0, "old-record", "us", 60),
};
var due = await proxy.ForeverCharactersToFile(sample, DateTimeOffset.UtcNow);
Check(due.Count == 5 && due.All(c => c.CharacterId > 0), "Characters never filed are due, and records without an id wait for one");
foreach (var character in due)
{
    Check(await proxy.CrawlForeverPets(character) == ForeverAltFiling.Filed, "The crawl must file characters");
}
Check((await proxy.ForeverCharactersToFile(sample, DateTimeOffset.UtcNow.AddDays(-7))).Count == 0, "Filed characters are not due for a week");
Check((await proxy.ForeverCharactersToFile(sample, DateTimeOffset.UtcNow.AddMinutes(1))).Count == 5, "Characters filed long ago are due again");

var found = await proxy.GetForeverAlts("main-one", "us");
Check(found!.Alts.Select(a => a.Slug).SequenceEqual(["alt-three", "alt-two"]), "Alts must be the account's others, highest level first");
Check(found.Self.Id == 1 && found.Self.Name == "Main One", "The character itself must be named from its profile");
Check((await proxy.GetForeverAlts("alt-two", "us"))!.Alts.Any(a => a.Id == 1), "Opening a profile must file its character for its alts to find");
Check((await proxy.GetForeverAlts("other-four", "us"))!.Alts.Count == 0, "One pet in common must not join two accounts");
Check((await proxy.GetForeverAlts("bare-six", "us"))!.Alts.Count == 0, "A character without pets has no alts");
Check((await proxy.GetForeverAlts("main-one", "eu"))!.Alts.Count == 0, "The same pet ids in another region are other pets");
Check(sets.Keys.All(expiries.Contains), "Every pet's set must expire");
Check(await proxy.GetForeverAlts("nobody-here", "us") == null, "A character without a profile has no alt list");

handler.Characters["us/main-one"] = (1, [12, 13]);
ForgetCachedPets();
await proxy.RefreshForeverAlt("main-one", "us");
Check(!sets["forever_PetOwners-us-11"].Contains("1"), "A released pet must no longer point at the character");

ForgetCachedPets();
handler.PetsStatus = HttpStatusCode.InternalServerError;
await proxy.RefreshForeverAlt("alt-two", "us");
Check((await proxy.GetForeverAlts("alt-two", "us"))!.Alts.Any(a => a.Id == 1), "The pets on file must answer while Blizzard doesn't");
Check(await proxy.CrawlForeverPets(sample[0]) == ForeverAltFiling.Failed, "A failed call must not count as filed");
await proxy.FileForeverPets("main-one", "us", null);
handler.PetsStatus = HttpStatusCode.OK;
Check((await proxy.GetForeverAlts("alt-two", "us"))!.Alts.Any(a => a.Id == 1), "Failures must not unfile anyone");

values.Remove("forever_AltCharacter-us-3");
Check((await proxy.GetForeverAlts("alt-two", "us"))!.Alts.All(a => a.Id != 3), "A character whose record aged out must not be listed");
Check(!sets["forever_PetOwners-us-11"].Contains("3"), "and must leave the pet's set");
Check(await proxy.CrawlForeverPets(Sample(9, "nobody-here", "us", 60)) == ForeverAltFiling.Missing, "A character without collections is missing, not failed");
Check((await proxy.ForeverCharactersToFile([Sample(9, "nobody-here", "us", 60)], DateTimeOffset.UtcNow.AddDays(-7))).Count == 0, "and isn't asked for again right away");

//---- answering from what is stored ----
async Task<(ForeverAltList? List, int Calls)> Ask(string slug, bool wait)
{
    var before = handler.Calls;
    var list = await proxy.GetForeverAlts(slug, "us", wait);
    return (list, handler.Calls - before);
}
void Forget(string part)
{
    lock (values)
    {
        foreach (var key in values.Keys.Where(k => k.Contains(part)).ToList())
        {
            values.Remove(key);
        }
    }
}
void ChangeRecord(int id, Func<string, string> change)
{
    var key = "forever_AltCharacter-us-" + id;
    values[key] = change(values[key].ToString());
}
handler.Characters["us/owner-ten"] = (10, [41, 42]);
handler.Characters["us/fresh-eleven"] = (11, [41, 42]);
handler.Characters["us/checked-twelve"] = (12, [41, 42]);
handler.Characters["us/old-thirteen"] = (13, [41, 42]);
handler.Specs["us/fresh-eleven"] = "Frost";
handler.Specs["us/old-thirteen"] = "Fire";

var never = await Ask("owner-ten", false);
Check(never.List == null && never.Calls == 0, "A character never filed must be unknown without wait, and not asked for");
Check((await Ask("not-anyone", false)).List == null, "and so must one that doesn't exist");
var sampledSpec = Sample(12, "checked-twelve", "us", 50);
sampledSpec.SpecName = "Arcane";
sampledSpec.SpecChecked = true;
await proxy.CrawlForeverPets(sampledSpec);
await proxy.CrawlForeverPets(Sample(11, "fresh-eleven", "us", 60));
handler.MostAtOnce = 0;
handler.Delay = 100;
var first = await Ask("owner-ten", true);
Check(first.Calls == 3 && handler.MostAtOnce == 2, "A first load takes the profile and pets together, then only the unknown spec");
Check(first.List!.Alts.Select(a => a.SpecName).SequenceEqual(["Frost", "Arcane"]), "Specs come from Blizzard, or from the crawl when it knows them");
handler.Delay = 0;

Forget("GetForever");
var stored = await Ask("owner-ten", false);
Check(stored.Calls == 0 && stored.List!.Alts.All(a => a.SpecName != null), "A filed character needs no calls, and a spec once read stays on its record");
Check((await Ask("owner-ten", true)).Calls == 0, "with wait neither");
Check(!ForeverAltQueue.Reader.TryRead(out _), "A record just filed isn't queued");

//a record from before specs were kept, and a character filed before slugs were
await proxy.CrawlForeverPets(Sample(13, "old-thirteen", "us", 40));
ChangeRecord(13, json => json.Replace("\"SpecName\":null,", ""));
Check(!values["forever_AltCharacter-us-13"].ToString().Contains("SpecName"), "The old record must have no spec field");
var partial = await Ask("owner-ten", false);
Check(partial.Calls == 0 && partial.List!.Alts.Single(a => a.Id == 13).SpecName == null, "An unknown spec must read as null without wait");
var filled = await Ask("owner-ten", true);
Check(filled.Calls == 1 && filled.List!.Alts.Single(a => a.Id == 13).SpecName == "Fire", "and be filled in with it");
Forget("AltSlug-us-checked-twelve");
Check((await Ask("checked-twelve", false)).List == null, "Without a slug or a sample record nobody is known");
await proxy.SaveForeverStatsCharacters([sampledSpec]);
var bySample = await Ask("checked-twelve", false);
Check(bySample.Calls == 0 && bySample.List!.Alts.Count == 3, "The sample must name a character filed before slugs were kept");
await proxy.CrawlForeverPets(Sample(11, "fresh-eleven", "us", 60));
Forget("GetForever");
Check((await Ask("owner-ten", false)).List!.Alts.Single(a => a.Id == 11).SpecName == "Frost", "Filing again without a spec must keep the known one");

values["forever_AltSlug-us-taken-name"] = 10;
Check((await Ask("taken-name", false)).List == null, "A record under another name must not answer for this one");

//specs that fail, and the bound on calls at once
for (var id = 100; id < 130; id++)
{
    var slug = "many-" + (char)('a' + (id - 100) / 26) + (char)('a' + (id - 100) % 26);
    handler.Characters["us/" + slug] = (id, [71, 72]);
    await proxy.CrawlForeverPets(Sample(id, slug, "us", 60));
}
handler.SpecsStatus = HttpStatusCode.InternalServerError;
var failing = await Ask("many-aa", true);
Check(failing.List!.Alts.Count == 29 && failing.List.Alts.All(a => a.SpecName == null), "Specs that fail must leave the list standing");
handler.SpecsStatus = HttpStatusCode.OK;
handler.MostAtOnce = 0;
handler.Delay = 20;
var many = await Ask("many-aa", true);
Check(many.Calls == 29 && handler.MostAtOnce <= 8, "At most eight spec calls at once");
handler.Delay = 0;

//an old record answers at once and is read again by the job
ChangeRecord(10, json => System.Text.RegularExpressions.Regex.Replace(json, "\"FiledAt\":\"[^\"]+\"", "\"FiledAt\":\"2026-01-01T00:00:00+00:00\""));
handler.Characters["us/owner-ten"] = (10, [41, 42, 43]);
Forget("GetForever");
Check((await Ask("owner-ten", false)).Calls == 0 && ForeverAltQueue.Reader.Count == 1, "An old record must answer without a call and be queued");
await Ask("owner-ten", false);
Check(ForeverAltQueue.Reader.Count == 1, "and be queued once");
var services = Stub.Create<IServiceProvider>((_, args) =>
{
    if ((Type)args[0]! == typeof(IServiceScopeFactory))
    {
        return new OneService(proxy);
    }
    throw new NotSupportedException();
});
var job = new ForeverAltJob(services, NullLogger<ForeverAltJob>.Instance);
await job.StartAsync(CancellationToken.None);
for (var i = 0; i < 100 && !values["forever_AltCharacter-us-10"].ToString().Contains("43"); i++)
{
    await Task.Delay(20);
}
await job.StopAsync(CancellationToken.None);
Check(values["forever_AltCharacter-us-10"].ToString().Contains("[41,42,43]"), "The job must file a queued character's pets again");

//---- a 404 for a character on file ----
handler.Characters["us/before-twenty"] = (20, [81, 82]);
handler.Characters["us/friend-twentyone"] = (21, [81, 82]);
await proxy.CrawlForeverPets(Sample(20, "before-twenty", "us", 60));
await proxy.CrawlForeverPets(Sample(21, "friend-twentyone", "us", 60));
handler.Characters.Remove("us/before-twenty");
handler.Characters["us/after-twenty"] = (20, [81, 82]);
var beforeName = Sample(20, "before-twenty", "us", 60);
var afterName = Sample(20, "after-twenty", "us", 60);
afterName.SeenAt = beforeName.SeenAt.AddDays(1);
Check((await proxy.ForeverCharactersToFile([afterName, beforeName], DateTimeOffset.UtcNow.AddMinutes(1))).Single().Slug == "after-twenty", "A renamed character is only read by its newest name");
await proxy.CrawlForeverPets(afterName);
Check(await proxy.CrawlForeverPets(beforeName) == ForeverAltFiling.Missing, "The old name has no collections");
Check((await proxy.GetForeverAlts("friend-twentyone", "us"))!.Alts.Single() is { Id: 20, Slug: "after-twenty" }, "and must not unfile the character or give it its old name back");
Check((await proxy.ForeverCharactersToFile([afterName], DateTimeOffset.UtcNow.AddDays(-7))).Count == 0, "It isn't asked for again right away");

//---- a retail list whose achievements can't be read ----
sets["retail_AltList-us-TEST"] = ["31", "32"];
values["retail_identity-us-31"] = "{\"id\":31,\"name\":\"Known\",\"realm\":\"area-52\",\"previous_names\":[]}";
values["retail_identity-us-32"] = "{\"id\":32,\"name\":\"Other\",\"realm\":\"area-52\",\"previous_names\":[]}";
var lastKey = proxy.ExternalVersionedKey("retail_LastAltKey/us/area-52/known");
values[lastKey] = "retail_AltList-us-TEST";
Check((await proxy.GetAltMembers("area-52", "Known", "us", GameFlavor.Retail, false))!.Alts.Single().Name == "Other", "The last known list is shown at once");
Check((await proxy.GetAltMembers("area-52", "Known", "us", GameFlavor.Retail, true))!.Alts.Single().Name == "Other", "and stays when Blizzard doesn't answer");
Forget("LastAltKey");
Check((await proxy.GetAltMembers("area-52", "Known", "us", GameFlavor.Retail, true))!.Alts.Count == 0, "A character nothing is known of has no alts");
Check(await proxy.GetAltMembers("area-52", "Known", "us", GameFlavor.Retail, false) == null, "or is unknown without asking");

//---- the supporter badge ----
SupporterService.BadgeRow Listed(long id, long user, bool hidden = false) => new(id, user, hidden);
var supporters = new HashSet<long> { 7 };
Check(SupporterService.ForeverBadge(1, [Listed(1, 7)], supporters), "A supporter's own character has the badge");
Check(SupporterService.ForeverBadge(1, [Listed(2, 7)], supporters), "and so does an alt of one");
Check(!SupporterService.ForeverBadge(1, [Listed(1, 8), Listed(2, 8)], supporters), "A player who isn't a supporter has none");
Check(!SupporterService.ForeverBadge(1, [], supporters), "Nor does an account nobody signed in with");
Check(!SupporterService.ForeverBadge(1, [Listed(1, 7, true), Listed(2, 7)], supporters), "A hidden character must not show whose alt it is");
Check(SupporterService.ForeverBadge(1, [Listed(1, 7), Listed(2, 7, true)], supporters), "Hiding one alt must not take the badge from the others");

Console.WriteLine($"{checks} checks passed");

//a scope that only has the proxy
class OneService(IWarcraftRedisProxy proxy) : IServiceScopeFactory, IServiceScope, IServiceProvider
{
    public IServiceScope CreateScope() => this;
    public IServiceProvider ServiceProvider => this;
    public object? GetService(Type serviceType) => proxy;
    public void Dispose() { }
}

public class Stub : DispatchProxy
{
    public Func<MethodInfo, object?[], object?> Handler { get; set; } = null!;
    public static T Create<T>(Func<MethodInfo, object?[], object?> handler) where T : class
    {
        var result = DispatchProxy.Create<T, Stub>();
        ((Stub)(object)result).Handler = handler;
        return result;
    }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => Handler(targetMethod!, args ?? []);
}

class BlizzardHandler : HttpMessageHandler
{
    //"region/slug" to the character's id and pets
    public Dictionary<string, (int Id, int[] Pets)> Characters { get; } = [];
    public HttpStatusCode PetsStatus { get; set; } = HttpStatusCode.OK;
    public HttpStatusCode SpecsStatus { get; set; } = HttpStatusCode.OK;
    //"region/slug" to the tree with the points
    public Dictionary<string, string> Specs { get; } = [];
    //calls so far without the token, the most that ran at once, and how long each takes
    public int Calls;
    public int MostAtOnce;
    public int Delay;
    private int running;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith("/token"))
        {
            return await Reply(request);
        }
        Interlocked.Increment(ref Calls);
        var now = Interlocked.Increment(ref running);
        lock (Specs)
        {
            MostAtOnce = Math.Max(MostAtOnce, now);
        }
        if (Delay > 0)
        {
            await Task.Delay(Delay, cancellationToken);
        }
        Interlocked.Decrement(ref running);
        return await Reply(request);
    }

    private Task<HttpResponseMessage> Reply(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        if (uri.AbsolutePath.EndsWith("/token"))
        {
            return Answer(HttpStatusCode.OK, """{"access_token":"test","token_type":"bearer","expires_in":3600}""");
        }
        var isPets = uri.AbsolutePath.EndsWith("/collections/pets");
        var slug = uri.AbsolutePath.Split('/')[4];
        if (!Characters.TryGetValue(uri.Host.Split('.')[0] + "/" + slug, out var character))
        {
            return Answer(HttpStatusCode.NotFound, """{"code":404,"type":"BLZWEBAPI00000404","detail":"Not Found"}""");
        }
        if (uri.AbsolutePath.EndsWith("/specializations"))
        {
            var tree = Specs.GetValueOrDefault(uri.Host.Split('.')[0] + "/" + slug, "Holy");
            return Answer(SpecsStatus, $$$"""{"specialization_groups":[{"is_active":true,"specializations":[{"specialization":{"id":1,"name":"{{{tree}}}"},"talents":[{"talent_rank":5}]}]}]}""");
        }
        if (isPets)
        {
            var pets = string.Join(",", character.Pets.Select(id => $$$"""{"id":{{{id}}},"species":{"id":1,"name":"Cat"}}"""));
            return Answer(PetsStatus, $$"""{"pets":[{{pets}}]}""");
        }
        var names = slug.Split('-').Select(n => char.ToUpper(n[0]) + n[1..]).ToArray();
        return Answer(HttpStatusCode.OK, $$"""{"id":{{character.Id}},"name":"{{names[0]}}","surname":"{{names[1]}}","level":60}""");
    }

    static Task<HttpResponseMessage> Answer(HttpStatusCode status, string json)
    {
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
    }
}
