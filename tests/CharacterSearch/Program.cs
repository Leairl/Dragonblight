using System.Collections.Concurrent;
using System.Reflection;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

//The search box: which names a search finds and in what order, and when Blizzard is asked.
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

//---- the names ----
string Names(CharacterIndex index, string search, int limit = 100)
    => string.Join(" ", index.Find(search, limit).Select(m => m.Character.Name + "-" + m.Character.Realm));
var index = new CharacterIndex([
    "jaxon,dalaran,profile-us", "jax,moon-guard,profile-us", "jax,tichondrius,profile-us", "jaxa,dalaran,profile-us", "ajax,dalaran,profile-us",
    "wonderchìld,ravencrest,profile-eu", "ðreamx,area-52,profile-us", "jaxon,dalaran,profile-us", "bad,entry", "gone,sargeras,profile-nether",
    "twin,ravencrest,profile-us", "twin,ravencrest,profile-eu", "z,malganis,profile-us"], new Dictionary<string, int>());
Check(index.Count == 10, "A character listed twice counts once, and broken entries are left out");
Check(Names(index, "jax") == "jax-tichondrius jax-moon-guard jaxon-dalaran jaxa-dalaran", "The exact name comes first, then the ones looked up last");
Check(Names(index, "JAX") == Names(index, "jax") && Names(index, " jax ") == Names(index, "jax"), "Capitals and spaces around it don't matter");
Check(Names(index, "jax", 2) == "jax-tichondrius jax-moon-guard", "No more than were asked for");
Check(Names(index, "wonderchild") == "wonderchìld-ravencrest" && Names(index, "Wonderchìld") == "wonderchìld-ravencrest", "Accents don't matter on either side");
Check(Names(index, "dreamx") == "ðreamx-area-52", "Alt-code letters are found by the plain ones");
var letters = new CharacterIndex(["i\u0307x,kazzak,profile-eu", "σας,kazzak,profile-eu", "øre,kazzak,profile-eu"], new Dictionary<string, int>());
Check(letters.Find("İx", 9).Count == 1 && letters.Find("ix", 9).Count == 1 && CharacterIndex.PlainName("İX") == "ix", "The Turkish capital I is an i");
Check(letters.Find("ΣΑΣ", 9).Count == 1 && letters.Find("Σας", 9).Count == 1 && letters.Find("σασ", 9).Count == 1, "Both Greek letters for s are the same");
Check(letters.Find("ØRE", 9).Count == 1 && letters.Find("ore", 9).Count == 1, "Capital alt-code letters are found too");
Check(Names(index, "jax-") == "jax-tichondrius jax-moon-guard", "A dash ends the name");
Check(Names(index, "jax-moon-guard") == "jax-moon-guard" && Names(index, "jax-Moon Guard") == "jax-moon-guard" && Names(index, "jax-moong") == "jax-moon-guard", "A realm of two words is found however it is typed");
Check(Names(index, "z-Mal'Ganis") == "z-malganis" && Names(index, "ðreamx-area-52") == "ðreamx-area-52", "Realms with an apostrophe or a number are found");
Check(Names(index, "jaxo-dal") == "", "A name with a realm has to be the whole name");
Check(index.Find("twin", 9).Select(m => m.Character.Namespace).SequenceEqual(["profile-eu", "profile-us"]), "The same name on both regions is found twice");
Check(Names(index, "") == "" && Names(index, "-") == "" && Names(index, "-dalaran") == "" && Names(index, "nobody") == "", "Nothing typed, or no such name, finds nothing");
Check(index.Find("jaxon", 9)[0].IsExact && !index.Find("jaxo", 9)[0].IsExact, "It says which names are exact");
Check(Names(new CharacterIndex([], new Dictionary<string, int>()), "a") == "", "An empty list finds nothing");
var rated = new CharacterIndex(["jaxon,dalaran,profile-us", "jaxa,dalaran,profile-us", "jax,dalaran,profile-us", "jaxz,dalaran,profile-us", "jax,sargeras,profile-us", "jax,dalaran,profile-eu"],
    new Dictionary<string, int> { [CharacterIndex.Entry("Jaxon", "Dalaran", "profile-us")] = 2400, ["jaxa,dalaran,profile-us"] = 1800, ["jax,dalaran,profile-us"] = 1500 });
