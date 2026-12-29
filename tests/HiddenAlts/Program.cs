using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Controllers;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;

//Characters hidden from alt lists: nothing visitors are sent names them as an alt or lists their account, whatever name or
//spelling is asked for. No credentials, Blizzard requests or running Redis required. The endpoints also read the
//database, so they are only checked with HIDDEN_ALTS_DB set to the connection string of an empty Postgres database.
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception(message);
    }
    checks++;
}

CharacterIdentity Who(int id, string name, string realm = "dalaran") => new() { Id = id, Name = name, Realm = realm };
string Shown(IEnumerable<CharacterIdentity> alts) => string.Join(",", alts.Select(a => a.Name).Order());

//---- the filter ----
var hidden = new HiddenAlts([new(2, "dalaran", "Secret"), new(0, "malganis", "Éld")]);
Check(hidden.Contains(2, "area-52", "Renamed"), "A rename or transfer doesn't show a character again");
Check(!hidden.Contains(9, "dalaran", "Secret"), "Someone who takes the name isn't hidden");
Check(hidden.Contains(0, "Dalaran", " sEcret "), "Without an id the name counts, however it is typed");
Check(hidden.Contains(9, "Mal'Ganis", "E\u0301LD"), "A row without an id is matched by name");
Check(!hidden.Contains(9, "malganis", "eld"), "Without the accent it is another character");
Check(HiddenAlts.Key("area", "52-known") != HiddenAlts.Key("area-52", "known") && HiddenAlts.Key("a/b", "c") != HiddenAlts.Key("a", "b/c"), "Shifted letters are another character");
var account = new AltAccount(1, [Who(2, "Renamed"), Who(3, "Third")]);
Check(Shown(hidden.Visible(account, "dalaran", "main")) == "Third", "A hidden character isn't listed");
Check(hidden.Visible(new AltAccount(2, [Who(1, "Main"), Who(3, "Third")]), "dalaran", "renamed").Count == 0, "and lists nobody itself");
Check(hidden.Visible(account with { SelfId = 0 }, "dalaran", "whoever").Count == 0, "Nobody is listed when it can't be told which of them was asked for");
Check(hidden.Visible(new AltAccount(0, [Who(3, "Third")]), "dalaran", "whoever").Count == 1, "unless none of them is hidden");

//---- the cutoff popup ----
EstimateInsideEntry Inside(int id, string name, string accountKey, string main = "") => new() { CharacterId = id, Name = name, Realm = "dalaran", Account = accountKey, IsAlt = main != "", MainName = main, Rating = 3000 - id };
var inside = new List<EstimateInsideEntry> { Inside(2, "Secret", "one"), Inside(1, "Main", "one", "Secret"), Inside(3, "Third", "one", "Secret"), Inside(4, "Other", "two"), Inside(5, "Otheralt", "two", "Other") };
var detail = new EstimateDetail { Estimate = new EstimatedCutoff { Spots = 2, Inside = inside }, QualifiedAtCutoff = [Inside(1, "Main", "one"), Inside(2, "Secret", "one", "Main")] };
var popup = hidden.Visible(detail);
Check(popup.Estimate!.Inside.Select(e => e.MainName).SequenceEqual(["", "", "Main", "", "Other"]), "A hidden main isn't named, and its alts name the next one");
Check(popup.QualifiedAtCutoff.All(e => !e.IsAlt && e.MainName == ""), "A hidden alt doesn't name its main");
Check(popup.Estimate.Inside.Concat(popup.QualifiedAtCutoff).All(e => e.Account == "") && popup.Estimate.Spots == 2 && popup.Estimate.Inside[0].Rating == 2998, "No accounts are sent, and the rest stays");
Check(inside[1].MainName == "Secret" && inside[1].Account == "one" && hidden.Visible(detail).Estimate!.Inside[4].MainName == "Other", "The shared detail isn't changed");
Check(new HiddenAlts([]).Visible(detail).Estimate!.Inside.Select(e => e.MainName).SequenceEqual(inside.Select(e => e.MainName)), "With nobody hidden the popup is as it was");

//---- LFG ----
var row = new LfgCharacter { Id = 1, UserId = 7, HiddenFromAlts = true };
var xp = new ClassExperience([]);
Check(!LfgCharacterService.ToDto(row, xp).HiddenFromAlts && !LfgCharacterService.ToDto(row, xp, 8).HiddenFromAlts, "Others aren't told that a character is hidden");
Check(LfgCharacterService.ToDto(row, xp, 7).HiddenFromAlts, "Its owner is");
Check(!LfgPostingService.ToDto(new LfgPosting { UserId = 7 }, row, xp, "", null).Character.HiddenFromAlts, "The board isn't either");

