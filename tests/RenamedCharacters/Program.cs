using System.Net;
using System.Reflection;
using System.Text;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

//Renamed characters: an old name leads to the new one and leaves the search, and the badges of the accounts named by hand.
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

const string Names = "retail_RenamedCharacters";
const string List = "retail_CachedCharacters";
var values = new Dictionary<string, RedisValue>();
var hashes = new Dictionary<string, Dictionary<string, RedisValue>>();
var list = new List<string>();
var scans = 0;
Dictionary<string, RedisValue> HashOf(object? key)
{
    var name = ((RedisKey)key!).ToString();
    hashes.TryAdd(name, []);
    return hashes[name];
}
var database = Stub.Create<IDatabase>((method, args) =>
{
    switch (method.Name)
    {
        case "get_Database":
            return 0;
        case "StringGetAsync" when args[0] is RedisKey[] keys:
            return Task.FromResult(keys.Select(k => values.GetValueOrDefault(k.ToString())).ToArray());
        case "StringGetAsync":
            return Task.FromResult(values.GetValueOrDefault(((RedisKey)args[0]!).ToString()));
        case "StringSetAsync":
            values[((RedisKey)args[0]!).ToString()] = (RedisValue)args[1]!;
            return Task.FromResult(true);
        case "KeyExistsAsync":
            return Task.FromResult(values.ContainsKey(((RedisKey)args[0]!).ToString()));
        case "KeyDeleteAsync":
            return Task.FromResult(values.Remove(((RedisKey)args[0]!).ToString()));
        case "HashGetAsync":
            return Task.FromResult(HashOf(args[0]).GetValueOrDefault(args[1]!.ToString()!));
        case "HashSetAsync":
            if ((When)args[3]! == When.NotExists)
            {
                return Task.FromResult(HashOf(args[0]).TryAdd(args[1]!.ToString()!, (RedisValue)args[2]!));
            }
            HashOf(args[0])[args[1]!.ToString()!] = (RedisValue)args[2]!;
            return Task.FromResult(true);
        case "HashDeleteAsync":
            return Task.FromResult(HashOf(args[0]).Remove(args[1]!.ToString()!));
        //the accounts of the badge checks: Jax's and Skide's
        case "SetContainsAsync":
            var member = args[1]!.ToString();
            return Task.FromResult((((RedisKey)args[0]!).ToString() == "one" && member == DeveloperCharacters.All[0].Id.ToString())
                || (((RedisKey)args[0]!).ToString() == "two" && member == SupporterCharacters.All[0].Id.ToString()));
        case "ListRemoveAsync":
            Check(((RedisKey)args[0]!).ToString() == List, "The search's list");
            return Task.FromResult((long)list.RemoveAll(entry => entry == args[1]!.ToString()));
        case "ListRightPushAsync":
            list.Add(args[1]!.ToString()!);
            return Task.FromResult((long)list.Count);
        default:
            throw new NotSupportedException(method.Name);
    }
});
async IAsyncEnumerable<RedisKey> Scan(string pattern)
{
    scans++;
    await Task.Yield();
    foreach (var key in values.Keys.Where(k => k.StartsWith(pattern.TrimEnd('*'))).ToList())
    {
        yield return key;
    }
}
var redisServer = Stub.Create<IServer>((method, args) => method.Name switch
{
    "get_IsConnected" => true,
    "get_IsReplica" => false,
    "KeysAsync" => Scan(((RedisValue)args[1]!).ToString()),
    _ => throw new NotSupportedException(method.Name),
});
var redis = Stub.Create<IConnectionMultiplexer>((method, _) => method.Name switch
{
    "GetDatabase" => database,
    "GetServers" => new[] { redisServer },
    _ => throw new NotSupportedException(method.Name),
});
var blizzard = new BlizzardHandler();
using var http = new HttpClient(blizzard);
using var limited = new RateLimitedHttpClient(http);
using var memory = new MemoryCache(new MemoryCacheOptions());
var proxyType = typeof(IWarcraftRedisProxy).Assembly.GetType("WarcraftRedisProxy")!;
var logger = typeof(NullLogger<>).MakeGenericType(proxyType).GetField("Instance")!.GetValue(null);
var proxy = (IWarcraftRedisProxy)Activator.CreateInstance(proxyType, new WarcraftClient("test-id", "test-secret", limited), redis, memory, logger)!;
var flavor = GameFlavor.Retail;
async Task<(int? Id, bool NotFound)> Open(string realm, string name)
{
    var (profile, notFound) = await proxy.FindCharSummary(realm, name, "us", flavor);
    return (profile?.Id, notFound);
}
//a day later, when the saved profiles have expired
void Expire()
{
    foreach (var key in values.Keys.Where(k => k.Contains("GetCharacter")).ToList())
    {
        values.Remove(key);
    }
}

