using System;
using System.Collections.Concurrent;
using System.Net.Http;
using System.Threading;
using System.Threading.RateLimiting;
using System.Threading.Tasks;

public class RateLimitedHttpClient : IDisposable
{
    //how many of a visitor's calls can wait, about 20 seconds' worth
    private const int MaxWaiting = 1800;
    //How many of those one visitor can have. Their other calls wait in a line of their own, so someone who asks for a
    //lot slows down only themselves. A profile with many alts needs a few hundred.
    private const int MaxPerVisitor = 45;
    private const int MaxInOwnLine = 900;

    //Blizzard counts the calls of an API key, and a client is made for every request the site gets, so every client
    //with the same key shares these
    private static readonly ConcurrentDictionary<(string ClientId, int PerSecond), Lazy<Limits>> SharedLimits = new();

    private static readonly AsyncLocal<bool> VisitorIsWaiting = new();
    private static readonly AsyncLocal<string> VisitorAsking = new();

    public readonly HttpClient httpClient;
    private readonly int _maxRequestsPerSecond;

    public RateLimitedHttpClient(HttpClient httpClient, int maxRequestsPerSecond = 90)
    {
        this.httpClient = httpClient;
        _maxRequestsPerSecond = maxRequestsPerSecond;
    }

    //Set for a request to the site. Calls made without it are background work, which can use only half of the limit,
    //so visitors never wait for a sync.
    public static bool ForVisitor
    {
        get { return VisitorIsWaiting.Value; }
        set { VisitorIsWaiting.Value = value; }
    }

    //whose request it is, or null when that isn't known
    public static string Visitor
    {
        get { return VisitorAsking.Value; }
        set { VisitorAsking.Value = value; }
    }

    private sealed class Limits(int perSecond)
    {
        //lines nobody waits in are forgotten by themselves
        public PartitionedRateLimiter<string> OwnLines { get; } = PartitionedRateLimiter.Create<string, string>(visitor =>
            RateLimitPartition.GetConcurrencyLimiter(visitor, _ => new ConcurrencyLimiterOptions
            {
                PermitLimit = MaxPerVisitor,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = MaxInOwnLine
            }));
        public RateLimiter Total { get; } = PerSecond(perSecond, MaxWaiting);
        public RateLimiter Background { get; } = PerSecond(Math.Max(perSecond / 2, 1), int.MaxValue);

        private static SlidingWindowRateLimiter PerSecond(int permits, int waiting) => new(new SlidingWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromSeconds(1),
            SegmentsPerWindow = 4,
            QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
            QueueLimit = waiting
        });
    }

    //false when too many calls are waiting already
    private async Task<bool> WaitForTurn(string clientId)
    {
        var limits = SharedLimits.GetOrAdd((clientId, _maxRequestsPerSecond), key => new Lazy<Limits>(() => new Limits(key.PerSecond))).Value;
        if (ForVisitor && Visitor != null)
        {
            using var place = await limits.OwnLines.AcquireAsync(Visitor, 1).ConfigureAwait(false);
            if (!place.IsAcquired)
            {
                return false;
            }
            using var lease = await limits.Total.AcquireAsync(1).ConfigureAwait(false);
            return lease.IsAcquired;
        }
        if (ForVisitor)
        {
            using var lease = await limits.Total.AcquireAsync(1).ConfigureAwait(false);
            return lease.IsAcquired;
        }
        using var share = await limits.Background.AcquireAsync(1).ConfigureAwait(false);
        while (true)
        {
            using var lease = await limits.Total.AcquireAsync(1).ConfigureAwait(false);
            if (lease.IsAcquired)
            {
                return true;
            }
            //nobody is waiting for background work, so it tries again instead of failing
            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string clientId = "")
    {
        if (!await WaitForTurn(clientId).ConfigureAwait(false))
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests);
        }

        try
        {
            return await httpClient.SendAsync(request);
        }
        catch (HttpRequestException exception)
        {
            return new HttpResponseMessage(exception.StatusCode.HasValue ? exception.StatusCode.Value : System.Net.HttpStatusCode.InternalServerError);
            // ignore exceptions for now
        }
        catch (Exception)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError);
        }
    }
        //produces a get request of data to blizzard while sending requests from sendAsync (up to maxRequests per window)
        public async Task<HttpResponseMessage> GetAsync(string requestUri)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        return await SendAsync(request);
    }

    //produces a post request of data to blizzard while sending requests from sendAsync (up to maxRequests per window)
    public async Task<HttpResponseMessage> PostAsync(string requestUri, HttpContent content)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, requestUri) { Content = content };
        return await SendAsync(request);
    }

    //the limits are shared, so they outlive the client
    public void Dispose()
    {
    }
}
