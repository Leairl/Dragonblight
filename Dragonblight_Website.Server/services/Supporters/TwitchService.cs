using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArgentPonyWarcraftClient;
using Microsoft.Extensions.Caching.Memory;

//the site's own Twitch client (TwitchApi:clientId and clientSecret): its app token, shared by every request until it
//runs out, and looking up channels
public class TwitchService(IConfiguration configuration, IHttpClientFactory httpFactory, IMemoryCache cache)
{
    private const string TokenKey = "twitch-app-token";

    public string? ClientId => configuration["TwitchApi:clientId"];
    private string? ClientSecret => configuration["TwitchApi:clientSecret"];
    public bool Available => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);

    public async Task<string> AppToken()
    {
        if (cache.TryGetValue<string>(TokenKey, out var cached) && cached != null)
        {
            return cached;
        }
        var http = httpFactory.CreateClient("Twitch");
        using var response = await http.PostAsync("https://id.twitch.tv/oauth2/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = ClientId ?? "",
            ["client_secret"] = ClientSecret ?? "",
            ["grant_type"] = "client_credentials",
        }));
        response.EnsureSuccessStatusCode();
        var token = JsonSerializer.Deserialize<OAuthAccessToken>(await response.Content.ReadAsStringAsync());
        if (token == null || string.IsNullOrEmpty(token.AccessToken))
        {
            throw new HttpRequestException("Twitch gave no app token.");
        }
        //tokens last about two months; a new one is fetched daily, or as soon as Twitch refuses this one
        cache.Set(TokenKey, token.AccessToken, TimeSpan.FromSeconds(Math.Clamp(token.ExpiresIn - 60, 1, 86400)));
        return token.AccessToken;
    }

    //the next call fetches a new token
    public void ForgetToken()
    {
        cache.Remove(TokenKey);
    }

    public Task<TwitchChannel?> FindByLogin(string login)
    {
        return Find("login=" + Uri.EscapeDataString(login));
    }

    public Task<TwitchChannel?> FindById(string id)
    {
        return Find("id=" + Uri.EscapeDataString(id));
    }

    //null when Twitch has no such channel; throws when Twitch can't be asked
    private async Task<TwitchChannel?> Find(string query)
    {
        var http = httpFactory.CreateClient("Twitch");
        for (var attempt = 0; ; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.twitch.tv/helix/users?" + query);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await AppToken());
            request.Headers.Add("Client-Id", ClientId);
            using var response = await http.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                ForgetToken();
                continue;
            }
            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                //Twitch's answer to a name or id that can't be one
                return null;
            }
            response.EnsureSuccessStatusCode();
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            foreach (var user in doc.RootElement.GetProperty("data").EnumerateArray())
            {
                var id = user.GetProperty("id").GetString();
                var login = user.GetProperty("login").GetString();
                if (!string.IsNullOrEmpty(id) && !string.IsNullOrEmpty(login))
                {
                    return new TwitchChannel(id, login.ToLowerInvariant());
                }
            }
            return null;
        }
    }

    //the channel in a name, @name or twitch.tv link, in lower case; null when it can't be one
    public static string? NormalizeLogin(string? text)
    {
        var login = (text ?? "").Trim();
        var link = Regex.Match(login, @"\A(?:https?://)?(?:www\.|m\.)?twitch\.tv/([^/?#]+)", RegexOptions.IgnoreCase);
        if (link.Success)
        {
            login = link.Groups[1].Value;
        }
        if (login.StartsWith('@'))
        {
            login = login[1..];
        }
        login = login.ToLowerInvariant();
        if (!Regex.IsMatch(login, @"\A[a-z0-9_]{1,25}\z"))
        {
            return null;
        }
        return login;
    }
}

public record TwitchChannel(string Id, string Login);
