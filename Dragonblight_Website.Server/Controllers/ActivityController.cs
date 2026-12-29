using System.Text.Json.Serialization;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ActivityController : ControllerBase
    {
        private readonly ILogger<ActivityController> _logger;
        private readonly IWarcraftRedisProxy _warcraftCachedData; //underscore is syntax to global variable
        private readonly ActivityHistoryService _activityHistory;
        private readonly SupporterService _supporters;
        public ActivityController(ILogger<ActivityController> logger, IWarcraftRedisProxy warcraftCachedData, ActivityHistoryService activityHistory, SupporterService supporters)
        {
            _supporters = supporters;
            _activityHistory = activityHistory;
            _logger = logger;
            _warcraftCachedData = warcraftCachedData; //dependency injection to IWarcraftRedisProxy cs file
        }
        //view "day" (the default) adds up each player's last 24 hours, highest rating first, and "3days", "7days" and "14days"
        //do the same for longer, as does "month" for supporters; "recent" lists every change of the last 24 hours on its own, latest first
        [HttpGet("LadderHistory")]
        public async Task<ActionResult<List<ActivityCharacterSummary>>> GetLadderHistory(string bracket, string region, int skip, int take, string view = "day")
        {
            if (!RequestInput.IsPage(skip, take))
            {
                return BadRequest($"skip must be 0 or more and take 1 to {RequestInput.MaxTake}");
            }
            try
            {
                var flavor = HttpContext.GetGameFlavor();
                if (!await CanSee(view))
                {
                    return StatusCode(403, "Supporters only.");
                }
                if (ActivityWindow.LongPeriods.TryGetValue(view, out var period))
                {
                    var longRows = await _activityHistory.Rows(bracket, region, null, period, flavor);
                    return Ok(await Summaries(longRows.Skip(skip).Take(take), region, flavor));
                }
                if (view != "day" && view != "recent")
                {
                    return BadRequest("Unknown view.");
                }
                var changes = await _warcraftCachedData.GetBracketActivityPage(bracket, region, flavor);
                var rows = await Rows(changes, bracket, region, view, flavor);
                return Ok(await Summaries(rows.Skip(skip).Take(take), region, flavor));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching ladder history.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [RequestSizeLimit(RequestInput.MaxFilterBytes)]
        [HttpPost("LadderHistoryFiltered")]
        public async Task<ActionResult<List<ActivityCharacterSummary>>> GetLadderHistoryFiltered(string bracket, string region, List<string> classes, int skip, int take, string view = "day")
        {
            if (!RequestInput.IsPage(skip, take))
            {
                return BadRequest($"skip must be 0 or more and take 1 to {RequestInput.MaxTake}");
            }
            var picked = RequestInput.Classes(classes);
            if (picked == null)
            {
                return BadRequest("classes is not valid");
            }
            classes = picked;
            try
            {
                var flavor = HttpContext.GetGameFlavor();
                if (!await CanSee(view))
                {
                    return StatusCode(403, "Supporters only.");
                }
                if (ActivityWindow.LongPeriods.TryGetValue(view, out var period))
                {
                    var longRows = await _activityHistory.Rows(bracket, region, classes, period, flavor);
                    return Ok(await Summaries(longRows.Skip(skip).Take(take), region, flavor));
                }
                if (view != "day" && view != "recent")
                {
                    return BadRequest("Unknown view.");
                }
                var changes = new List<PlayerActivity?>();
                foreach (var className in classes.Select(c => c.Split(':')[0]).Distinct())
                {
                    //the whole class, and the specs are picked out below: a player's day adds up every spec they played
                    var classChanges = await _warcraftCachedData.GetBracketClassFilteredActivityPage(bracket, region, className, flavor);
                    var specs = classes.Where(c => c.StartsWith(className + ":")).Select(c => c.Split(':')[1]).ToList();
                    if (specs.Count > 0 && !classes.Contains(className))
                    {
                        classChanges = OfSpecs(classChanges, specs, bracket, view);
                    }
                    changes.AddRange(classChanges);
                }
                var rows = await Rows(changes, bracket, region, view, flavor);
                return Ok(await Summaries(rows.Skip(skip).Take(take), region, flavor));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching filtered ladder history.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        private async Task<bool> CanSee(string view)
        {
            if (view != ActivityWindow.SupporterView)
            {
                return true;
            }
            var userId = LfgAccountService.UserId(User);
            return userId != null && await _supporters.IsSupporter(userId.Value);
        }

        //In the day view a player counts as the spec they played last, and all of their changes are kept with it
        private static IEnumerable<PlayerActivity?> OfSpecs(IEnumerable<PlayerActivity?> changes, List<string> specs, string bracket, string view)
        {
            if (view == "recent" || ActivityWindow.IsPerSpec(bracket))
            {
                return changes.Where(c => specs.Contains(c!.Spec));
            }
            return changes.GroupBy(c => c!.NewPlayer.Character.Id)
                .Where(player => specs.Contains(player.MaxBy(c => c!.NewPlayer.Time)!.Spec))
                .SelectMany(player => player);
        }

        private async Task<List<ActivityRow>> Rows(IEnumerable<PlayerActivity?> changes, string bracket, string region, string view, GameFlavor flavor)
        {
            var since = DateTime.Now - ActivityWindow.Length;
            var known = changes.Where(c => c != null).Select(c => c!);
            if (view == "recent")
            {
                return ActivityWindow.Recent(known, since);
            }
            var standings = await _warcraftCachedData.GetCurrentStandings(bracket, region, flavor);
            return ActivityWindow.Day(known, standings, ActivityWindow.IsPerSpec(bracket), since);
        }

        private async Task<ActivityCharacterSummary[]> Summaries(IEnumerable<ActivityRow> rows, string region, GameFlavor flavor)
        {
            return await Task.WhenAll(rows.Select(async row =>
            {
                var character = row.Now.Character;
                var profile = await _warcraftCachedData.GetCharSummary(character.Realm.Slug, character.Name, region, flavor);
                var spec = row.Spec;
                if (string.IsNullOrEmpty(spec))
                {
                    spec = await _warcraftCachedData.GetCharacterSpecName(character.Realm.Slug, character.Name, region, flavor);
                }
                return new ActivityCharacterSummary
                {
                    PrevPvpEntry = row.Before,
                    CurrPvpEntry = row.Now,
                    TimeDifference = row.Now.Time.TimeAgo(),
                    CharSummary = profile,
                    spec = spec
                };
            }));
        }

        public class ActivityCharacterSummary
        {
            [JsonPropertyName("time")]
            public required string TimeDifference { get; init; }

            [JsonPropertyName("currPvpEntry")]
            public required PvpLeaderboardEntryandTime CurrPvpEntry { get; init; }

            [JsonPropertyName("prevPvpEntry")]
            public required PvpLeaderboardEntryandTime PrevPvpEntry { get; init; }

            [JsonPropertyName("charSummary")]
            public required CharacterProfileSummary CharSummary { get; set; }

            [JsonPropertyName("spec")]
            public required string spec { get; set; }
        }
    }
}