Check(string.Join(" ", rated.Find("jax", 9).Select(m => m.Character.Name + m.Character.Rating)) == "jax1500 jax0 jax0 jaxon2400 jaxa1800 jaxz0", "After the exact name the highest rated come first");
//the same names as a plain scan of the list
var random = new Random(7);
var many = Enumerable.Range(0, 5000).Select(_ => new string(Enumerable.Range(0, random.Next(2, 6)).Select(_ => "abcé"[random.Next(4)]).ToArray()) + ",realm-" + random.Next(3) + ",profile-us").Distinct().ToArray();
var manyIndex = new CharacterIndex(many, new Dictionary<string, int>());
foreach (var typed in new[] { "a", "ab", "abc", "e", "cce", "bbbbb", "d" })
{
    var scanned = many.Where(m => CharacterIndex.PlainName(m).StartsWith(typed)).Select(m => m.Split(',')[0] + m.Split(',')[1]).ToHashSet();
    Check(scanned.SetEquals(manyIndex.Find(typed, int.MaxValue).Select(m => m.Character.Name + m.Character.Realm)), "Finds everything a scan does for " + typed);
}

//---- the search ----
var list = new List<string>();
var listReads = 0;
var profileReads = 0;
var redisDown = false;
var ratingsDown = false;
var experience = new List<HashEntry>();
var oldNames = new List<string>();
var ladder = new RatedCharacterList(DateTimeOffset.UtcNow, []);
var profiles = new ConcurrentDictionary<string, RedisValue>();
var prefix = (string)typeof(IWarcraftRedisProxy).Assembly.GetType("WarcraftRedisProxy")!.GetMethod("VersionedKey")!.Invoke(null, [""])!;
var database = Stub.Create<IDatabase>((method, args) =>
{
    if (redisDown)
    {
        return Task.FromException<RedisValue[]>(new TimeoutException());
    }
    if (method.Name == "ListRangeAsync")
    {
        //every search reads the end of it
        if ((long)args[1]! < 0)
        {
            return Task.FromResult(list.TakeLast((int)-(long)args[1]!).Select(entry => (RedisValue)entry).ToArray());
        }
        Interlocked.Increment(ref listReads);
        return Task.FromResult(list.Select(entry => (RedisValue)entry).ToArray());
    }
    if (method.Name == "HashKeysAsync")
    {
        return Task.FromResult(oldNames.Select(name => (RedisValue)name).ToArray());
    }
    if (method.Name == "KeyExistsAsync")
    {
        return Task.FromResult(true);
    }
    if (method.Name == "HashGetAllAsync")
    {
        return Task.FromResult(experience.ToArray());
    }
    if (method.Name == "StringGetAsync" && args[0] is RedisKey rating)
    {
        if (ratingsDown)
        {
            return Task.FromException<RedisValue>(new TimeoutException());
        }
        if (rating.ToString().EndsWith("retail_GuildRatings-us"))
        {
            return Task.FromResult(RedisCompression.Pack(ladder));
        }
        return Task.FromResult(RedisValue.Null);
    }
    if (method.Name == "StringGetAsync" && args[0] is RedisKey[] keys)
    {
        Interlocked.Increment(ref profileReads);
        return Task.FromResult(keys.Select(k => profiles.GetValueOrDefault(k.ToString())).ToArray());
    }
    throw new NotSupportedException(method.Name);
});
var redis = Stub.Create<IConnectionMultiplexer>((_, _) => database);
var asked = new ConcurrentQueue<string>();
Func<string, (CharacterProfileSummary?, bool)> blizzard = name => (Profile(name, 1000 + name.Length), false);
var proxy = Stub.Create<IWarcraftRedisProxy>((method, args) =>
{
    if (method.Name != "FindCharSummary")
    {
        throw new NotSupportedException(method.Name);
    }
    asked.Enqueue((string)args[1]! + "-" + args[0] + "-" + args[2]);
    return Task.FromResult(blizzard((string)args[1]!));
});
CharacterProfileSummary Profile(string name, int id, int classId = 5, int specId = 256)
    => new() { Id = id, Name = name, CharacterClass = new PlayableClassReference { Id = classId }, ActiveSpec = new PlayableSpecializationReference { Id = specId } };
void Add(string name, int id, bool cached = true, int classId = 5, int specId = 256)
{
    list.Add(name + ",dalaran,profile-us");
    if (cached)
    {
        profiles[prefix + "GetCharacterdalaran" + name + "profile-us"] = RedisCompression.Pack(Profile(name, id, classId, specId));
    }
}
CharacterSearchService Service() => new(redis, new MemoryCache(new MemoryCacheOptions()), NullLogger<CharacterSearchService>.Instance);
async Task<string> Search(CharacterSearchService service, string typed, int? classId = null, int? specId = null)
    => string.Join(" ", (await service.Search(typed, classId, specId, GameFlavor.Retail, proxy)).Select(p => p.Name));