//---- blocked Twitch channels ----
TwitchService Twitch(params string[] blocked) => new(new ConfigurationBuilder().AddInMemoryCollection(blocked.Select((b, i) => KeyValuePair.Create("Twitch:BlockedChannels:" + i, (string?)b))).Build(), null!, null!);
Check(!Twitch().IsBlocked("1", "someone"), "Nothing is blocked without the setting");
var twitch = Twitch("https://twitch.tv/Taken", "12345", "");
Check(twitch.IsBlocked("1", "taken") && twitch.IsBlocked("12345", "renamed") && !twitch.IsBlocked("1", "someone"), "A channel is blocked by name, link or id");

//---- the account lookups ----
var values = new Dictionary<string, RedisValue>();
var sets = new Dictionary<string, HashSet<string>>();
var hashes = new Dictionary<string, RedisValue>();
var database = Stub.Create<IDatabase>((method, args) =>
{
    string Key() => ((RedisKey)args[0]!).ToString();
    switch (method.Name)
    {
        case "StringGetAsync" when args[0] is RedisKey[] keys:
            return Task.FromResult(keys.Select(k => values.GetValueOrDefault(k.ToString())).ToArray());
        case "StringGetAsync":
            return Task.FromResult(values.GetValueOrDefault(Key()));
        case "StringSetAsync":
            values[Key()] = (RedisValue)args[1]!;
            return Task.FromResult(true);
        case "KeyExistsAsync":
            return Task.FromResult(values.ContainsKey(Key()));
        case "KeyDelete":
            return values.Remove(Key());
        case "KeyDeleteAsync":
            return Task.FromResult(values.Remove(Key()));
        case "SetAddAsync":
            sets.TryAdd(Key(), []);
            return Task.FromResult(sets[Key()].Add(args[1]!.ToString()!));
        case "SetContainsAsync":
            return Task.FromResult(sets.GetValueOrDefault(Key())?.Contains(args[1]!.ToString()!) ?? false);
        case "SetMembersAsync":
            return Task.FromResult((sets.GetValueOrDefault(Key()) ?? []).Select(m => (RedisValue)m).ToArray());
        case "HashGetAsync":
            return Task.FromResult(hashes.GetValueOrDefault(Key() + args[1]));
        case "HashSetAsync":
            hashes[Key() + args[1]] = (RedisValue)args[2]!;
            return Task.FromResult(true);
        case "HashDeleteAsync":
            return Task.FromResult(hashes.Remove(Key() + args[1]));
        case "ListRemoveAsync" or "ListRightPushAsync":
            return Task.FromResult(1L);
        default:
            throw new NotSupportedException(method.Name);
    }
});
var redis = Stub.Create<IConnectionMultiplexer>((method, _) => method.Name switch
{
    "GetDatabase" => database,
    _ => throw new NotSupportedException(method.Name),
});
var blizzard = new BlizzardHandler();
using var http = new HttpClient(blizzard);
using var limited = new RateLimitedHttpClient(http);
var memory = new MemoryCache(new MemoryCacheOptions());
var proxyType = typeof(IWarcraftRedisProxy).Assembly.GetType("WarcraftRedisProxy")!;
var logger = typeof(NullLogger<>).MakeGenericType(proxyType).GetField("Instance")!.GetValue(null);
var proxy = (IWarcraftRedisProxy)Activator.CreateInstance(proxyType, new WarcraftClient("test-id", "test-secret", limited), redis, memory, logger)!;
var retail = GameFlavor.Retail;

