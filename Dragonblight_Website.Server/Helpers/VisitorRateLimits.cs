using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Dragonblight_Website.Server.Helpers;

//How many requests one visitor can make. A household, an office or a phone network can share one address, so the limits
//are far above what a page needs: opening a profile takes about 20, and hovering a ladder's rows at most 6 a second.
public static class VisitorRateLimits
{
    private const string PatreonWebhook = "/api/Supporter/PatreonWebhook";

    private static readonly TokenBucketRateLimiterOptions Everything = Bucket(1200, 30);
    //asking how far along a sim is counts too, every two seconds
    private static readonly TokenBucketRateLimiterOptions Simulations = Bucket(120, 5);
    //each one makes the whole profile come from Blizzard again
    private static readonly TokenBucketRateLimiterOptions Refreshes = new()
    {
        TokenLimit = 20,
        TokensPerPeriod = 1,
        ReplenishmentPeriod = TimeSpan.FromSeconds(6),
        QueueLimit = 0
    };

    private static TokenBucketRateLimiterOptions Bucket(int most, int perSecond) => new()
    {
        TokenLimit = most,
        TokensPerPeriod = perSecond,
        ReplenishmentPeriod = TimeSpan.FromSeconds(1),
        QueueLimit = 0
    };

    public static IServiceCollection AddVisitorRateLimits(this IServiceCollection services)
        => services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.CreateChained(
                PartitionedRateLimiter.Create<HttpContext, string>(context => Partition(context, IsLimited(context.Request.Path), Everything)),
                PartitionedRateLimiter.Create<HttpContext, string>(context => Partition(context, IsSimulation(context.Request.Path), Simulations)),
                PartitionedRateLimiter.Create<HttpContext, string>(context => Partition(context, IsRefresh(context.Request.Path), Refreshes)));
            options.OnRejected = async (context, stop) =>
            {
                var wait = 1;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    wait = Math.Max((int)Math.Ceiling(retryAfter.TotalSeconds), 1);
                }
                context.HttpContext.Response.Headers.RetryAfter = wait.ToString(CultureInfo.InvariantCulture);
                await context.HttpContext.Response.WriteAsync("Too many requests. Try again in a moment.", stop);
            };
        });

    //Also marks the request's calls to Blizzard as a visitor's, which go ahead of background work
    public static void UseVisitorRateLimits(this WebApplication app)
    {
        app.UseRateLimiter();
        app.Use(async (context, next) =>
        {
            RateLimitedHttpClient.ForVisitor = true;
            RateLimitedHttpClient.Visitor = Visitor(context);
            await next();
        });
    }

    private static bool IsLimited(PathString path)
        => path.StartsWithSegments("/api") && !path.StartsWithSegments(PatreonWebhook);

    private static bool IsSimulation(PathString path) => path.StartsWithSegments("/api/Simulation");

    private static bool IsRefresh(PathString path)
        => path.StartsWithSegments("/api/Profile/RefreshCharacter") || path.StartsWithSegments("/api/ForeverCharacter/RefreshCharacter");

    private static RateLimitPartition<string> Partition(HttpContext context, bool limited, TokenBucketRateLimiterOptions options)
    {
        var visitor = Visitor(context);
        if (!limited || visitor == null)
        {
            return RateLimitPartition.GetNoLimiter("");
        }
        return RateLimitPartition.GetTokenBucketLimiter(visitor, _ => options);
    }

    //null when the address isn't a visitor's own, but this machine's or a proxy's next to it: everyone would share one limit
    public static string? Visitor(HttpContext context)
    {
        var address = VisitorAddress.From(context.Request.Headers, context.Connection.RemoteIpAddress);
        if (address == null || IsLocal(address))
        {
            return null;
        }
        return VisitorAddress.Network(address);
    }

    private static bool IsLocal(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        if (IPAddress.IsLoopback(address))
        {
            return true;
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6UniqueLocal || address.IsIPv6LinkLocal;
        }
        var bytes = address.GetAddressBytes();
        return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) || (bytes[0] == 192 && bytes[1] == 168);
    }
}