//---- a rename the site finds by the new name ----
blizzard.Characters["dalaran/oldname"] = 1;
Check((await Open("dalaran", "oldname")).Id == 1 && list.SequenceEqual(["oldname,dalaran,profile-us"]), "A character looked up is in the search");
Check(await proxy.FindRenamed("dalaran", "oldname", "us", flavor) == null, "It has no other name yet");
blizzard.Characters.Remove("dalaran/oldname");
blizzard.Characters["area-52/newname"] = 1;
await proxy.RecordCharacter(1, "Newname", "area-52", "us", flavor);
Check(list.Count == 0 && HashOf((RedisKey)Names).ContainsKey("oldname,dalaran,profile-us"), "The old name leaves the search");
Check((await Open("dalaran", "oldname")).NotFound, "and its saved profile is gone, so the old page isn't shown for another day");
Check(await proxy.FindRenamed("Dalaran", "Oldname", "us", flavor) == new RenamedCharacter("Newname", "area-52"), "The old name leads to the new one");
Check(list.SequenceEqual(["newname,area-52,profile-us"]), "and only the new one is in the search");
Check(await proxy.FindRenamed("dalaran", "oldname", "us", flavor) != null, "It does so again the next time");
Check(await proxy.FindRenamed("dalaran", "nobody", "us", flavor) == null && await proxy.FindRenamed("dalaran", "oldname", "eu", flavor) == null, "A name nobody had, or another region, leads nowhere");

//---- lists that are older than the rename ----
await proxy.RecordCharacter(1, "Oldname", "dalaran", "us", flavor);
var identity = (await proxy.GetCharacterIdentity(1, "us", flavor))!;
Check(identity.Name == "Newname" && identity.PreviousNames.Single().Name == "oldname", "An old ladder doesn't bring the old name back");
blizzard.Characters.Remove("area-52/newname");
Expire();
Check(await proxy.FindRenamed("dalaran", "oldname", "us", flavor) == null, "A character that is hidden now isn't given away");
blizzard.Characters["dalaran/oldname"] = 1;
Check((await Open("dalaran", "oldname")).Id == 1, "Renamed back");
identity = (await proxy.GetCharacterIdentity(1, "us", flavor))!;
Check(identity.Name == "oldname" && identity.PreviousNames.Single().Name == "Newname", "The profile itself does bring it back");
Check(!HashOf((RedisKey)Names).ContainsKey("oldname,dalaran,profile-us") && await proxy.FindRenamed("area-52", "newname", "us", flavor) == new RenamedCharacter("oldname", "dalaran"), "and the other name leads there now");

//---- someone else takes the name ----
blizzard.Characters["dalaran/taken"] = 2;
await Open("dalaran", "taken");
blizzard.Characters["dalaran/moved"] = 2;
blizzard.Characters["dalaran/taken"] = 3;
await proxy.RecordCharacter(2, "Moved", "dalaran", "us", flavor);
Check((await Open("dalaran", "taken")).Id == 3 && list.Contains("taken,dalaran,profile-us"), "A name that was taken is the new owner's");
Check(!HashOf((RedisKey)Names).ContainsKey("taken,dalaran,profile-us"), "and no longer leads to the one before");
blizzard.Characters["dalaran/first"] = 4;
await Open("dalaran", "first");
Expire();
blizzard.Characters["dalaran/first"] = 5;
await Open("dalaran", "first");
await proxy.RecordCharacter(4, "Second", "dalaran", "us", flavor);
Check(list.Contains("first,dalaran,profile-us") && !HashOf((RedisKey)Names).ContainsKey("first,dalaran,profile-us"), "Also when the new owner was seen first");