for (var i = 0; i < 15; i++)
{
    Add("ab" + (char)('a' + i), i + 1);
}
Add("abz", 90, cached: false);
var service = Service();
Check((await Search(service, "ab")).Split(' ').Length == 10 && asked.IsEmpty, "Enough cached characters, so Blizzard isn't asked");
Check(listReads == 1 && profileReads == 1, "One read of the list and one of the profiles");
Check((await Search(service, "ab")).StartsWith("abo abn abm") && listReads == 1, "The latest are first, and the list is kept");
Check(await Search(service, "abz") == "abz" && asked.Single() == "abz-dalaran-us", "One that isn't cached is asked about");
asked.Clear();
Add("ab", 91, cached: false);
service = Service();
Check((await Search(service, "ab")).StartsWith("ab abo") && asked.Single() == "ab-dalaran-us", "A name typed in full is asked about even with enough others");
asked.Clear();
Add("gone", 92, cached: false);
service = Service();
blizzard = _ => (null, true);
Check(await Search(service, "gone") == "" && await Search(service, "gone") == "" && asked.Count == 1, "Blizzard isn't asked again about a character it doesn't have");
asked.Clear();
blizzard = _ => (null, false);
service = Service();
Check(await Search(service, "gone") == "" && await Search(service, "gone") == "" && asked.Count == 2, "A failure is tried again");
blizzard = name => throw new HttpRequestException();
Check((await Search(service, "ab")).StartsWith("abo abn"), "One lookup that fails doesn't lose the others");
Add("mage", 93, classId: 8, specId: 64);
Add("magepriest", 94);
Add("mageshadow", 95, specId: 258);
Add("magetwin", 94);
service = Service();
Check(await Search(service, "mage", 5) == "magetwin mageshadow", "Only the class that was asked for, and the same character once");
Check(await Search(service, "mage", 5, 258) == "mageshadow" && await Search(service, "mage", 8) == "mage", "Only the spec that was asked for");
for (var i = 0; i < 200; i++)
{
    Add("many" + (char)('a' + i / 26) + (char)('a' + i % 26), 200 + i, cached: false);
}
asked.Clear();
blizzard = _ => (null, true);
service = Service();
await Search(service, "many");
Check(asked.Count == 10, "Ten calls at most");
await Search(service, "many", 5);
Check(asked.Count == 40, "Thirty with a class, without the ones known to be gone");
//---- rating and experience ----
RatedCharacter Rated(string name, params int[] ratings) => new()
{
    Id = 1, Name = name, RealmSlug = "dalaran", ClassName = "Priest", Person = name, SeenAt = DateTimeOffset.UtcNow,
    Ratings = ratings.Select(r => new GuildRating("3v3", "3v3", r, 1, 1)).ToList(),
};
ladder.Characters.AddRange([Rated("Abc", 1900, 2100), Rated("Abd", 2000), Rated("Abz", 3000)]);
experience.Add(new HashEntry("abb,dalaran,profile-us", 2600));
experience.Add(new HashEntry("abd,dalaran,profile-us", 1700));
asked.Clear();
blizzard = name => (Profile(name, 1000 + name.Length), false);
service = Service();
Check((await Search(service, "ab")).StartsWith("ab abz abb abc abd abo abn"), "The best rating or experience first, then the ones looked up last");
Check(string.Join(" ", asked) == "ab-dalaran-us abz-dalaran-us", "A rated character that isn't cached is asked about even with enough others");
ratingsDown = true;
Check((await Search(Service(), "ab")).StartsWith("ab abo abn"), "Without the ratings the search still works");
ratingsDown = false;
listReads = 0;
service = Service();
await Task.WhenAll(Enumerable.Range(0, 30).Select(_ => Search(service, "ab")));
Check(listReads == 1, "Searches at the same time share one read of the list");
Add("brandnew", 500);
Check(await Search(service, "brandn") == "brandnew" && listReads == 1, "One looked up a moment ago is there at once");
Add("abz", 90);
Check((await Search(service, "ab")).StartsWith("ab abz abb abc"), "and one that was known already keeps its place, once");
oldNames.AddRange(["abb,dalaran,profile-us", "brandnew,dalaran,profile-us"]);
service = Service();
Check((await Search(service, "ab")).StartsWith("ab abz abc abd") && await Search(service, "brandn") == "", "A name a character no longer has isn't");
oldNames.Clear();
redisDown = true;
service = Service();
var failed = false;
try
{
    await Search(service, "ab");
}
catch (TimeoutException)
{
    failed = true;
}
await Service().Warm();
redisDown = false;
Check(failed && (await Search(service, "ab")).StartsWith("ab abz"), "A list that couldn't be read is read again by the next search");
Console.WriteLine($"{checks} checks passed");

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
