using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArgentPonyWarcraftClient;
using Microsoft.AspNetCore.Mvc;
using TwitchLib.Api;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TwitchController : ControllerBase
    {
        private readonly ILogger<TwitchController> _logger;
        private readonly IConfiguration _config;
        //Twitch's id for the World of Warcraft category
        private const string WowGameId = "18122";

        public TwitchController(ILogger<TwitchController> logger, IConfiguration config)
        {
            _logger = logger;
            _config = config;
        }

        private async Task<OAuthAccessToken> GetOAuthTokenAsync(string ClientId, string ClientSecret)
        {
            using HttpClient Client = new HttpClient();
            string credentials = $"{ClientId}:{ClientSecret}";
            string host = "https://id.twitch.tv";

            //use httpclient from ratelimitedhttpclient
            Client.DefaultRequestHeaders.Accept.Clear(); 
            Client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            var requestBody = new FormUrlEncodedContent(new[]
            {                    
                new KeyValuePair<string, string>("client_id", ClientId),
                new KeyValuePair<string, string>("client_secret", ClientSecret),
                new KeyValuePair<string, string>("grant_type", "client_credentials")
            });

            HttpResponseMessage responseMessage = await Client.PostAsync($"{host}/oauth2/token", requestBody);
            responseMessage.EnsureSuccessStatusCode();
            string response = await responseMessage.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<OAuthAccessToken>(response) ?? throw new Exception("Failed to get OAuth token from Twitch API.");
        }

        //a signed-in Twitch client, or null when the credentials aren't configured
        private async Task<TwitchAPI?> CreateApiAsync()
        {
            var clientId = _config["TwitchApi:clientId"];
            var clientSecret = _config["TwitchApi:clientSecret"];
            if (clientId == null || clientSecret == null)
            {
                return null;
            }
            var api = new TwitchAPI();
            api.Settings.ClientId = clientId;
            api.Settings.AccessToken = (await GetOAuthTokenAsync(clientId, clientSecret))?.AccessToken;
            return api;
        }

        //the supporters' Twitch logins from the config; 100 is the most Twitch takes per call
        private List<string> GetSupporterLogins()
        {
            var names = _config.GetSection("TwitchApi:supporters").Get<string?[]>() ?? [];
            return names
                .Select(name => (name ?? "").Trim().ToLowerInvariant())
                .Where(name => Regex.IsMatch(name, @"\A[a-z0-9_]{1,25}\z"))
                .Distinct()
                .Take(100)
                .ToList();
        }

        [HttpGet("GetWowTwitchStreams")]
        public async Task<ActionResult<IEnumerable<TwitchLib.Api.Helix.Models.Streams.GetStreams.Stream>>> GetWowTwitchStreams()
        {
            try
            {
                var api = await CreateApiAsync();
                if (api == null)
                {
                    return BadRequest("Twitch API credentials not found.");
                }

                //Twitch has no WoW: Forever category; Forever streams are World of Warcraft streams that
                //name it in their title. Forever looks through the top 100 for those, and shows the usual
                //top streams when none do.
                if (HttpContext.GetGameFlavor() == GameFlavor.Forever)
                {
                    var top = await api.Helix.Streams.GetStreamsAsync(gameIds: new List<string> { WowGameId }, first: 100);
                    var forever = top.Streams.Where(stream => (stream.Title ?? "").Contains("Forever", StringComparison.OrdinalIgnoreCase)).Take(10).ToArray();
                    if (forever.Length > 0)
                    {
                        return Ok(forever);
                    }
                    return Ok(top.Streams.Take(10));
                }
                var result = await api.Helix.Streams.GetStreamsAsync(gameIds: new List<string> { WowGameId }, first: 10);
                return Ok(result.Streams);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching Twitch streams.");
                return StatusCode(500, "An error occurred while processing your request.");
            }

        }

        [HttpGet("GetSupporterStreams")]
        public async Task<ActionResult<IEnumerable<TwitchLib.Api.Helix.Models.Streams.GetStreams.Stream>>> GetSupporterStreams()
        {
            try
            {
                var logins = GetSupporterLogins();
                if (logins.Count == 0)
                {
                    return Ok(Array.Empty<TwitchLib.Api.Helix.Models.Streams.GetStreams.Stream>());
                }
                var api = await CreateApiAsync();
                if (api == null)
                {
                    return BadRequest("Twitch API credentials not found.");
                }
                var result = await api.Helix.Streams.GetStreamsAsync(userLogins: logins, first: 100);
                return Ok(result.Streams.Where(stream => stream.GameId == WowGameId).OrderByDescending(stream => stream.ViewerCount));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching supporter streams.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }
    }
}