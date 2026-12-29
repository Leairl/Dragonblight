using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

//Patreon's API v2 (https://docs.patreon.com): connecting a player's Patreon account (OAuth, the "identity" scope only,
//which shows their membership of our campaign and no other), and reading who is an active patron. Settings are in the
//Patreon section: ClientId, ClientSecret and CampaignId turn it on, WebhookSecret turns the webhook on, and TierIds can
//limit it to some tiers (any paid tier counts without it).
public class PatreonService(IConfiguration configuration, IHttpClientFactory httpFactory, ILogger<PatreonService> logger)
{
    private const string Site = "https://www.patreon.com";

    private string ClientId => Setting("ClientId");
    private string ClientSecret => Setting("ClientSecret");
    private string CampaignId => Setting("CampaignId");
    private string WebhookSecret => Setting("WebhookSecret");

    public bool Available => ClientId != "" && ClientSecret != "" && CampaignId != "";
    public bool WebhookAvailable => WebhookSecret != "" && CampaignId != "";

    private string Setting(string key)
    {
        return (configuration.GetSection("Patreon")[key] ?? "").Trim();
    }

    //a list, or one value with commas (environment variables)
    private HashSet<string> TierIds()
    {
        var section = configuration.GetSection("Patreon:TierIds");
        var values = section.GetChildren().Select(c => c.Value ?? "").Append(section.Value ?? "");
        return values.SelectMany(v => v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).ToHashSet();
    }

    public string AuthorizeUrl(string state, string redirectUri)
    {
        return $"{Site}/oauth2/authorize?response_type=code&client_id={Uri.EscapeDataString(ClientId)}"
            + $"&redirect_uri={Uri.EscapeDataString(redirectUri)}&scope=identity&state={Uri.EscapeDataString(state)}";
    }

