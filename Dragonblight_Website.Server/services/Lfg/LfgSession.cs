using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

//the sign-in cookie. It carries the player's session version (LfgUser.SessionVersion) and only works while that is
//still their version, so raising it signs them out in every browser. Cookies from before there was a version don't have
//one and never work again.
public class LfgSession(LfgDbContext db, IMemoryCache cache, ILogger<LfgSession> logger)
{
    public const string VersionClaim = "lfg_session";
    //__Host-: browsers only take it over https from this very host, so no subdomain can set or read it
    public const string CookieName = "__Host-dragonblight_lfg";
    public const string OldCookieName = "dragonblight_lfg";
    //how long a version is trusted before the database is asked again
    private static readonly TimeSpan Remember = TimeSpan.FromSeconds(30);

    //public pages ask too when their visitor is signed in, so they don't wait for a database that hangs
    private static readonly TimeSpan LongestCheck = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryCheck = TimeSpan.FromSeconds(5);
    private const string UnavailableKey = "lfg-session-unavailable";

    public static void Configure(CookieAuthenticationOptions o)
    {
        o.Cookie.Name = CookieName;
        o.Cookie.HttpOnly = true;
        o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        o.Cookie.SameSite = SameSiteMode.Lax;
        //what the __Host- name asks for
        o.Cookie.Path = "/";
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        o.Events.OnValidatePrincipal = context => context.HttpContext.RequestServices.GetRequiredService<LfgSession>().Validate(context);
        //the API answers 401 instead of redirecting
        o.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = 401;
            return Task.CompletedTask;
        };
        o.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = 403;
            return Task.CompletedTask;
        };
    }

    private async Task Validate(CookieValidatePrincipalContext context)
    {
        try
        {
            if (context.Principal != null && await IsCurrent(context.Principal))
            {
                return;
            }
        }
        catch (Exception ex)
        {
            //can't tell without the database: signed out for this request, and the cookie stays
            cache.Set(UnavailableKey, true, RetryCheck);
            logger.LogWarning(ex, "Couldn't check an LFG session");
        }
        context.RejectPrincipal();
    }

    private async Task<bool> IsCurrent(ClaimsPrincipal principal)
    {
        var userId = LfgAccountService.UserId(principal);
        if (userId == null || !int.TryParse(principal.FindFirstValue(VersionClaim), out var version))
        {
            return false;
        }
        var key = Key(userId.Value);
        //versions only go up, so a newer one than remembered means what is remembered is old
        if (cache.TryGetValue<int?>(key, out var known) && known >= version)
        {
            return known == version;
        }
        if (cache.TryGetValue(UnavailableKey, out _))
        {
            return false;
        }
        using var stop = new CancellationTokenSource(LongestCheck);
        var current = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => (int?)u.SessionVersion).FirstOrDefaultAsync(stop.Token);
        cache.Set(key, current, Remember);
        return current == version;
    }

    //signs the player out in every browser
    public async Task SignOutEverywhere(long userId)
    {
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionVersion, u => u.SessionVersion + 1));
        cache.Remove(Key(userId));
        logger.LogInformation("LFG user {UserId} signed out everywhere", userId);
    }

    //the cookie by its earlier name does nothing any more
    public static void DropOldCookie(HttpContext context)
    {
        if (context.Request.Cookies.ContainsKey(OldCookieName))
        {
            context.Response.Cookies.Delete(OldCookieName, new CookieOptions { Path = "/", Secure = true });
        }
    }

    private static string Key(long userId)
    {
        return $"lfg-session:{userId}";
    }
}
