using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;

[ApiController]
[Route("api/news")]
public class NewsController(IHttpClientFactory clients, IMemoryCache cache, ILogger<NewsController> logger) : ControllerBase
{
    public record NewsItem(string Id, string Title, string Url, string Image, string Category, string Excerpt, string CreatedAt);

    private const int MaxItems = 12;
    // one full row of cards on the home page
    private const int MinItems = 3;
    private static readonly XNamespace Media = "http://search.yahoo.com/mrss/";

    private static string FeedFor(GameFlavor flavor)
    {
        if (flavor == GameFlavor.MistsClassic) return "classic";
        // Wowhead has no Forever feed; the full feed is the only one that carries its Forever category
        if (flavor == GameFlavor.Forever) return "all";
        return "retail";
    }

    // An https address on one of the given sites (or a subdomain), or empty
    private static string SafeUrl(string? value, params string[] sites)
    {
        if (!Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var url)) return "";
        if (url.Scheme != Uri.UriSchemeHttps || !url.IsDefaultPort || url.UserInfo != "") return "";
        if (!sites.Any(site => url.Host == site || url.Host.EndsWith("." + site))) return "";
        return url.AbsoluteUri;
    }

    // The feed's summary as plain text, without its "Continue reading" link
    private static string Excerpt(string? html)
    {
        var text = Regex.Replace(html ?? "", @"<a\b[^>]*>.*?</a>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        text = WebUtility.HtmlDecode(Regex.Replace(text, "<[^>]*>", " "));
        text = Regex.Replace(text, @"\s+", " ").Trim();
        if (text.Length > 300) text = text[..300].TrimEnd() + "…";
        return text;
    }

    // Every usable item in the feed, newest first. Only the feed's own one-line summary is used, never the article body.
    private static List<NewsItem> Parse(Stream xml)
    {
        using var reader = XmlReader.Create(xml, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        var found = new List<(DateTimeOffset Date, NewsItem Item)>();
        foreach (var item in XDocument.Load(reader).Descendants("item"))
        {
            var title = (item.Element("title")?.Value ?? "").Trim();
            var url = SafeUrl(item.Element("link")?.Value, "wowhead.com");
            if (title == "" || url == "") continue;
            if (!DateTimeOffset.TryParse(item.Element("pubDate")?.Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
            var id = url;
            var number = Regex.Match(url, @"news=(\d+)");
            if (number.Success) id = number.Groups[1].Value;
            var image = item.Elements(Media + "content").Select(m => SafeUrl(m.Attribute("url")?.Value, "zamimg.com", "wowhead.com")).FirstOrDefault(u => u != "") ?? "";
            var category = (item.Element("category")?.Value ?? "").Trim();
            // paid posts aren't news
            if (category.Equals("Sponsored", StringComparison.OrdinalIgnoreCase)) continue;
            found.Add((date, new NewsItem(id, title, url, image, category, Excerpt(item.Element("description")?.Value), date.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))));
        }
        return found.OrderByDescending(f => f.Date).Select(f => f.Item).DistinctBy(i => i.Id).ToList();
    }

    // Live and PTR are Wowhead's categories for the retail game
    private static bool IsRetailOnly(NewsItem item) => item.Category is "Live" or "PTR";

    private static bool Matches(NewsItem item, GameFlavor flavor)
    {
        if (flavor == GameFlavor.Retail) return true;
        var text = item.Category + " " + item.Title;
        if (flavor == GameFlavor.Forever)
        {
            if (item.Title.Contains("WoW: Forever", StringComparison.OrdinalIgnoreCase)) return true;
            // "forever" in a retail headline is just the word
            return !IsRetailOnly(item) && Regex.IsMatch(text, @"\bForever\b", RegexOptions.IgnoreCase);
        }
        // naming MoP wins, so news about several versions still counts
        if (Regex.IsMatch(text, @"\b(Mists of Pandaria|Mists Classic|MoP)\b", RegexOptions.IgnoreCase)) return true;
        return !IsRetailOnly(item) && !Regex.IsMatch(text,
            @"\b(Forever|Season of Discovery|SoD|Hardcore|Classic Era|Vanilla|Burning Crusade|TBC|Wrath|WotLK|Cataclysm|Titan Reforged)\b", RegexOptions.IgnoreCase);
    }

    // The flavor's own news; when there's less than a row of it, the newest general items fill the row
    private static List<NewsItem> Pick(List<NewsItem> items, GameFlavor flavor)
    {
        var picked = items.Where(i => Matches(i, flavor)).Take(MaxItems).ToList();
        if (picked.Count < MinItems)
        {
            var filler = items.Except(picked).OrderBy(IsRetailOnly).Take(MinItems - picked.Count);
            picked.AddRange(filler);
        }
        return items.Where(picked.Contains).ToList();
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        var flavor = HttpContext.GetGameFlavor();
        var feed = FeedFor(flavor);
        var key = $"news:{feed}";
        var lastGoodKey = $"news:last-good:{feed}";
        if (cache.TryGetValue<List<NewsItem>>(key, out var cached) && cached != null) return Ok(cached);
        try
        {
            using var response = await clients.CreateClient("WowheadNews").GetAsync($"https://www.wowhead.com/news/rss/{feed}");
            response.EnsureSuccessStatusCode();
            using var xml = await response.Content.ReadAsStreamAsync();
            var news = Pick(Parse(xml), flavor);
            if (news.Count == 0) throw new InvalidDataException("The feed had no usable items.");
            cache.Set(key, news, TimeSpan.FromMinutes(10));
            cache.Set(lastGoodKey, news, new MemoryCacheEntryOptions { Priority = CacheItemPriority.NeverRemove });
            return Ok(news);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or XmlException or IOException or InvalidDataException)
        {
            logger.LogWarning(ex, "Wowhead news unavailable for {Feed}", feed);
            if (cache.TryGetValue<List<NewsItem>>(lastGoodKey, out var lastGood) && lastGood != null)
            {
                // wait a minute before trying Wowhead again
                cache.Set(key, lastGood, TimeSpan.FromMinutes(1));
                return Ok(lastGood);
            }
            return Problem("Wowhead’s news is temporarily unavailable. Please try again shortly.", statusCode: 502);
        }
    }
}
