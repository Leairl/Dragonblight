using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

var checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }

const string Picture = "https://wow.zamimg.com/uploads/blog/images/1-a.png";
string Item(int id, string category, string title, int day = 1, string? link = null, string image = Picture) =>
    $"""<item><title>{title}</title><link>{link ?? $"https://www.wowhead.com/news={id}/slug"}</link><description>A &lt;b&gt;short&lt;/b&gt; summary&lt;br&gt;&lt;a href=&quot;https://www.wowhead.com&quot;&gt;Continue reading&lt;/a&gt;</description><content:encoded xmlns:content="http://purl.org/rss/1.0/modules/content/">SECRET BODY</content:encoded><category>{category}</category><pubDate>{new DateTime(2026, 12, day):ddd, dd MMM yyyy} 09:00:00 -0600</pubDate><guid isPermaLink="false">https://www.wowhead.com/news={id}</guid><media:content url="{image}" medium="image"/></item>""";
string Feed(params string[] items) => $"""<?xml version="1.0" encoding="UTF-8"?><rss xmlns:media="http://search.yahoo.com/mrss/" version="2.0"><channel><title>Wowhead News</title>{string.Join("", items)}</channel></rss>""";

NewsController Controller(FakeFactory factory, IMemoryCache cache, string flavor)
{
    var controller = new NewsController(factory, cache, NullLogger<NewsController>.Instance) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
    controller.HttpContext.Request.Headers[GameFlavorRequest.HeaderName] = flavor;
    return controller;
}
async Task<List<NewsController.NewsItem>?> Load(string xml, string flavor)
{
    using var cache = new MemoryCache(new MemoryCacheOptions());
    return (await Controller(new FakeFactory { Xml = xml }, cache, flavor).List() as OkObjectResult)?.Value as List<NewsController.NewsItem>;
}
string Ids(List<NewsController.NewsItem>? items) => string.Join(",", items!.Select(i => i.Id));

// Fields, order and limits
var retail = await Load(Feed(Item(1, "Live", "Old", 1), Item(2, "PTR", "Tuning &amp; Fixes", 3), Item(3, "WoW", "Middle", 2), Item(3, "WoW", "Middle", 2)), "retail");
Check(Ids(retail) == "2,3,1", "Items must be newest first without repeats");
Check(retail![0] == new NewsController.NewsItem("2", "Tuning & Fixes", "https://www.wowhead.com/news=2/slug", Picture, "PTR", "A short summary", "2026-12-03T15:00:00Z"), "Fields must be decoded, dates in UTC");
var json = JsonSerializer.Serialize(retail, JsonSerializerOptions.Web);
Check(json.Contains("\"createdAt\":\"2026-12-03T15:00:00Z\"") && !json.Contains("SECRET BODY"), "JSON must be camelCase without the article body");
Check((await Load(Feed(Enumerable.Range(1, 20).Select(i => Item(i, "Live", "News", i)).ToArray()), "retail"))!.Count == 12, "At most 12 items");

// Links and pictures
var links = await Load(Feed(
    Item(1, "Live", "Script", 1, "javascript:alert(1)"), Item(2, "Live", "Plain http", 1, "http://www.wowhead.com/news=2"),
    Item(3, "Live", "Lookalike", 1, "https://evilwowhead.com/news=3"), Item(4, "Live", "Suffix", 1, "https://wowhead.com.evil.example/news=4"),
    Item(5, "Live", "Other host picture", 5, null, "https://evil.example/a.png"), Item(6, "Live", "Http picture", 4, null, "http://wow.zamimg.com/a.png")), "retail");
Check(Ids(links) == "5,6", "Only https wowhead.com links are allowed");
Check(links!.All(i => i.Image == ""), "Unsafe pictures must be empty");

// Forever
var all = Feed(Item(1, "Forever", "Rogue DMT Nerfed", 9), Item(2, "PTR", "Tier Set Review", 8), Item(3, "WoW", "WoW: Forever Weekly", 7), Item(4, "Live", "Mount Gone Forever", 6), Item(5, "WoW", "Weekly Reset: Gold in Forever", 5));
Check(Ids(await Load(all, "forever")) == "1,3,5", "Forever takes its category and headlines naming it");
Check(Ids(await Load(Feed(Item(1, "PTR", "Tier Set", 9), Item(2, "WoW", "BlizzCon", 8), Item(3, "Forever", "Hotfix", 7), Item(4, "Blizzard", "Sale", 6)), "forever")) == "2,3,4", "A short Forever list fills up with general news before retail news");