//---- the renames from before ----
void Save(int id, string name, params (string Name, int Day)[] before)
{
    values["retail_identity-us-" + id] = RedisCompression.Pack(new CharacterIdentity
    {
        Id = id, Name = name, Realm = "dalaran",
        PreviousNames = before.Select(b => new PreviousCharacterName { Name = b.Name, Realm = "dalaran", ChangedAt = DateTimeOffset.UnixEpoch.AddDays(b.Day) }).ToList(),
    });
}
values.Clear();
hashes.Clear();
Save(10, "Now", ("Before", 1), ("Shared", 5));
Save(11, "Before");
Save(12, "Other", ("Shared", 9), ("Live", 2));
HashOf((RedisKey)Names)["live,dalaran,profile-us"] = 99;
await RenamedCharacters.Fill(redis, flavor);
var filed = HashOf((RedisKey)Names);
Check(filed.Count == 2 && (int)filed["shared,dalaran,profile-us"] == 12, "The last to have a name gets it, and a name in use isn't an old one");
Check((int)filed["live,dalaran,profile-us"] == 99, "What was recorded since stays");
var before = scans;
await RenamedCharacters.Fill(redis, flavor);
Check(scans == before, "It is only done once");

//---- the badges of the accounts named by hand ----
Check(SupporterService.NamedBadge(DeveloperCharacters.All[0].Id, "us") == AccountBadge.Developer, "Jax is a developer");
Check(SupporterService.NamedBadge(SupporterCharacters.All[0].Id, "us") == AccountBadge.Supporter && SupporterService.NamedBadge(DeveloperCharacters.All[0].Id, "eu") == AccountBadge.None, "The others are as they were");
Check(!SupporterCharacters.All.Intersect(DeveloperCharacters.All).Any(), "Nobody is both");
void File(string realm, string name, string key) => values[$"v6:{flavor.KeyPrefix()}AltKey/us/{realm}/{name}"] = key;
File("tichondrius", "jax", "one");
File("sargeras", "skide", "two");
File("dalaran", "jaxalt", "one");
File("dalaran", "skidealt", "two");
File("dalaran", "stranger", "three");
Check(await proxy.IsDeveloper("dalaran", "jaxalt", "us", flavor) && !await proxy.IsSupporter("dalaran", "jaxalt", "us", flavor), "An alt of Jax has the developer badge and not the supporter one");
Check(!await proxy.IsDeveloper("dalaran", "skidealt", "us", flavor) && await proxy.IsSupporter("dalaran", "skidealt", "us", flavor), "A supporter's alt has only theirs");
Check(!await proxy.IsDeveloper("dalaran", "stranger", "us", flavor) && !await proxy.IsSupporter("dalaran", "stranger", "us", flavor), "Anyone else has none");
Console.WriteLine($"{checks} checks passed");

public class BlizzardHandler : HttpMessageHandler
{
    //"realm/name" to id; anything else is a 404
    public Dictionary<string, int> Characters { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/token"))
        {
            return Task.FromResult(Json(HttpStatusCode.OK, "{\"access_token\":\"t\",\"token_type\":\"bearer\",\"expires_in\":86399}"));
        }
        var parts = path.Split('/');
        if (!Characters.TryGetValue(parts[^2] + "/" + parts[^1], out var id))
        {
            return Task.FromResult(Json(HttpStatusCode.NotFound, "{\"code\":404,\"type\":\"BLZWEBAPI00000404\",\"detail\":\"Not Found\"}"));
        }
        var name = parts[^1];
        if (name == "newname")
        {
            name = "Newname";
        }
        return Task.FromResult(Json(HttpStatusCode.OK, $"{{\"id\":{id},\"name\":\"{name}\",\"realm\":{{\"slug\":\"{parts[^2]}\"}}}}"));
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
