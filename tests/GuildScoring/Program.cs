using System.Reflection;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

//Guild scores and rankings: the rules, and building them out of cached ladders and profiles.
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
var nextId = 1;
var one = new GuildName("One", "one", "area-52", "Area 52", "HORDE");
var two = new GuildName("Two", "two", "illidan", "Illidan", "HORDE");
RatedCharacter Player(GuildName? guild, string? person, params (string Ladder, int Rating)[] ratings)
{
    var id = nextId++;
    return new RatedCharacter
    {
        Id = id,
        Name = "P" + id,
        RealmSlug = "area-52",
        ClassName = "Mage",
        Person = person ?? "id-" + id,
        Guild = guild,
        SeenAt = DateTimeOffset.UnixEpoch.AddDays(id),
        Ratings = GuildScoring.BestPerBracket(ratings.Select(r => new GuildRating(GuildScoring.BracketOf(r.Ladder), r.Ladder, r.Rating, 1, 1))),
    };
}

Check(GuildScoring.BracketOf("shuffle-rogue-subtlety") == "shuffle", "A spec ladder belongs to its bracket");
Check(GuildScoring.BracketOf("3v3") == "3v3", "A team ladder is its own bracket");
var best = GuildScoring.BestPerBracket([new("shuffle", "shuffle-overall", 2000, 1, 1), new("shuffle", "shuffle-mage-frost", 2000, 1, 1), new("shuffle", "shuffle-mage-fire", 1900, 1, 1)]);
Check(best.Count == 1 && best[0].Ladder == "shuffle-mage-frost", "The spec's own ladder is kept over the overall one");

var full = Enumerable.Range(0, 12).Select(i => Player(one, null, ("3v3", 2000 + i * 10))).ToList();
var ranked = GuildScoring.Rank(full);
Check(ranked[0].Score == 2065, "The score is the average of the best ten");
Check(ranked[0].Rated == 12, "Everyone rated is counted");
Check(ranked[0].Averages["3v3"] == 2100, "A bracket averages its best three");
Check(ranked[0].Best["3v3"].Count == 10, "A bracket shows ten players");
Check(GuildScoring.Rank([Player(one, null, ("3v3", 3000))])[0].Score == 300, "Empty places count as 0");
Check(GuildScoring.Rank([Player(one, null, ("2v2", 1800), ("3v3", 2400))])[0].Score == 240, "A player counts with their best bracket");

var alts = GuildScoring.Rank([Player(one, "a", ("3v3", 3000)), Player(one, "a", ("3v3", 2900), ("2v2", 2000)), Player(one, "b", ("3v3", 2000))]);
Check(alts[0].Rated == 2 && alts[0].Score == 500, "Alts are one person");
Check(alts[0].Best["3v3"].Count == 2 && !alts[0].Averages.ContainsKey("3v3"), "Two people are too few for an average");
Check(alts[0].Best["2v2"].Count == 1, "An alt's other bracket is still shown");

var order = GuildScoring.Rank([
    Player(one, null, ("3v3", 2500)), Player(one, null, ("3v3", 2500)),
    Player(two, null, ("2v2", 2000)), Player(two, null, ("2v2", 2000)), Player(two, null, ("2v2", 2000)),
    Player(null, null, ("3v3", 3500))]);
Check(order.Count == 2 && order[0].Guild.Key == "illidan/two", "Guilds are in score order, and players without a guild are left out");
Check(GuildScoring.RankBracket(order, "2v2").Count == 1 && GuildScoring.RankBracket(order, "3v3").Count == 0, "A bracket ranks the guilds with an average in it");
Check(GuildScoring.Rank([Player(one, null, ("3v3", 1)), Player(one with { Name = "Renamed" }, null, ("3v3", 1))])[0].Guild.Name == "Renamed", "The newest name is shown");

