using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;

namespace ArgentPonyWarcraftClient;

/// <inheritdoc />
public partial class WarcraftClient : IWarcraftClient
{
    private static readonly JsonSerializerOptions s_jsonSerializerOptions;
    // A client is made for every request the site gets, so tokens are shared between them by client ID and
    // region. Each one used to get its own, and calls started together each got one.
    private static readonly ConcurrentDictionary<string, Lazy<Task<SharedToken>>> s_tokens = new();

    private record SharedToken(string AccessToken, DateTimeOffset Expiration);

    /// <summary>
    /// A static constructor for the <see cref="WarcraftClient"/> class.
    /// </summary>
    static WarcraftClient()
    {
        s_jsonSerializerOptions = new JsonSerializerOptions();
        s_jsonSerializerOptions.Converters.Add(new EpochConverter());
        s_jsonSerializerOptions.Converters.Add(new MillisecondTimeSpanConverter());
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="WarcraftClient"/> class.
    /// </summary>
    /// <param name="clientId">The Blizzard OAuth client ID.</param>
    /// <param name="clientSecret">The Blizzard OAuth client secret.</param>
    /// <remarks>
    ///     Defaults the region to US and the locale to "en_US".
    /// </remarks>
    public WarcraftClient(string clientId, string clientSecret, RateLimitedHttpClient client) : this(clientId, clientSecret, Region.US, Locale.en_US, client)
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="WarcraftClient"/> class.
    /// </summary>
    /// <param name="clientId">The Blizzard OAuth client ID.</param>
    /// <param name="clientSecret">The Blizzard OAuth client secret.</param>
    /// <param name="region">Specifies the region that the API will retrieve its data from.</param>
    /// <param name="locale">
    ///     Specifies the language that the result will be in. Visit
    ///     https://develop.battle.net/documentation/world-of-warcraft/guides/localization to see a list of available locales.
    /// </param>
    /// <param name="client">The <see cref="HttpClient"/> that communicates with Blizzard.</param>
    public WarcraftClient(string clientId, string clientSecret, Region region, Locale locale, RateLimitedHttpClient client)
    {
        Client = client ?? throw new ArgumentNullException(nameof(client));
        ClientId = clientId ?? throw new ArgumentNullException(nameof(clientId));
        ClientSecret = clientSecret ?? throw new ArgumentNullException(nameof(clientSecret));

        if (!locale.IsSupportedInRegion(region))
        {
            throw new ArgumentException("The locale selected is not supported by the selected region.");
        }

        Region = region;
        Locale = locale;
    }

    /// <summary>
    /// The Blizzard OAuth client ID.
    /// </summary>
    internal string ClientId { get; }

    /// <summary>
    /// The Blizzard OAuth client secret.
    /// </summary>
    internal string ClientSecret { get; }

    /// <summary>
    /// The language that results will be in.
    /// </summary>
    internal Locale Locale { get; }

    /// <summary>
    /// The region the API will retrieve data from.
    /// </summary>
    internal Region Region { get; }

    /// <summary>
    /// The <see cref="HttpClient"/> instance handling requests.
    /// </summary>
    internal RateLimitedHttpClient Client { get; }

    /// <summary>
    ///     Retrieve an item of type <typeparamref name="T"/> from the Blizzard World of Warcraft Game Data or Profile API.
    /// </summary>
    /// <typeparam name="T">
    ///     The return type.
    /// </typeparam>
    /// <param name="requestUri">
    ///     The URI the request is sent to.
    /// </param>
    /// <returns>
    ///     The JSON response, deserialized to an object of type <typeparamref name="T"/>.
    /// </returns>
    private async Task<RequestResult<T>> GetAsync<T>(string requestUri)
    {
        return await GetAsync<T>(requestUri, await GetSharedTokenAsync(GetRegionFromUri(requestUri)).ConfigureAwait(false)).ConfigureAwait(false);
    }

    /// <summary>
    ///     Get the token shared by every client with this client ID. Acquires a new one if there is none or it's expired.
    /// </summary>
    private async Task<string> GetSharedTokenAsync(Region region)
    {
        string key = $"{ClientId}|{GetOAuthHost(region)}";
        while (true)
        {
            Lazy<Task<SharedToken>> shared = s_tokens.GetOrAdd(key, _ => new Lazy<Task<SharedToken>>(() => RequestTokenAsync(region)));
            try
            {
                SharedToken token = await shared.Value.ConfigureAwait(false);
                if (DateTimeOffset.UtcNow < token.Expiration)
                {
                    return token.AccessToken;
                }
            }
            catch
            {
                // The next call tries again.
                s_tokens.TryRemove(new KeyValuePair<string, Lazy<Task<SharedToken>>>(key, shared));
                throw;
            }
            s_tokens.TryRemove(new KeyValuePair<string, Lazy<Task<SharedToken>>>(key, shared));
        }
    }

    private async Task<SharedToken> RequestTokenAsync(Region region)
    {
        DateTimeOffset requested = DateTimeOffset.UtcNow;
        OAuthAccessToken token = await GetOAuthTokenAsync(region).ConfigureAwait(false);
        return new SharedToken(token.AccessToken, requested.AddSeconds(Math.Max(token.ExpiresIn - 30, 5)));
    }

    // Blizzard refused the token before it expired, so the next call gets a new one.
    private static void ForgetToken(string accessToken)
    {
        foreach (KeyValuePair<string, Lazy<Task<SharedToken>>> shared in s_tokens)
        {
            if (shared.Value.IsValueCreated && shared.Value.Value.IsCompletedSuccessfully && shared.Value.Value.Result.AccessToken == accessToken)
            {
                s_tokens.TryRemove(shared);
            }
        }
    }

    /// <summary>
    ///     Retrieve an item of type <typeparamref name="T"/> from the Blizzard World of Warcraft Game Data or Profile API.
    /// </summary>
    /// <typeparam name="T">
    ///     The return type.
    /// </typeparam>
    /// <param name="requestUri">
    ///     The URI the request is sent to.
    /// </param>
    /// <param name="accessToken">
    ///     The OAuth access token.
    /// </param>
    /// <returns>
    ///     The JSON response, deserialized to an object of type <typeparamref name="T"/>.
    /// </returns>
    private async Task<RequestResult<T>> GetAsync<T>(string requestUri, string accessToken)
    {
        // Add an authentication header with the token. (uses var httpclient from ratelimitedhttpclient)
        //new instance for each thread to maintain thread safety
        var request = new HttpRequestMessage(HttpMethod.Get, requestUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        HttpResponseMessage response = await Client.SendAsync(request, ClientId).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                ForgetToken(accessToken);
            }

            // Check if the request was successful and made it to the Blizzard API.
            // The API will always send back content if successful.
            if (response.Content != null)
            {
                string content = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (!string.IsNullOrEmpty(content))
                {
                    //Blizzard's errors are usually JSON, but some come back as plain text, such as
                    //"Downstream Error"; those were thrown as a JsonException instead of returned
                    RequestError error;
                    try
                    {
                        error = JsonSerializer.Deserialize<RequestError>(content);
                    }
                    catch (JsonException)
                    {
                        error = new RequestError { Type = response.ReasonPhrase, Detail = content };
                    }
                    error ??= new RequestError { Type = response.ReasonPhrase, Detail = content };
                    //the status code, when the body didn't carry one
                    error.Code ??= (int)response.StatusCode;
                    RequestResult<T> requestError = error;
                    return requestError;
                }
            }

            // If not then it is most likely a problem on our end due to an HTTP error.
            string message = $"Response code {(int)response.StatusCode} ({response.ReasonPhrase}) does not indicate success. Request: {requestUri}";

            // throw new HttpRequestException(message);
            return null;
        }

        // Deserialize an object of type T from the JSON string.
        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);

