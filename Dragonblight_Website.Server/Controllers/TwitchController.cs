using Microsoft.AspNetCore.Mvc;
using TwitchLib.Api;
using Stream = TwitchLib.Api.Helix.Models.Streams.GetStreams.Stream;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class TwitchController : ControllerBase
    {
        private readonly ILogger<TwitchController> _logger;
        private readonly IConfiguration _config;
        private readonly TwitchService _twitch;
        private readonly SupporterService _supporters;
        //Twitch's id for the World of Warcraft category
        private const string WowGameId = "18122";

        public TwitchController(ILogger<TwitchController> logger, IConfiguration config, TwitchService twitch, SupporterService supporters)
        {
            _logger = logger;
            _config = config;
            _twitch = twitch;
            _supporters = supporters;
        }

        //a signed-in Twitch client, or null when the credentials aren't configured
        private async Task<TwitchAPI?> CreateApiAsync()
        {
            if (!_twitch.Available)
            {
                return null;
            }
            var api = new TwitchAPI();
            api.Settings.ClientId = _twitch.ClientId;
            api.Settings.AccessToken = await _twitch.AppToken();
            return api;
        }

        //the supporters' Twitch logins from the config
        private List<string> GetSupporterLogins()
        {
            var names = _config.GetSection("TwitchApi:supporters").Get<string?[]>() ?? [];
            return names
                .Select(TwitchService.NormalizeLogin)
                .OfType<string>()
                .Distinct()
                .ToList();
        }

        [HttpGet("GetWowTwitchStreams")]
        public async Task<ActionResult<IEnumerable<Stream>>> GetWowTwitchStreams()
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
                //the token may be what Twitch refused
                _twitch.ForgetToken();
                _logger.LogError(ex, "An error occurred while fetching Twitch streams.");
                return StatusCode(500, "An error occurred while processing your request.");
            }

        }

        //the live WoW streams of the supporters, most viewers first: the logins in the config, and the channels
        //supporters added on the Account page
        [HttpGet("GetSupporterStreams")]
        public async Task<ActionResult<IEnumerable<Stream>>> GetSupporterStreams()
        {
            try
            {
                var logins = GetSupporterLogins();
                var ids = await GetSupporterIds();
                if (logins.Count == 0 && ids.Count == 0)
                {
                    return Ok(Array.Empty<Stream>());
                }
                var api = await CreateApiAsync();
                if (api == null)
                {
                    return BadRequest("Twitch API credentials not found.");
                }
                //100 is the most Twitch takes per call
                var batches = logins.Chunk(100).Select(batch => GetBatch(api, null, batch.ToList()))
                    .Concat(ids.Chunk(100).Select(batch => GetBatch(api, batch.ToList(), null)));
                var results = await Task.WhenAll(batches);
                if (results.All(streams => streams == null))
                {
                    _twitch.ForgetToken();
                    return StatusCode(500, "An error occurred while processing your request.");
                }
                //a channel can be in both lists
                return Ok(results.OfType<Stream[]>()
                    .SelectMany(streams => streams)
                    .Where(stream => stream.GameId == WowGameId)
                    .DistinctBy(stream => stream.UserId)
                    .OrderByDescending(stream => stream.ViewerCount));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching supporter streams.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        //empty when the database can't be read, so the config's supporters still show
        private async Task<List<string>> GetSupporterIds()
        {
            try
            {
                return await _supporters.TwitchIds();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not read the supporters' Twitch channels.");
                return [];
            }
        }

        //null when Twitch refused, so one bad batch doesn't hide the others
        private async Task<Stream[]?> GetBatch(TwitchAPI api, List<string>? ids, List<string>? logins)
        {
            try
            {
                return (await api.Helix.Streams.GetStreamsAsync(userIds: ids, userLogins: logins, first: 100)).Streams;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching a batch of supporter streams.");
                return null;
            }
        }
    }
}