//account 100: main, secret and third; account 200 is somebody else's
blizzard.Characters["dalaran/main"] = (1, 100);
blizzard.Characters["dalaran/secret"] = (2, 100);
blizzard.Characters["area-52/third"] = (3, 100);
blizzard.Characters["dalaran/other"] = (4, 200);
async Task OpenAll(string region = "us")
{
    foreach (var name in blizzard.Characters.Keys.Select(k => k.Split('/')).ToList())
    {
        await proxy.FindCharSummary(name[0], name[1], region, retail);
        await proxy.GetCharacterAchievements(name[0], name[1], region, retail);
    }
}
await OpenAll();
var known = (await proxy.GetAltMembers("Dalaran", "MAIN", "us", retail, true))!;
Check(known.SelfId == 1 && Shown(known.Alts) == "secret,third", "An account's characters are found");
known = (await proxy.GetAltMembers("dalaran", "secret", "us", retail, false))!;
Check(known.SelfId == 2 && Shown(known.Alts) == "main,third", "and it is known who was asked for without asking Blizzard");
//the achievements cache runs realm and name together: these spell the same letters as dalaran/secret and area-52/third
foreach (var (realm, name) in new[] { ("dalar", "ansecret"), ("dalaranse", "cret"), ("area", "-52third"), ("area", "52-third") })
{
    foreach (var ask in new[] { false, true })
    {
        Check((await proxy.GetAltMembers(realm, name, "us", retail, ask))?.Alts.Count is null or 0, $"{realm}+{name} isn't a way around it");
    }
    Check((await proxy.GetAltIds(realm, name, "us", retail)).Count == 0, "nor for the badges");
}
Check((await proxy.GetAltMembers("dalaran", "secret", "us", retail, false))!.SelfId == 2, "and asking them changed nothing");
Check(await proxy.GetCharacterId("Dalaran", "Secret", "us", retail) == 2 && await proxy.GetCharacterId("dalaran", "nobody", "us", retail) == 0, "A character's id");
blizzard.Hidden.Add("dalaran/secret");
values.Remove(proxy.ExternalVersionedKey("GetCharacterdalaransecretprofile-us"));
Check(await proxy.GetCharacterId("dalaran", "secret", "us", retail) == 2, "is known from its account when Blizzard hides it");
blizzard.Hidden.Clear();

//---- the badges of the characters named by hand ----
var jax = DeveloperCharacters.All[0];
var skide = SupporterCharacters.All[0];
Check(jax.Id == 246783897 && skide.Id == 200963571, "The ids Blizzard gives Jax-Tichondrius and Skide-Sargeras");
blizzard.Characters["tichondrius/jax"] = (jax.Id, 300);
blizzard.Characters["dalaran/jaxalt"] = (31, 300);
await OpenAll();
Check(await proxy.IsDeveloper("tichondrius", "Jax", "us", retail) && await proxy.IsDeveloper("dalaran", "jaxalt", "us", retail), "Jax and his alts are a developer's");
Check(await proxy.IsDeveloperId(jax.Id, "us", retail) && await proxy.IsDeveloperId(31, "us", retail) && !await proxy.IsDeveloperId(4, "us", retail), "Also by id, for a hidden profile");
Check(!await proxy.IsDeveloper("dalaran", "other", "us", retail), "Nobody else is");
//Jax is renamed, and someone else takes the name
void Expire()
{
    memory.Compact(1);
    foreach (var key in values.Keys.Where(k => k.Contains("GetCharacter") || k.Contains("AltKey") || k.Contains("Missing")).ToList())
    {
        values.Remove(key);
    }
}
blizzard.Characters["tichondrius/newjax"] = (jax.Id, 300);
blizzard.Characters["tichondrius/jax"] = (50, 500);
blizzard.Characters["dalaran/thiefalt"] = (51, 500);
Expire();
Check(!await proxy.IsDeveloper("dalaran", "thiefalt", "us", retail), "Before the rename is seen, the new owner of the name gets nothing");
await OpenAll();
Check(!await proxy.IsDeveloper("tichondrius", "jax", "us", retail) && !await proxy.IsDeveloper("dalaran", "thiefalt", "us", retail), "nor after");
Check(await proxy.IsDeveloper("tichondrius", "newjax", "us", retail) && await proxy.IsDeveloper("dalaran", "jaxalt", "us", retail), "and Jax's account keeps the badge");

var connection = Environment.GetEnvironmentVariable("HIDDEN_ALTS_DB");
if (string.IsNullOrEmpty(connection))
{
    Console.WriteLine($"{checks} checks passed, the endpoints were skipped (HIDDEN_ALTS_DB isn't set)");
    return;
}

//---- the endpoints ----
LfgDbContext Db() => new(new DbContextOptionsBuilder<LfgDbContext>().UseNpgsql(connection).Options);
using var db = Db();
Check(await db.Database.EnsureCreatedAsync(), "The database must be empty");
db.Users.AddRange(new LfgUser { Id = 7, BattleNetId = 7 }, new LfgUser { Id = 8, BattleNetId = 8 }, new LfgUser { Id = 9, BattleNetId = 9 });
LfgCharacter Row(long user, long id, string name, bool isHidden = false, string realm = "dalaran") => new()
    { UserId = user, BlizzardId = id, Name = name, RealmSlug = realm, Region = "us", Game = retail, HiddenFromAlts = isHidden };
db.Characters.AddRange(Row(7, 1, "Main"), Row(7, 2, "Secret", true), Row(8, jax.Id, "Jax", false, "tichondrius"), Row(8, 31, "Jaxalt"));
await db.SaveChangesAsync();
db.ChangeTracker.Clear();
var characters = new LfgCharacterService(db);
var rankings = new GuildRankingService(redis, memory, proxy,
    new ServiceCollection().AddScoped(_ => new LfgCharacterService(Db())).BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), NullLogger<GuildRankingService>.Instance);
