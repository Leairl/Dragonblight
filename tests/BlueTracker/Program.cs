using System.Reflection;
using System.Text.Json;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

var categories = JsonSerializer.Deserialize<JsonElement>("""
{"categories":[{"id":1,"name":"Community","parent_category_id":null},{"id":2,"name":"General Discussion","parent_category_id":1},{"id":3,"name":"WoW Classic"},{"id":4,"name":"Mists of Pandaria Classic Discussion","parent_category_id":3},{"id":5,"name":"Season of Discovery","parent_category_id":3},{"id":6,"name":"WoW Classic Hardcore","parent_category_id":3},{"id":7,"name":"In Development"},{"id":8,"name":"Burning Crusade Classic PTR","parent_category_id":7},{"id":9,"name":"WoW: Forever"},{"id":10,"name":"WoW Forever Bug Report","parent_category_id":9},{"id":11,"name":"WoW: Forever Beta Discussion","parent_category_id":7}]}
""");
var map = categories.GetProperty("categories").EnumerateArray().ToDictionary(c => c.GetProperty("id").GetInt32());
var method = typeof(BlueTrackerController).GetMethod("Matches", BindingFlags.NonPublic | BindingFlags.Static)!;
var checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
bool InFlavor(int id, string title, GameFlavor flavor) => (bool)method.Invoke(null, [map, id, title, flavor])!;
bool Matches(int id, string title, bool classic) => InFlavor(id, title, classic ? GameFlavor.MistsClassic : GameFlavor.Retail);
Check(Matches(4, "Hotfixes", true), "MoP category must match Classic");
Check(!Matches(4, "Hotfixes", false), "MoP must not appear in Retail");
Check(!Matches(5, "Hotfixes", true), "Season of Discovery must not appear in MoP");
Check(!Matches(6, "Hotfixes", true), "Hardcore must not appear in MoP");
Check(!Matches(8, "PTR notes", false), "Classic PTR must not appear in Retail");
Check(Matches(2, "Mists of Pandaria Hotfixes", true), "MoP titles in shared categories must match");
Check(!Matches(2, "Mists of Pandaria Hotfixes", false), "Shared MoP titles must not appear in Retail");
Check(Matches(2, "Retail hotfixes", false), "Retail general discussion must match");
Check(!Matches(999, "Hotfixes", false), "Unknown categories must not default to Retail");
Check(!Matches(2, "WoW Classic Hardcore", false), "Classic titles in shared categories must not appear in Retail");
Check(InFlavor(10, "WoW: Forever Hotfixes - November 10", GameFlavor.Forever), "The Forever forum section must match Forever");
Check(InFlavor(11, "Beta feedback", GameFlavor.Forever), "The Forever beta board must match Forever");
Check(InFlavor(2, "The Adventure Begins in WoW: Forever", GameFlavor.Forever), "Site news naming Forever must match Forever");
Check(!InFlavor(2, "Retail hotfixes", GameFlavor.Forever), "Retail posts must not appear in Forever");
Check(!InFlavor(4, "Hotfixes", GameFlavor.Forever), "MoP posts must not appear in Forever");
Check(!Matches(10, "WoW: Forever Hotfixes", false) && !Matches(10, "WoW: Forever Hotfixes", true), "Forever posts must not appear in Retail or MoP");
using var cache = new MemoryCache(new MemoryCacheOptions());
var factory = new FakeFactory(categories.GetRawText());
var controller = new BlueTrackerController(factory, cache, new BlueTrackerCache(), NullLogger<BlueTrackerController>.Instance) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
var result = await controller.List("us") as OkObjectResult;
Check(result != null, "Tracker should return JSON");
Check(factory.Paths.Any(p => p.Contains("before_post_id=100")), "Tracker must use post-ID cursor");
Check((await controller.List("invalid")) is BadRequestObjectResult, "Reject unsupported regions");
Check((await controller.Post("us", 1)) is NotFoundResult, "Reject non-Blizzard authors");
Check((await controller.Post("us", 2)) is OkObjectResult, "Render a Blizzard post for the current flavor");
controller.HttpContext.Request.Headers[GameFlavorRequest.HeaderName] = "retail";
Check((await controller.Post("us", 2)) is NotFoundResult, "Reject post detail from the other flavor");
var avatar = typeof(BlueTrackerController).GetMethod("Avatar", BindingFlags.NonPublic | BindingFlags.Static)!;
string Avatar(string json) => (string)avatar.Invoke(null, [JsonSerializer.Deserialize<JsonElement>(json), "eu"])!;
Check(Avatar("""{"avatar_template":"/en/wow/user_avatar/x/{size}/1_2.png"}""") == "https://eu.forums.blizzard.com/en/wow/user_avatar/x/144/1_2.png", "Forum paths must become full picture URLs");
Check(Avatar("""{"avatar_template":"//cdn.example/{size}.png"}""") == "https://cdn.example/144.png", "Protocol-relative pictures must keep their host");
Check(Avatar("{}") == "" && Avatar("""{"avatar_template":"javascript:alert(1)"}""") == "", "Missing or unsafe pictures must be empty");
var count = factory.Paths.Count;
await controller.Post("us", 2);
Check(factory.Paths.Count == count, "Repeated requests must use cached upstream responses");