// MoP Classic
var classic = Feed(Item(1, "WoW", "WoW: Forever Raids", 9), Item(2, "WoW", "Stats for WoW: Forever and MoP Classic", 8), Item(3, "WoW", "BlizzCon Returns", 7), Item(4, "Classic", "Season of Discovery Phase", 6), Item(5, "Classic", "Burning Crusade Classic Tuning", 5), Item(6, "Classic", "Mists of Pandaria Classic Hotfixes", 4));
Check(Ids(await Load(classic, "classic")) == "2,3,6", "MoP must skip Forever and other Classic versions");
Check(Ids(await Load(Feed(Item(1, "WoW", "WoW: Forever Raids", 9), Item(2, "WoW", "Forever Podcast", 8)), "classic")) == "1,2", "MoP must not be empty when nothing matches");

Check(Ids(await Load(Feed(Item(1, "Sponsored", "Chair Review", 9), Item(2, "Live", "Hotfixes", 8)), "retail")) == "2", "Paid posts must be left out");

// Caching and failures
using (var cache = new MemoryCache(new MemoryCacheOptions()))
{
    var factory = new FakeFactory { Xml = all };
    await Controller(factory, cache, "forever").List();
    await Controller(factory, cache, "forever").List();
    Check(factory.Paths.Count == 1 && factory.Paths[0] == "/news/rss/all", "Repeated requests must use the cache");
    await Controller(factory, cache, "retail").List();
    await Controller(factory, cache, "classic").List();
    Check(string.Join(",", factory.Paths.Skip(1)) == "/news/rss/retail,/news/rss/classic", "Each flavor has its own feed");
    cache.Remove("news:all");
    factory.Status = HttpStatusCode.ServiceUnavailable;
    var stale = await Controller(factory, cache, "forever").List() as OkObjectResult;
    Check(Ids(stale?.Value as List<NewsController.NewsItem>) == "1,3,5", "The last good copy must be served when Wowhead fails");
    var calls = factory.Paths.Count;
    await Controller(factory, cache, "forever").List();
    Check(factory.Paths.Count == calls, "A failure must not be retried at once");
}
async Task<bool> Fails(FakeFactory factory)
{
    using var cache = new MemoryCache(new MemoryCacheOptions());
    return (await Controller(factory, cache, "retail").List() as ObjectResult)?.StatusCode == 502;
}
Check(await Fails(new FakeFactory { Status = HttpStatusCode.Forbidden }), "No copy to serve must be a 502");
Check(await Fails(new FakeFactory { Xml = "<html><p>not a feed" }), "Broken XML must be a 502");
Check(await Fails(new FakeFactory { Xml = Feed() }), "An empty feed must be a 502");
Check(await Fails(new FakeFactory { Xml = "<!DOCTYPE rss [<!ENTITY x \"y\">]>" + Feed(Item(1, "Live", "News")).Replace("""<?xml version="1.0" encoding="UTF-8"?>""", "") }), "A feed with a DTD must be refused");
Console.WriteLine($"Passed {checks} news checks.");

// Optional: a folder with saved retail.xml, classic.xml and all.xml shows what each flavor picks
if (args.Length > 0)
{
    foreach (var (flavor, file) in new[] { ("retail", "retail.xml"), ("classic", "classic.xml"), ("forever", "all.xml") })
    {
        var items = await Load(File.ReadAllText(Path.Combine(args[0], file)), flavor);
        Console.WriteLine($"{flavor}: {items!.Count} items, {items.Count(i => i.Image != "")} with pictures");
        foreach (var item in items) Console.WriteLine($"  {item.CreatedAt} [{item.Category}] {item.Title}");
    }
}

class FakeFactory : IHttpClientFactory
{
    public string Xml { get; set; } = "";
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    public List<string> Paths { get; } = [];
    public HttpClient CreateClient(string name) => new(new Handler(this));
    class Handler(FakeFactory factory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            factory.Paths.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(factory.Status) { Content = new StringContent(factory.Xml) });
        }
    }
}
