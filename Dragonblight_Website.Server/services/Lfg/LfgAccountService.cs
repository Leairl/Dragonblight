using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

//signing in to LFG with Battle.net (OAuth 2, openid and wow.profile scopes): Battle.net says who the player is and
//their BattleTag, and the token lists the WoW characters on their account (LfgBlizzardService). The token is used
//during sign-in only and never stored. The site's own Battle.net API client is used, so its redirect URL
//({PublicUrl}/api/Lfg/BattleNetCallback) has to be registered at https://develop.battle.net/access/clients.
public class LfgAccountService(LfgDbContext db, LfgBlizzardService blizzard, IConfiguration configuration, IHostEnvironment environment,
    IHttpClientFactory httpFactory, IMemoryCache cache, ILogger<LfgAccountService> logger)
{
    public const string Scheme = CookieAuthenticationDefaults.AuthenticationScheme;
    public const string StateCookie = "lfg_state";
    private const string OAuth = "https://oauth.battle.net";

    //Lfg:ClientId and Lfg:ClientSecret name a Battle.net client of LFG's own, the one whose redirect URLs include
    //the callback; without them the site's BattlenetApi client is used
    private string ClientId => Setting("ClientId", "clientId");
    private string ClientSecret => Setting("ClientSecret", "clientSecret");

    private string Setting(string lfgKey, string battlenetKey)
    {
        var own = configuration.GetSection("Lfg")[lfgKey];
        if (!string.IsNullOrWhiteSpace(own))
        {
            return own;
        }
        return configuration.GetSection("BattlenetApi")[battlenetKey] ?? "";
    }

    //the site's address for links and Battle.net's redirect: Lfg:PublicUrl when set, else https://dragonblight.io,
    //or the Vite dev server on a local development run
    public const string DefaultPublicUrl = "https://dragonblight.io";

    public string SiteUrl()
    {
        var publicUrl = configuration.GetSection("Lfg")["PublicUrl"];
        if (string.IsNullOrWhiteSpace(publicUrl))
        {
            publicUrl = DefaultPublicUrl;
            if (environment.IsDevelopment())
            {
                publicUrl = "https://localhost:5173";
            }
        }
        return publicUrl.TrimEnd('/');
    }

    //where Battle.net sends the player back
    public string RedirectUri()
    {
        return SiteUrl() + "/api/Lfg/BattleNetCallback";
    }

    //the Battle.net sign-in page; the state comes back with the player and says where to return them to: the flavor,
    //and the page ("lfg" or "account")
    public string StartSignIn(GameFlavor flavor, string page, HttpResponse response)
    {
        if (string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(ClientSecret))
        {
            throw new LfgException("Battle.net sign-in isn't set up on this site yet.");
        }
        var state = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        cache.Set($"lfg-state:{state}", new SignInState(flavor, page), TimeSpan.FromMinutes(10));
        //the same browser has to come back with it, so someone else's sign-in link can't sign this browser in
        response.Cookies.Append(StateCookie, state, new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Lax,
            MaxAge = TimeSpan.FromMinutes(10),
            Path = "/api/Lfg",
        });
        return $"{OAuth}/authorize?response_type=code&client_id={Uri.EscapeDataString(ClientId)}"
            + $"&scope={Uri.EscapeDataString("openid wow.profile")}&state={Uri.EscapeDataString(state)}&redirect_uri={Uri.EscapeDataString(RedirectUri())}";
    }

    //Battle.net sent the player back: find out who they are, sign them in and bring in their characters. Returns the
    //flavor they started from, and a message when the characters couldn't be read.
    public async Task<(SignInState Return, string? Warning)> CompleteSignIn(HttpContext context, string state, string code)
    {
        var cookie = context.Request.Cookies[StateCookie];
        context.Response.Cookies.Delete(StateCookie, new CookieOptions { Path = "/api/Lfg" });
        if (cookie != state || !cache.TryGetValue<SignInState>($"lfg-state:{state}", out var started) || started == null)
        {
            throw new LfgException("That Battle.net sign-in expired or wasn't started here. Please try again.");
        }
        cache.Remove($"lfg-state:{state}");

        var token = await Token(code);
        var http = httpFactory.CreateClient("BattleNetLogin");
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{OAuth}/userinfo");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Battle.net userinfo failed: {Status}", (int)response.StatusCode);
            throw new LfgException("Battle.net didn't say who you are. Please try again.");
        }
        using var info = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var sub = info.RootElement.GetProperty("sub").ToString();
        if (!long.TryParse(sub, out var battleNetId))
        {
            throw new LfgException("Battle.net didn't say who you are. Please try again.");
        }
        var battleTag = "";
        if (info.RootElement.TryGetProperty("battletag", out var tag))
        {
            battleTag = tag.GetString() ?? "";
        }

        var user = await Upsert(battleNetId, battleTag);
        await SignIn(context, user);

        string? warning = null;
        try
        {
            if (!await blizzard.SyncAccount(user.Id, token))
            {
                warning = "You're signed in, but Battle.net didn't list your characters. Sign in again to retry.";
            }
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "LFG character import failed for user {UserId}", user.Id);
            warning = "You're signed in, but your characters couldn't be read from Battle.net. Sign in again to retry.";
        }
        return (started, warning);
    }

    private async Task<string> Token(string code)
    {
        var http = httpFactory.CreateClient("BattleNetLogin");
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{OAuth}/token")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = RedirectUri(),
            }),
        };
        var basic = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Battle.net token request failed: {Status}", (int)response.StatusCode);
            throw new LfgException("Battle.net sign-in didn't go through. Please try again.");
        }
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("access_token").GetString() ?? "";
    }

    public async Task<LfgUser> Upsert(long battleNetId, string battleTag)
    {
        var now = DateTimeOffset.UtcNow;
        var user = await db.Users.FirstOrDefaultAsync(u => u.BattleNetId == battleNetId);
        if (user == null)
        {
            user = new LfgUser { BattleNetId = battleNetId, CreatedAt = now };
            db.Users.Add(user);
        }
        //a BattleTag can change; keep the latest
        user.BattleTag = battleTag;
        user.LastSignInAt = now;
        user.LastActiveAt = now;
        await db.SaveChangesAsync();
        logger.LogInformation("LFG sign-in: user {UserId}", user.Id);
        return user;
    }

    public static async Task SignIn(HttpContext context, LfgUser user)
    {
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.BattleTag)],
            Scheme);
        await context.SignInAsync(Scheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }

    //the signed-in player's id, or null
    public static long? UserId(ClaimsPrincipal user)
    {
        var raw = user.FindFirstValue(ClaimTypes.NameIdentifier);
        if (long.TryParse(raw, out var id))
        {
            return id;
        }
        return null;
    }

    public Task<LfgUser?> Find(long id)
    {
        return db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
    }
}

//where a sign-in started: the game and the page ("lfg" or "account") to come back to
public record SignInState(GameFlavor Flavor, string Page);