var lists = new AltListService(proxy, rankings, redis, memory, characters, null!, NullLogger<AltListService>.Instance);
IConfiguration settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Twitch:BlockedChannels:0"] = "squatted" }).Build();
SupporterService Supporters() => new(db, null!, null!, new TwitchService(settings, null!, memory), proxy, new MemoryCache(new MemoryCacheOptions()), NullLogger<SupporterService>.Instance);
var context = new ControllerContext { HttpContext = new DefaultHttpContext() };
context.HttpContext.Request.Headers[GameFlavorRequest.HeaderName] = "retail";
var ladder = new PvpLeaderboardController(NullLogger<PvpLeaderboardController>.Instance, proxy, redis) { ControllerContext = context };
var alts = new AltController(NullLogger<AltController>.Instance, proxy, characters, Supporters(), lists) { ControllerContext = context };
async Task<string> Hover(string realm, string name, string region = "us") => Shown(await ladder.GetLeaderboardAlts(name, realm, region, lists));
async Task<string> Profile(string realm, string name, string region = "us")
{
    var answer = (ObjectResult)(await alts.GetAlts(realm, name, region, false)).Result!;
    return string.Join(",", ((List<GetAltsResponse>)answer.Value!).Select(a => a.Name).Order());
}
Expire();
await OpenAll();
//another version's characters, which retail's own region would list without anyone hidden
await OpenAll("classic-us");
Check((await proxy.GetAltMembers("dalaran", "secret", "classic-us", retail, false))!.Alts.Count > 0, "Such a region is answered below the filter");
Check(await Hover("dalaran", "main") == "third" && await Profile("dalaran", "main") == "third", "Neither list names the hidden character");
foreach (var (realm, name, region) in new[] { ("dalaran", "secret", "us"), ("Dalaran", "SECRET", "US"), ("dalaran ", " secret", "us"), ("dalar", "ansecret", "us"), ("dalaran", "secret", "classic-us"), ("dalaran", "secret", "us ") })
{
    Check(await Hover(realm, name, region) == "" && await Profile(realm, name, region) == "", $"'{realm}' '{name}' '{region}' lists nobody");
}
Check(await Hover("area-52", "third") == "main", "The others still list each other");
//renamed and moved; the row keeps the old name until its owner signs in again, and somebody takes the name
blizzard.Characters.Remove("dalaran/secret");
blizzard.Characters["area-52/moved"] = (2, 100);
blizzard.Characters["dalaran/secret"] = (60, 600);
blizzard.Characters["dalaran/secretalt"] = (61, 600);
Expire();
await OpenAll();
Check(await Hover("area-52", "moved") == "" && await Profile("area-52", "moved") == "" && await Hover("dalaran", "main") == "third" && await Profile("dalaran", "main") == "third", "A rename doesn't un-hide");
Check(await Hover("dalaran", "secret") == "secretalt", "The name's new owner isn't hidden");

values[proxy.ExternalVersionedKey("retail_EstimateDetail-3v3-1-us")] = RedisCompression.Pack(detail);
var sent = JsonSerializer.Serialize(((OkObjectResult)(await ladder.GetEstimateDetail("us", "3v3", 1, lists)).Result!).Value);
Check(!sent.Contains("\"mainName\":\"Secret\"") && !sent.Contains("\"account\":\"one\"") && sent.Contains("\"mainName\":\"Other\""), "The popup neither names the hidden character nor sends accounts");

//---- a character that left its owner's account ----
await db.Characters.Where(c => c.BlizzardId == 2).ExecuteUpdateAsync(s => s.SetProperty(c => c.Active, false));
Check((await characters.HiddenFromAlts(retail, "us")).Contains(2, "x", "x"), "It stays hidden");
db.Characters.Add(Row(9, 2, "Secret"));
await db.SaveChangesAsync();
Check(!(await characters.HiddenFromAlts(retail, "us")).Contains(2, "x", "x"), "until another player has it, who decides");
await db.Characters.Where(c => c.BlizzardId == 2 && c.UserId == 9).ExecuteDeleteAsync();
await db.Characters.Where(c => c.BlizzardId == 2).ExecuteUpdateAsync(s => s.SetProperty(c => c.Active, true));
db.ChangeTracker.Clear();