        try
        {
            RequestResult<T> requestResult = JsonSerializer.Deserialize<T>(json, s_jsonSerializerOptions);
            return requestResult;
        }
        catch (JsonException ex)
        {
            var requestError = new RequestError
            {
                Code = null,
                Detail = ex.Message,
                Type = typeof(JsonException).ToString()
            };
            return new RequestResult<T>(requestError);
        }
    }

    /// <summary>
    ///     Get an OAuth token.
    /// </summary>
    /// <param name="region">The region from which to request a token.</param>
    /// <returns>
    ///     An OAuth token.
    /// </returns>
    private async Task<OAuthAccessToken> GetOAuthTokenAsync(Region region)
    {
        string credentials = $"{ClientId}:{ClientSecret}";
        string host = GetOAuthHost(region);

        var request = new HttpRequestMessage(HttpMethod.Post, $"{host}/oauth/token")
        {
            Content = new FormUrlEncodedContent(new[]
            {
                new KeyValuePair<string, string>("grant_type", "client_credentials")
            })
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(credentials)));
        HttpResponseMessage responseMessage = await Client.SendAsync(request, ClientId);
        responseMessage.EnsureSuccessStatusCode();
        string response = await responseMessage.Content.ReadAsStringAsync();
        return JsonSerializer.Deserialize<OAuthAccessToken>(response);
    }

    /// <summary>
    ///     Escapes a realm, character, guild or bracket for a URL's path, so it can't lead to another endpoint.
    /// </summary>
    private static string PathPart(string value)
    {
        // Escaping leaves dots as they are, and a path part of only dots names another folder.
        if (value is "." or "..")
        {
            throw new ArgumentException("Not a name.", nameof(value));
        }
        return Uri.EscapeDataString(value ?? "");
    }

    /// <summary>
    ///     Get the host for the specified region.
    /// </summary>
    /// <param name="region">Specifies the region that the API will retrieve its data from.</param>
    /// <returns>
    ///     The host for the specified region.
    /// </returns>
    private static string GetHost(Region region)
    {
        return region switch
        {
            Region.China => "https://gateway.battlenet.com.cn",
            Region.Europe => "https://eu.api.blizzard.com",
            Region.Korea => "https://kr.api.blizzard.com",
            Region.Taiwan => "https://tw.api.blizzard.com",
            _ => "https://us.api.blizzard.com",
        };
    }

    /// <summary>
    ///     Determine the region for a URI.
    /// </summary>
    /// <param name="requestUri">
    ///     The URI the request is sent to.
    /// </param>
    /// <returns>
    ///     The region corresponding to the URI.
    /// </returns>
    private static Region GetRegionFromUri(string requestUri)
    {
        Uri uri = new(requestUri);

        return uri.Host switch
        {
            "gateway.battlenet.com.cn" => Region.China,
            "eu.api.blizzard.com" => Region.Europe,
            "kr.api.blizzard.com" => Region.Korea,
            "tw.api.blizzard.com" => Region.Taiwan,
            "us.api.blizzard.com" => Region.US,
            _ => throw new ArgumentException($"The requestUri '{requestUri}' contains host '{uri.Host}', which is not recognized.", nameof(requestUri)),
        };
    }

    /// <summary>
    ///     Get the OAuth host for the specified region.
    /// </summary>
    /// <param name="region">Specifies the region for which an OAuth token will be acquired.</param>
    /// <returns>
    ///     The OAuth host for the specified region.
    /// </returns>
    private static string GetOAuthHost(Region region)
    {
        return region switch
        {
            Region.China => "https://www.battlenet.com.cn",
            Region.Europe => "https://eu.battle.net",
            Region.Korea => "https://kr.battle.net",
            Region.Taiwan => "https://apac.battle.net",
            _ => "https://us.battle.net",
        };
    }
}