//---- building out of the cache ----
string VersionedKey(string key) => (string)typeof(IWarcraftRedisProxy).Assembly.GetType("WarcraftRedisProxy")!.GetMethod("VersionedKey")!.Invoke(null, [key])!;
var values = new Dictionary<string, RedisValue>();
var database = Stub.Create<IDatabase>((method, args) =>
{
    if (method.Name == "StringGetAsync" && args[0] is RedisKey[] keys)
    {
        return Task.FromResult(keys.Select(k => values.GetValueOrDefault(k.ToString())).ToArray());
    }
    if (method.Name == "KeyExistsAsync")
    {
        return Task.FromResult(values.ContainsKey(((RedisKey)args[0]!).ToString()));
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
var proxy = Stub.Create<IWarcraftRedisProxy>((method, args) =>
{
    if (method.Name == "GetProfileRegion")
    {
        return "profile-" + args[0];
    }
    if (method.Name == "GetRedisData")
    {
        return Task.FromResult(RedisCompression.Unpack<RatedCharacterList>(values.GetValueOrDefault((string)args[0]!)));
    }
    if (method.Name == "SaveToRedis")
    {
        values[(string)args[0]!] = RedisCompression.Pack((RatedCharacterList)args[1]!);
        return Task.CompletedTask;
    }
    throw new NotSupportedException(method.Name);
});
var service = new GuildRankingService(redis, new MemoryCache(new MemoryCacheOptions()), proxy, NobodyHidden.Scopes(), NullLogger<GuildRankingService>.Instance);

PvpLeaderboardEntry Entry(int id, string name, int rank, int rating) => new()
{
    Character = new Profile { Id = id, Name = name, Realm = new RealmReferenceWithoutName { Slug = "area-52" } },
    Rank = rank,
    Rating = rating,
    SeasonMatchStatistics = new SeasonMatchStatistics { Won = 3, Lost = 2, Played = 5 },
};
string ProfileKey(string name) => VersionedKey("GetCharacterarea-52" + name + "profile-us");
void Cache(string name, string? guild)
{
    GuildReference? reference = null;
    if (guild != null)
    {
        reference = new GuildReference
        {
            Key = new Self { Href = new Uri("https://us.api.blizzard.com/data/wow/guild/area-52/" + guild + "?namespace=profile-us") },
            Name = guild.ToUpperInvariant(),
            Realm = new RealmReference { Slug = "area-52", Name = "Area 52" },
        };
    }
    values[ProfileKey(name)] = RedisCompression.Pack(new CharacterProfileSummary { CharacterClass = new PlayableClassReference { Name = "Rogue" }, ActiveSpec = new PlayableSpecializationReference { Name = "Outlaw" }, Guild = reference });
}

Check(await service.Get("us", GameFlavor.Retail) == null, "There is no ranking before the first one is made");
Cache("ann", "die-w%C3%B6lfe");
Cache("bob", null);
values[VersionedKey(GameFlavor.Retail.KeyPrefix() + "AltKey/us/area-52/ann")] = "account-1";
var ladders = new Dictionary<string, PvpLeaderboard>
{
    ["3v3"] = new() { Entries = [Entry(1, "Ann", 1, 2700), Entry(2, "Bob", 2, 2600), Entry(3, "Unknown", 3, 2500)] },
    ["shuffle-rogue-subtlety"] = new() { Entries = [.. Enumerable.Range(1, 500).Select(i => Entry(1000 + i, "X" + i, i, 2000)), Entry(1, "Ann", 501, 2000)] },
};
await service.Build("us", GameFlavor.Retail, ladders);
var built = (await service.Get("us", GameFlavor.Retail))!;
Check(built.Characters.Count == 2, "A character without a cached profile is left out");
Check(built.Characters[1].Guild!.Slug == "die-wölfe" && built.Characters[1].Person == "account-1", "The guild's slug and the account are read");
Check(built.Characters[1].SpecName == "Outlaw", "The spec is read");
Check(built.Characters[1].Ratings.Count == 1, "Players past a spec ladder's top 500 are left out");
Check(built.Characters[2].Guild == null && built.Characters[2].Person == "id-2", "A player without a guild keeps their rating");
Check(built.Guilds.Count == 1 && built.Guilds[0].Score == 270, "The guild is ranked");
values.Remove(ProfileKey("ann"));
await service.Build("us", GameFlavor.Retail, ladders);
Check((await service.Get("us", GameFlavor.Retail))!.Guilds.Count == 1, "A guild is kept while the profile is out of the cache");
Cache("ann", null);
await service.Build("us", GameFlavor.Retail, ladders);
Check((await service.Get("us", GameFlavor.Retail))!.Guilds.Count == 0, "A player who left is taken out");

//---- characters hidden from alt lists ----
RatedCharacter Rated(int id, int rating, string person) => new()
    { Id = id, Name = "P" + id, RealmSlug = "area-52", ClassName = "Mage", Person = person, Guild = one, SeenAt = DateTimeOffset.UnixEpoch, Ratings = [new("3v3", "3v3", rating, 1, 1)] };
var accountOne = new[] { Rated(1, 2700, "account-1"), Rated(2, 2600, "account-1"), Rated(3, 2500, "account-1") };
string People(HiddenAlts? hidden) => string.Join(",", GuildScoring.Rank(GuildScoring.Apart(accountOne, hidden)).Single().Best["3v3"].Select(c => c.Id));
Check(People(new HiddenAlts([])) == "1", "An account is one person");
Check(People(new HiddenAlts([new(2, "area-52", "P2")])) == "1,2", "A hidden character is listed like a stranger");
Check(People(new HiddenAlts([new(1, "area-52", "P1")])) == "1,2", "A hidden main doesn't stand for its alts");
Check(People(null) == "1,2,3", "Nobody is anyone's alt while it isn't known who is hidden");
Check(accountOne.All(c => c.Person == "account-1"), "The saved characters aren't changed");
var noDatabase = new GuildRankingService(redis, new MemoryCache(new MemoryCacheOptions()), proxy, new ServiceCollection().BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<GuildRankingService>.Instance);
Check((await noDatabase.Get("us", GameFlavor.Retail))!.Characters.Values.All(c => c.Person == "id-" + c.Id), "Without the database the page still opens");

//---- a ladder that couldn't be read ----
Cache("ann", "one");
Cache("cat", "one");
var both = new Dictionary<string, PvpLeaderboard>
{
    ["2v2"] = new() { Entries = [Entry(1, "Ann", 1, 1800)] },
    ["3v3"] = new() { Entries = [Entry(1, "Ann", 1, 2700), Entry(7, "Cat", 2, 2500)] },
};
await service.Build("us", GameFlavor.Retail, both);
var only2v2 = new Dictionary<string, PvpLeaderboard> { ["2v2"] = new() { Entries = [Entry(1, "Ann", 1, 1900)] } };
await service.Build("us", GameFlavor.Retail, only2v2, ["3v3"]);
await service.Build("us", GameFlavor.Retail, only2v2, ["3v3"]);
var keptLadder = (await service.Get("us", GameFlavor.Retail))!;
Check(keptLadder.Characters[1].Ratings.Count == 2 && GuildScoring.RatingIn(keptLadder.Characters[1], "3v3")!.Rating == 2700, "A ladder that failed keeps its ratings from last time");
Check(GuildScoring.RatingIn(keptLadder.Characters[1], "2v2")!.Rating == 1900, "beside the new ones of the others");
Check(keptLadder.Characters[7].Name == "Cat" && keptLadder.Characters[7].Guild!.Slug == "one" && keptLadder.Guilds[0].Score == 520, "and players who are on no other ladder stay in their guild");
await service.Build("us", GameFlavor.Retail, new Dictionary<string, PvpLeaderboard>(), ["2v2", "3v3"]);
Check((await service.Get("us", GameFlavor.Retail))!.UpdatedAt == keptLadder.UpdatedAt, "Nothing is saved when every ladder failed");
await service.Build("us", GameFlavor.Retail, only2v2);
Check(!(await service.Get("us", GameFlavor.Retail))!.Characters.ContainsKey(7), "A ladder that is gone takes its ratings with it");

Console.WriteLine($"{checks} checks passed");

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