//Forever lists Blizzard's own threads, not Blizzard replies in threads players started
var foreverFactory = new FakeFactory(categories.GetRawText(), new()
{
    ["before_post_id"] = """{"posts":[]}""",
    ["/groups/blizzard-tracker/posts.json"] = """{"posts":[{"id":201,"category_id":10,"topic_title":"WoW: Forever Hotfixes","topic_id":30,"post_number":1,"created_at":"2026-11-10T00:00:00Z"},{"id":202,"category_id":10,"topic_title":"WoW: Forever Hotfixes","topic_id":30,"post_number":6,"created_at":"2026-11-11T00:00:00Z"},{"id":203,"category_id":10,"topic_title":"Gold at 60 for quests","topic_id":31,"post_number":165,"created_at":"2026-11-11T01:00:00Z"}]}""",
    ["/t/30.json"] = """{"title":"WoW: Forever Hotfixes","category_id":10,"post_stream":{"posts":[{"post_number":1,"primary_group_name":"community-manager"}]}}""",
    ["/t/31.json"] = """{"title":"Gold at 60 for quests","category_id":10,"post_stream":{"posts":[{"post_number":1,"primary_group_name":null}]}}""",
    ["/posts/203.json"] = """{"primary_group_name":"community-manager","name":"Kaivax","topic_id":31,"post_number":165,"cooked":"<p>Reply</p>"}""",
});
using var foreverCache = new MemoryCache(new MemoryCacheOptions());
var forever = new BlueTrackerController(foreverFactory, foreverCache, new BlueTrackerCache(), NullLogger<BlueTrackerController>.Instance) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
forever.HttpContext.Request.Headers[GameFlavorRequest.HeaderName] = "forever";
var listed = JsonSerializer.Serialize((await forever.List("us") as OkObjectResult)?.Value);
Check(listed.Contains("\"id\":201") && listed.Contains("\"id\":202"), "Forever must list Blizzard's threads and their updates");
Check(!listed.Contains("\"id\":203"), "Forever must not list Blizzard replies in threads players started");
Check((await forever.Post("us", 203)) is NotFoundResult, "A Blizzard reply in a player's thread must not open under Forever");
var calls = foreverFactory.Paths.Count(p => p.Contains("/t/30.json"));
await forever.List("us");
Check(foreverFactory.Paths.Count(p => p.Contains("/t/30.json")) == calls, "Who opened a thread must be cached");

//Any post number can be typed into the address; only the listing's are free to ask for
var guessFactory = new FakeFactory(categories.GetRawText(), new() { ["/posts/100.json"] = """{"primary_group_name":"community-manager","name":"Kaivax","topic_id":10,"post_number":1,"cooked":"<p>News</p>"}""", ["/posts/3"] = "", ["/posts/5"] = """{"primary_group_name":"users"}""" });
using var guessCache = new MemoryCache(new MemoryCacheOptions());
BlueTrackerController Visitor(BlueTrackerCache opened) => new(guessFactory, guessCache, opened, NullLogger<BlueTrackerController>.Instance) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
var guesser = Visitor(new BlueTrackerCache(new CallPace(TimeSpan.Zero, 20)));
guesser.HttpContext.Request.Headers[GameFlavorRequest.HeaderName] = "classic";
await guesser.List("us");
int Asked(string path) => guessFactory.Paths.Count(p => p.Contains(path));
Check(await guesser.Post("us", 300) is NotFoundResult && await guesser.Post("us", 300) is NotFoundResult && Asked("/posts/300.json") == 1, "A post that doesn't exist must be asked for once");
for (var id = 5000; id < 5100; id++) await guesser.Post("us", id);
Check(Asked("/posts/5") == 19, "Guessed posts must stop at the hour's share");
Check(await guesser.Post("us", 5099) is ObjectResult { StatusCode: 503 }, "The rest must be refused");
Check(await guesser.Post("us", 100) is OkObjectResult, "A listed post must still open");
Check(await guesser.Post("us", 5000) is NotFoundResult && Asked("/posts/5000.json") == 1, "A post already asked for must cost nothing");
guessFactory.Paths.Clear();
var crowded = new BlueTrackerCache();
await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Visitor(crowded).Post("us", 7)));
Check(Asked("/posts/7.json") == 1, "Visitors opening one post together must share a call");
var bounded = new BlueTrackerCache();
for (var i = 0; i < 100; i++) bounded.Keep("k" + i, default, 1_000_000);
Check(Enumerable.Range(0, 100).Count(i => bounded.TryGet("k" + i, out _)) <= 16, "Opened posts must not fill the memory");
Console.WriteLine($"Passed {checks} blue tracker checks.");

//responses: path fragment -> JSON, checked before the defaults below
class FakeFactory(string categories, Dictionary<string, string>? responses = null) : IHttpClientFactory
{
    public List<string> Paths { get; } = [];
    public HttpClient CreateClient(string name) => new(new Handler(categories, Paths, responses ?? []));
    class Handler(string categories, List<string> paths, Dictionary<string, string> responses) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.PathAndQuery; paths.Add(path);
            var custom = responses.FirstOrDefault(r => path.Contains(r.Key)).Value;
            await Task.Delay(5, token);
            if (custom == "") return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
            var json = custom != null ? custom : path.EndsWith("site.json") ? categories : path.Contains("/posts/2.json") ? """{"primary_group_name":"community-manager","name":"Blizzard Author","topic_id":10,"post_number":2,"cooked":"<p>Hotfix</p>"}""" : path.Contains("/t/10.json") ? """{"title":"MoP Hotfixes","category_id":4}""" : path.Contains("/posts/1.json") ? """{"primary_group_name":"users"}""" : path.Contains("before_post_id") ? """{"posts":[]}""" : """{"posts":[{"id":100,"category_id":4,"topic_title":"MoP news","topic_id":10,"post_number":1,"created_at":"2026-10-01T00:00:00Z"}]}""";
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(json) };
        }
    }
}
