using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using SkiaSharp;

//Blizzard's pictures of whole characters are PNGs of up to 850 KB. This passes them on as WebP of the same width and
//height, about a tenth of the size. Cloudflare and the browser keep them too, so few requests get this far.
public sealed partial class CharacterPictures(IHttpClientFactory clients, ILogger<CharacterPictures> logger) : IDisposable
{
    public const string ClientName = "CharacterPictures";
    private const string Root = "https://render.worldofwarcraft.com/";
    private const int MaxPathLength = 120;
    private const int MaxFileSize = 4 * 1024 * 1024;
    private const int MaxSide = 2400;
    private const int Quality = 90;
    //a character's new picture replaces the old one at the same address
    public static readonly TimeSpan Fresh = TimeSpan.FromMinutes(10);

    public sealed record Picture(byte[] Bytes, string? Tag, DateTimeOffset Checked);

    private readonly MemoryCache _kept = new(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });
    //one visitor asking for many pictures can't keep the others waiting: past these limits a picture isn't found here, and
    //the page shows Blizzard's own
    private const int MaxLoading = 40;
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(2);
    private readonly SemaphoreSlim _downloads = new(8);
    //an open picture takes about 8 MB and a processor core, on a server with little of both
    private readonly SemaphoreSlim _conversions = new(1);
    //requests for a picture that is on its way wait for it
    private readonly ConcurrentDictionary<string, Lazy<Task<Picture?>>> _loading = new();

    //"us/character/daggerspine/206/160660174-main-raw", and "forever-us/character/6934/46/1669934-main-raw" without a realm
    [GeneratedRegex(@"\A(?:classic-|forever-)?(?:us|eu|kr|tw)/character/(?:[a-z0-9-]{1,40}/)?[0-9]{1,3}/[0-9]{1,12}-main-raw\z")]
    private static partial Regex PicturePath();

    //the picture's address at Blizzard, or null for anything that isn't a character's
    public static string? Address(string? path)
    {
        const string ending = ".webp";
        if (path == null || path.Length > MaxPathLength || !path.EndsWith(ending, StringComparison.Ordinal))
        {
            return null;
        }
        var name = path[..^ending.Length];
        if (!PicturePath().IsMatch(name))
        {
            return null;
        }
        return Root + name + ".png";
    }

    //starts on a picture that a page is about to ask for
    public void Prepare(string? address)
    {
        if (address == null || !address.StartsWith(Root, StringComparison.Ordinal) || !address.EndsWith(".png", StringComparison.Ordinal))
        {
            return;
        }
        var known = Address(address[Root.Length..^".png".Length] + ".webp");
        if (known != null)
        {
            _ = Get(known);
        }
    }

    //null when Blizzard has no such picture, or it can't be read
    public async Task<Picture?> Get(string address)
    {
        var kept = _kept.Get<Picture>(address);
        if (kept != null && DateTimeOffset.UtcNow - kept.Checked < Fresh)
        {
            return kept;
        }
        if (_loading.Count >= MaxLoading && !_loading.ContainsKey(address))
        {
            return kept;
        }
        var load = _loading.GetOrAdd(address, _ => new Lazy<Task<Picture?>>(() => Load(address, kept)));
        try
        {
            return await load.Value;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't get the picture {Address}.", address);
            return kept;
        }
        finally
        {
            _loading.TryRemove(new KeyValuePair<string, Lazy<Task<Picture?>>>(address, load));
        }
    }

    private async Task<Picture?> Load(string address, Picture? kept)
    {
        if (!await _downloads.WaitAsync(MaxWait))
        {
            return kept;
        }
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, address);
            if (kept?.Tag != null)
            {
                request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(kept.Tag));
            }
            using var response = await clients.CreateClient(ClientName).SendAsync(request);
            if (response.StatusCode == HttpStatusCode.NotModified && kept != null)
            {
                return Keep(address, kept with { Checked = DateTimeOffset.UtcNow });
            }
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound)
            {
                return null;
            }
            if (response.StatusCode != HttpStatusCode.OK)
            {
                return kept;
            }
            var png = await response.Content.ReadAsByteArrayAsync();
            if (!await _conversions.WaitAsync(MaxWait))
            {
                return kept;
            }
            byte[]? bytes;
            try
            {
                bytes = Convert(png);
            }
            finally
            {
                _conversions.Release();
            }
            if (bytes == null)
            {
                return null;
            }
            return Keep(address, new Picture(bytes, response.Headers.ETag?.ToString(), DateTimeOffset.UtcNow));
        }
        finally
        {
            _downloads.Release();
        }
    }

    private Picture Keep(string address, Picture picture)
        => _kept.Set(address, picture, new MemoryCacheEntryOptions { Size = picture.Bytes.Length, SlidingExpiration = TimeSpan.FromHours(6) });

    public static byte[]? Convert(byte[] png)
    {
        using var data = SKData.CreateCopy(png);
        using var codec = SKCodec.Create(data);
        //the size is in the file's first bytes, so a picture too large to open is never opened
        if (codec == null || codec.Info.Width > MaxSide || codec.Info.Height > MaxSide)
        {
            return null;
        }
        using var bitmap = SKBitmap.Decode(codec);
        using var webp = bitmap?.Encode(SKEncodedImageFormat.Webp, Quality);
        return webp?.ToArray();
    }

    public static void AddTo(IServiceCollection services)
    {
        services.AddHttpClient(ClientName, client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
                client.MaxResponseContentBufferSize = MaxFileSize;
            })
            .ConfigurePrimaryHttpMessageHandler(ModelViewerProxy.CreateHandler);
        services.AddSingleton<CharacterPictures>();
    }

    public void Dispose()
    {
        _kept.Dispose();
        _downloads.Dispose();
        _conversions.Dispose();
    }
}