//---- badges, hidden and not ----
async Task<AccountBadge> Badge(string realm, string name) => await Supporters().GetBadge(realm, name, "us", retail);
Check(await Badge("tichondrius", "newjax") == AccountBadge.Developer && await Badge("dalaran", "jaxalt") == AccountBadge.Developer, "Jax's account has its badge");
Check(await Badge("tichondrius", "jax") == AccountBadge.None && await Badge("dalaran", "thiefalt") == AccountBadge.None, "The new owner of the name has none");
await db.Characters.Where(c => c.BlizzardId == 31).ExecuteUpdateAsync(s => s.SetProperty(c => c.HiddenFromAlts, true));
Check(await Badge("dalaran", "jaxalt") == AccountBadge.None, "Hiding a character takes its badge");
await db.Characters.Where(c => c.BlizzardId == 31).ExecuteUpdateAsync(s => s.SetProperty(c => c.HiddenFromAlts, false));
//a profile hidden on Blizzard's side, still on the ladder
var ns = "dynamic-us";
values[proxy.ExternalVersionedKey("getLeaderboardsIndex" + ns)] = RedisCompression.Pack(new PvpLeaderboardsIndex { Leaderboards = [new PvpLeaderboardReference { Name = "3v3" }] });
values[proxy.ExternalVersionedKey("getLeaderboard3v3" + ns)] = RedisCompression.Pack(new PvpLeaderboard
    { Entries = [new PvpLeaderboardEntry { Character = new Profile { Id = 31, Name = "Jaxalt", Realm = new RealmReferenceWithoutName { Slug = "dalaran" } } }] });
var history = Stub.Create<IDbContextFactory<HistoryDbContext>>((_, _) => throw new InvalidOperationException("no history here"));
var stubbed = Stub.Create<IWarcraftRedisProxy>((method, callArgs) =>
{
    if (method.Name == "GetPvpLeaderSummaries")
    {
        return Task.FromResult(new List<PvpCharacterSummary?>());
    }
    return method.Invoke(proxy, callArgs);
});
var profiles = new HiddenProfileService(stubbed, rankings, new RatingHistoryService(history), characters, memory, NullLogger<HiddenProfileService>.Instance);
Check((await profiles.Find("dalaran", "jaxalt", "us", retail))!.IsDeveloper, "A hidden profile shows its badge");
await db.Characters.Where(c => c.BlizzardId == 31).ExecuteUpdateAsync(s => s.SetProperty(c => c.HiddenFromAlts, true));
Check(await profiles.Find("dalaran", "jaxalt", "us", retail) is { IsDeveloper: false }, "until its owner hides it from alt lists, at once");

//---- a channel taken away ----
db.Supporters.AddRange(new SupporterLink { UserId = 7, IsPatron = true, TwitchUserId = "70", TwitchLogin = "squatted" }, new SupporterLink { UserId = 9, IsPatron = true, TwitchUserId = "90", TwitchLogin = "own" });
await db.SaveChangesAsync();
db.ChangeTracker.Clear();
Check((await Supporters().TwitchIds()).SequenceEqual(["90"]), "A blocked channel isn't shown");
Check((await db.Supporters.AsNoTracking().SingleAsync(s => s.UserId == 7)) is { TwitchUserId: null, TwitchLogin: null, TwitchTyped: true }, "and is unlinked");
Console.WriteLine($"{checks} checks passed");

public class BlizzardHandler : HttpMessageHandler
{
    //"realm/name" to its id and account; anything else is a 404
    public Dictionary<string, (int Id, int Account)> Characters { get; } = [];
    public HashSet<string> Hidden { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/token"))
        {
            return Task.FromResult(Json(HttpStatusCode.OK, "{\"access_token\":\"t\",\"token_type\":\"bearer\",\"expires_in\":86399}"));
        }
        var parts = path.Split('/');
        var at = Array.IndexOf(parts, "character") + 1;
        var key = parts[at] + "/" + parts[at + 1];
        if (!Characters.TryGetValue(key, out var found) || Hidden.Contains(key))
        {
            return Task.FromResult(Json(HttpStatusCode.NotFound, "{\"code\":404,\"type\":\"BLZWEBAPI00000404\",\"detail\":\"Not Found\"}"));
        }
        var character = $"\"id\":{found.Id},\"name\":\"{parts[at + 1]}\",\"realm\":{{\"slug\":\"{parts[at]}\"}}";
        if (path.EndsWith("/achievements"))
        {
            return Task.FromResult(Json(HttpStatusCode.OK, $"{{\"character\":{{{character}}},\"achievements\":[{{\"id\":40142,\"completed_timestamp\":{1700000000000 + found.Account}}}]}}"));
        }
        return Task.FromResult(Json(HttpStatusCode.OK, "{" + character + "}"));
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