    public Task<PatreonTokens> Exchange(string code, string redirectUri)
    {
        return Token(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = redirectUri,
        });
    }

    public Task<PatreonTokens> Refresh(string refreshToken)
    {
        return Token(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
        });
    }

    private async Task<PatreonTokens> Token(Dictionary<string, string> form)
    {
        form["client_id"] = ClientId;
        form["client_secret"] = ClientSecret;
        var http = httpFactory.CreateClient("Patreon");
        using var response = await http.PostAsync($"{Site}/api/oauth2/token", new FormUrlEncodedContent(form));
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            //invalid_grant: the player removed the site on Patreon, or the token was already used. Anything else is
            //Patreon's or our setup's problem, not the player's.
            throw new PatreonException($"Patreon token request failed: {(int)response.StatusCode}", response.StatusCode, body.Contains("invalid_grant"));
        }
        using var doc = JsonDocument.Parse(body);
        var access = Text(doc.RootElement, "access_token");
        var refresh = Text(doc.RootElement, "refresh_token");
        if (access == null || refresh == null)
        {
            throw new PatreonException("Patreon gave no token", response.StatusCode, false);
        }
        return new PatreonTokens(access, refresh);
    }

    //who the token belongs to, whether they are an active patron, and their Twitch channel when Patreon has one
    public async Task<PatreonIdentity> Identity(string accessToken)
    {
        var url = $"{Site}/api/oauth2/v2/identity?include=" + Uri.EscapeDataString("memberships,memberships.campaign,memberships.currently_entitled_tiers")
            + "&" + Uri.EscapeDataString("fields[user]") + "=social_connections"
            + "&" + Uri.EscapeDataString("fields[member]") + "=" + Uri.EscapeDataString("patron_status,currently_entitled_amount_cents,next_charge_date");
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var http = httpFactory.CreateClient("Patreon");
        using var response = await http.SendAsync(request);
        if (!response.IsSuccessStatusCode)
        {
            throw new PatreonException($"Patreon identity failed: {(int)response.StatusCode}", response.StatusCode, false);
        }
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (Child(doc.RootElement, "data") is not { } user || Text(user, "id") is not { } id)
        {
            throw new PatreonException("Patreon didn't say who the player is", response.StatusCode, false);
        }
        var isPatron = false;
        DateTimeOffset? nextCharge = null;
        if (Child(doc.RootElement, "included") is { ValueKind: JsonValueKind.Array } included)
        {
            foreach (var member in included.EnumerateArray().Where(x => Text(x, "type") == "member" && IsOurs(x)))
            {
                isPatron = IsActive(member);
                nextCharge = NextCharge(member);
            }
        }
        return new PatreonIdentity(id, isPatron, nextCharge, Twitch(user));
    }

    //a webhook's body, as Patreon signed it: the hex HMAC-MD5 of the body with the webhook's secret
    public bool SignatureMatches(byte[] body, string? signature)
    {
        try
        {
            var expected = HMACMD5.HashData(Encoding.UTF8.GetBytes(WebhookSecret), body);
            return CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString((signature ?? "").Trim()));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    //what a webhook says about one patron; null when it isn't about a member of our campaign
    public PatreonMembership? ReadWebhook(string? trigger, byte[] body)
    {
        if (trigger == null || !trigger.StartsWith("members:", StringComparison.Ordinal))
        {
            return null;
        }
        using var doc = JsonDocument.Parse(body);
        if (Child(doc.RootElement, "data") is not { } member || Text(member, "type") != "member" || !IsOurs(member))
        {
            return null;
        }
        var userId = Related(member, "user");
        if (userId == null)
        {
            return null;
        }
        //a deleted member is out whatever its last state was. A deleted pledge is read like any other change: Patreon
        //keeps someone who paid for the rest of the month an active patron until it ends.
        return new PatreonMembership(userId, trigger != "members:delete" && IsActive(member), NextCharge(member));
    }

    private static DateTimeOffset? NextCharge(JsonElement member)
    {
        if (Child(member, "attributes") is { } attributes && DateTimeOffset.TryParse(Text(attributes, "next_charge_date"),
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var date))
        {
            return date;
        }
        return null;
    }

    private bool IsOurs(JsonElement member)
    {
        return Related(member, "campaign") == CampaignId;
    }

    private bool IsActive(JsonElement member)
    {
        if (Child(member, "attributes") is not { } attributes || Text(attributes, "patron_status") != "active_patron")
        {
            return false;
        }
        if (Child(attributes, "currently_entitled_amount_cents") is not { ValueKind: JsonValueKind.Number } amount || amount.GetDecimal() <= 0)
        {
            return false;
        }
        var tiers = TierIds();
        if (tiers.Count == 0)
        {
            return true;
        }
        if (Relationship(member, "currently_entitled_tiers") is not { ValueKind: JsonValueKind.Array } entitled)
        {
            return false;
        }
        return entitled.EnumerateArray().Any(t => Text(t, "id") is { } id && tiers.Contains(id));
    }

    //Patreon's docs call it the user's id on Twitch; it has also been an object with the id and the channel's address
    private static PatreonTwitch? Twitch(JsonElement user)
    {
        if (Child(user, "attributes") is not { } attributes || Child(attributes, "social_connections") is not { } connections
            || Child(connections, "twitch") is not { } twitch)
        {
            return null;
        }
        var id = Text(connections, "twitch");
        if (twitch.ValueKind == JsonValueKind.Object)
        {
            id = Text(twitch, "user_id");
            var login = TwitchService.NormalizeLogin(Text(twitch, "url"));
            if (login != null)
            {
                return new PatreonTwitch(null, login);
            }
        }
        if (string.IsNullOrEmpty(id) || !id.All(char.IsAsciiDigit))
        {
            return null;
        }
        return new PatreonTwitch(id, null);
    }

    //the refresh token is stored encrypted with a key made from the client secret, so the database alone can't use it
    public string Protect(string token)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(token);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(TokenKey(), 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    //null when it was stored with another client secret
    public string? Unprotect(string stored)
    {
        try
        {
            var bytes = Convert.FromBase64String(stored);
            var plain = new byte[bytes.Length - 28];
            using var aes = new AesGcm(TokenKey(), 16);
            aes.Decrypt(bytes.AsSpan(0, 12), bytes.AsSpan(28), bytes.AsSpan(12, 16), plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or OverflowException or ArgumentException)
        {
            logger.LogWarning("A stored Patreon token can't be read with this client secret");
            return null;
        }
    }

    private byte[] TokenKey()
    {
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(ClientSecret), 32, info: "patreon-refresh-token"u8.ToArray());
    }

    //JSON:API: the id of the one thing a resource is related to
    private static string? Related(JsonElement resource, string name)
    {
        if (Relationship(resource, name) is not { } data)
        {
            return null;
        }
        return Text(data, "id");
    }

    private static JsonElement? Relationship(JsonElement resource, string name)
    {
        if (Child(resource, "relationships") is not { } relationships || Child(relationships, name) is not { } relationship)
        {
            return null;
        }
        return Child(relationship, "data");
    }

    private static JsonElement? Child(JsonElement parent, string name)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var child) && child.ValueKind != JsonValueKind.Null)
        {
            return child;
        }
        return null;
    }

    private static string? Text(JsonElement parent, string name)
    {
        if (Child(parent, name) is not { } child || child.ValueKind is not (JsonValueKind.String or JsonValueKind.Number))
        {
            return null;
        }
        return child.ToString();
    }
}

public record PatreonTokens(string AccessToken, string RefreshToken);
public record PatreonIdentity(string UserId, bool IsPatron, DateTimeOffset? NextCharge, PatreonTwitch? Twitch);
public record PatreonMembership(string UserId, bool IsPatron, DateTimeOffset? NextCharge);
//the id or the login of the channel, whichever Patreon gave
public record PatreonTwitch(string? Id, string? Login);

//Refused: this player's token is no longer good, so asking again won't help
public class PatreonException(string message, HttpStatusCode status, bool refused) : Exception(message)
{
    public HttpStatusCode Status => status;
    public bool Refused => refused;
}
