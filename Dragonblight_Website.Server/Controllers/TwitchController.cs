using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;
using TwitchLib.Api;
using TwitchLib.Api.Core.Exceptions;
using Stream = TwitchLib.Api.Helix.Models.Streams.GetStreams.Stream;

namespace Dragonblight_Website.Server.Controllers
{
    //What the home page shows from Twitch, the same for every visitor. null when there are no credentials
    public class TwitchStreams
    {
        public SharedAnswer<Stream[]?> Top { get; } = Create();
        public SharedAnswer<Stream[]?> Forever { get; } = Create();
        public SharedAnswer<Stream[]?> Supporters { get; } = Create();

        private static SharedAnswer<Stream[]?> Create()
            => new(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(10), TimeSpan.FromHours(1));
    }

    [ApiController]
    [Route("api/[controller]")]
    public class TwitchController : ControllerBase
    {
        private readonly ILogger<TwitchController> _logger;
        private readonly IConfiguration _config;
        private readonly TwitchService _twitch;
        private readonly SupporterService _supporters;
        private readonly TwitchStreams _streams;
        //Twitch's id for the World of Warcraft category
        private const string WowGameId = "18122";

        public TwitchController(ILogger<TwitchController> logger, IConfiguration config, TwitchService twitch, SupporterService supporters, TwitchStreams streams)
        {
            _logger = logger;
            _config = config;
            _twitch = twitch;
            _supporters = supporters;
            _streams = streams;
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
        public Task<ActionResult<IEnumerable<Stream>>> GetWowTwitchStreams()
        {
            if (HttpContext.GetGameFlavor() == GameFlavor.Forever)
            {
                return Answer(_streams.Forever, AskForeverStreams);
            }
            return Answer(_streams.Top, AskTopStreams);
        }

        //the live WoW streams of the supporters, most viewers first: the logins in the config, and the channels
        //supporters added on the Account page
        [HttpGet("GetSupporterStreams")]
        public Task<ActionResult<IEnumerable<Stream>>> GetSupporterStreams()
        {
            return Answer(_streams.Supporters, AskSupporterStreams);
        }

        private async Task<ActionResult<IEnumerable<Stream>>> Answer(SharedAnswer<Stream[]?> shared, Func<Task<Stream[]?>> ask)
        {
            Stream[]? streams;
            try
            {
                streams = await shared.Get(() => Logged(ask));
            }
            catch (Exception)
            {
                return StatusCode(500, "An error occurred while processing your request.");
            }
            if (streams == null)
            {
                return BadRequest("Twitch API credentials not found.");
            }
            return Ok(streams);
        }

        //logged here, once for every time Twitch is asked, not for every visitor who gets the last answer instead
        private async Task<Stream[]?> Logged(Func<Task<Stream[]?>> ask)
        {
            try
            {
                return await ask();
            }
            catch (Exception ex)
            {
                ForgetRefusedToken(ex);
                _logger.LogError(ex, "An error occurred while fetching Twitch streams.");
                throw;
            }
        }

        //these two are Twitch's 401; the token is still good after any other error
        private void ForgetRefusedToken(Exception ex)
        {
            if (ex is BadScopeException or TokenExpiredException)
            {
                _twitch.ForgetToken();
            }
        }

        private async Task<Stream[]?> AskTopStreams()
        {
            var api = await CreateApiAsync();
            if (api == null)
            {
                return null;
            }
            var result = await api.Helix.Streams.GetStreamsAsync(gameIds: new List<string> { WowGameId }, first: 10);
            return result.Streams;
        }

        //Twitch has no WoW: Forever category; Forever streams are World of Warcraft streams that
        //name it in their title. Forever looks through the top 100 for those, and shows the usual
        //top streams when none do.
        private async Task<Stream[]?> AskForeverStreams()
        {
            var api = await CreateApiAsync();
            if (api == null)
            {
                return null;
            }
            var top = await api.Helix.Streams.GetStreamsAsync(gameIds: new List<string> { WowGameId }, first: 100);
            var forever = top.Streams.Where(stream => (stream.Title ?? "").Contains("Forever", StringComparison.OrdinalIgnoreCase)).Take(10).ToArray();
            if (forever.Length > 0)
            {
                return forever;
            }
            return top.Streams.Take(10).ToArray();
        }

        private async Task<Stream[]?> AskSupporterStreams()
        {
            var logins = GetSupporterLogins();
            var ids = await GetSupporterIds();
            if (logins.Count == 0 && ids.Count == 0)
            {
                return [];
            }
            var api = await CreateApiAsync();
            if (api == null)
            {
                return null;
            }
            //100 is the most Twitch takes per call
            var batches = logins.Chunk(100).Select(batch => GetBatch(api, null, batch.ToList()))
                .Concat(ids.Chunk(100).Select(batch => GetBatch(api, batch.ToList(), null)));
            var results = await Task.WhenAll(batches);
            if (results.All(streams => streams == null))
            {
                throw new HttpRequestException("Twitch refused every batch of supporter streams.");
            }
            //a channel can be in both lists
            return results.OfType<Stream[]>()
                .SelectMany(streams => streams)
                .Where(stream => stream.GameId == WowGameId && !_twitch.IsBlocked(stream.UserId, stream.UserLogin))
                .DistinctBy(stream => stream.UserId)
                .OrderByDescending(stream => stream.ViewerCount)
                .ToArray();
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
                ForgetRefusedToken(ex);
                _logger.LogError(ex, "An error occurred while fetching a batch of supporter streams.");
                return null;
            }
        }
    }
}
