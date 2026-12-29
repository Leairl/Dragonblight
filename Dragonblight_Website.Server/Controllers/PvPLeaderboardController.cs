using System.Security.Cryptography.X509Certificates;
using System.Text.Json.Serialization;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;
using TwitchLib.Api.Helix.Models.ChannelPoints;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class PvpLeaderboardController : ControllerBase
    {
        private readonly ILogger<PvpLeaderboardController> _logger;
        private readonly IWarcraftRedisProxy _warcraftCachedData; //underscore is syntax to global variable
        private readonly IConnectionMultiplexer _redis;


        public PvpLeaderboardController(ILogger<PvpLeaderboardController> logger, IWarcraftRedisProxy warcraftCachedData, IConnectionMultiplexer redis)
        {
            _logger = logger;
            _warcraftCachedData = warcraftCachedData; //dependency injection to IWarcraftRedisProxy cs file
            _redis = redis;
        }

        private static readonly string PageRule = $"skip must be 0 or more and take 1 to {RequestInput.MaxTake}";

        [HttpGet("GetPlayableClasses")]
        public async Task<ActionResult<List<WowClass>>> GetPlayableClasses(string region)
    => Ok(await _warcraftCachedData.GetPlayableClasses(region, HttpContext.GetGameFlavor()));

        [HttpGet("GetSyncStatus")]
        public async Task<ActionResult<decimal>> GetSyncStatus(string region, string bracket)
        {
            try
            {
                //the sync writes the status under the flavor's prefix, like every other ladder key
                var syncStatus = await _redis.GetDatabase().StringGetAsync(HttpContext.GetGameFlavor().KeyPrefix() + bracket + region + "SyncStatus");
                if (syncStatus.IsNullOrEmpty)
                {
                    return Ok(0);
                }
                return Ok(decimal.Parse(syncStatus.ToString()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the sync status.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [HttpGet("GetLadders")]
        public async Task<ActionResult<IEnumerable<PvpCharacterSummary>>> GetLadders(int skip, int take, string region, string bracket)
        {
            if (!RequestInput.IsPage(skip, take))
            {
                return BadRequest(PageRule);
            }
            try
            {
                //only the page shown is read: the list is stored in rank order by the sync
                return Ok(await _warcraftCachedData.GetPvpLeaderSummariesPage(bracket, region, HttpContext.GetGameFlavor(), skip, take));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the " + bracket + " ladder.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [HttpGet("GetLadderBrackets")]
        public async Task<ActionResult<List<LadderBracket>>> GetLadderBrackets(string region)
        {
            try
            {
                var ladderBrackets = await _warcraftCachedData.GetLadderBrackets(region, HttpContext.GetGameFlavor());
                return Ok(ladderBrackets);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the ladder brackets.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [HttpGet("GetSeasonStart")]
        public async Task<ActionResult<DateTimeOffset?>> GetSeasonStart(string region)
        {
            try
            {
                return Ok(await _warcraftCachedData.GetSeasonStart(region, HttpContext.GetGameFlavor()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the season start.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [HttpGet("GetPvPRewards")]
        public async Task<ActionResult<IEnumerable<PvpSeasonRewardWithRank>>> GetPvPRewards(string region)
        {
            try
            {
                var flavor = HttpContext.GetGameFlavor();
                //the ranks only move when the ladders do, so the answer is kept until the next sync clears it
                var key = WarcraftRedisProxy.RewardRanksKey(region, flavor);
                var cached = await _warcraftCachedData.GetRedisData<List<PvpSeasonRewardWithRank>>(key);
                if (cached != null)
                {
                    return Ok(cached);
                }
                //the home page asks for this on every visit, so visitors arriving while it's worked out share one answer
                return Ok(await WarcraftRedisProxy.FetchOnce(key, () => BuildRewardRanks(key, region, flavor)));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the PvP rewards.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        private async Task<List<PvpSeasonRewardWithRank>> BuildRewardRanks(string key, string region, GameFlavor flavor)
        {
            var pvpRewards = await _warcraftCachedData.GetPvPRewards(region, flavor);
            if (pvpRewards?.Rewards == null || !pvpRewards.Rewards.Any())
            {
                //not cached: an empty answer is usually Blizzard failing, and the next request should ask again
                return [];
            }
            var rewards = pvpRewards.Rewards;
            var ranks = new int[rewards.Length];
            var complete = true;
            //Retail has a reward per Shuffle and Blitz spec (two per spec for Blitz), so this is 80+ ladders.
            //Each ladder is read once for all of its rewards, and one at a time, so only one is held in memory.
            var byLadder = new Dictionary<string, List<int>>();
            for (var i = 0; i < rewards.Length; i++)
            {
                var ladder = await _warcraftCachedData.RewardLadder(rewards[i].Bracket.Type, region, rewards[i].Specialization?.Id, flavor);
                if (!byLadder.TryGetValue(ladder, out var indexes))
                {
                    byLadder[ladder] = indexes = [];
                }
                indexes.Add(i);
            }
            foreach (var (ladder, indexes) in byLadder)
            {
                try
                {
                    var entries = (await _warcraftCachedData.GetLeaderboard(region, ladder, flavor))?.Entries;
                    if (entries == null)
                    {
                        complete = false;
                        continue;
                    }
                    foreach (var i in indexes)
                    {
                        //the rank of the last player at or above the cutoff; 0 when nobody has reached it
                        ranks[i] = entries.LastOrDefault(p => p.Rating >= rewards[i].RatingCutoff)?.Rank ?? 0;
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "An error occurred while fetching the rank from cutoffs for " + ladder);
                    complete = false;
                }
            }
            var changes = new int?[rewards.Length];
            //how long the answer is kept if no sync clears it first. A pass over every ladder can take hours,
            //and the change over the past day would drift if it were kept much longer than this.
            var expiry = TimeSpan.FromHours(2);
            for (var i = 0; i < rewards.Length; i++)
            {
                try
                {
                    //null without reading Redis for titles that have no recorded history
                    changes[i] = await _warcraftCachedData.GetCutoffChange(rewards[i], region, flavor);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "An error occurred while fetching the cutoff change for " + rewards[i].Achievement?.Name);
                    //tried again soon, but not on every request: working out the ranks reads every ladder
                    expiry = TimeSpan.FromMinutes(5);
                }
            }
            var result = rewards.Select((r, i) => new PvpSeasonRewardWithRank
            {
                Bracket = r.Bracket,
                Achievement = r.Achievement,
                RatingCutoff = r.RatingCutoff,
                Faction = r.Faction,
                Specialization = r.Specialization,
                rank = ranks[i],
                CutoffChange = changes[i]
            }).ToList();
            //a ladder that failed to load shows rank 0, so that answer is only kept long enough to spare
            //every visitor from reading all the ladders again
            if (!complete)
            {
                expiry = TimeSpan.FromMinutes(1);
            }
            await _warcraftCachedData.SaveToRedis(key, result, expiry);
            return result;
        }
        // generates an instance to compare data with (using record) as opposed to checking the instance of that class
        public record PvpSeasonRewardWithRank : PvpSeasonReward

        {
            [JsonPropertyName("rank")]
            public int rank { get; set; }
            //how far the cutoff moved over the past day, null when that isn't known
            [JsonPropertyName("cutoff_change")]
            public int? CutoffChange { get; set; }
        }

        [HttpGet("GetEstimatedCutoffs")]
        public async Task<ActionResult<List<EstimatedCutoff>>> GetEstimatedCutoffs(string region)
        {
            try
            {
                return Ok(await _warcraftCachedData.GetEstimatedCutoffs(region, HttpContext.GetGameFlavor()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the estimated cutoffs.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }
        [HttpGet("GetEstimateDetail")]
        public async Task<ActionResult<EstimateDetail>> GetEstimateDetail(string region, string bracket, int achievementId, [FromServices] AltListService altLists)
        {
            try
            {
                var flavor = HttpContext.GetGameFlavor();
                var detail = await _warcraftCachedData.GetEstimateDetail(bracket, achievementId, region, flavor);
                return Ok(await altLists.Visible(detail, region, flavor));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the estimate detail.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [RequestSizeLimit(RequestInput.MaxFilterBytes)]
        [HttpPost("GetLadderFiltered")]
        public async Task<ActionResult<IEnumerable<PvpCharacterSummary>>> GetLadderFiltered(int skip, int take, string region, List<string> classes, string bracket)
        // foreach allows us to select multiple classes on our leaderboard
        {
            if (!RequestInput.IsPage(skip, take))
            {
                return BadRequest(PageRule);
            }
            var picked = RequestInput.Classes(classes);
            if (picked == null)
            {
                return BadRequest("classes is not valid");
            }
            classes = picked;
            try
            {
                //filters by class and sorts by rank after pulling all data from the pvpleaderboard from a specific bracket
                if (bracket.EndsWith("-overall"))
                {
                    var classNames = classes.Select(c => c.Split(':')[0]).ToHashSet();
                    var ladder = await _warcraftCachedData.GetPvpLeaderSummaries(bracket, region, HttpContext.GetGameFlavor());
                    return Ok(ladder
                        .Where(l => l?.charSummary?.CharacterClass?.Name != null && classNames.Contains(l.charSummary.CharacterClass.Name))
                        .OrderBy(l => l!.PvpEntry.Rank)
                        .Skip(skip).Take(take));
                }
                List<PvpLeaderboardEntry?> filteredLadder = [];
                foreach (var charClass in classes)
                {
                    var fullLeaderboard = await _warcraftCachedData.CachedClassCharacters(region, charClass, bracket, HttpContext.GetGameFlavor());
                    filteredLadder.AddRange(fullLeaderboard);
                }
                filteredLadder = filteredLadder.OrderBy(r => r?.Rank).Skip(skip).Take(take).ToList();
                //going through the list of all selected filters, connects our leaderboardentries to our profilesummary, and combines the players
                var LadderLeaderboardEntries = filteredLadder.Where(p => p != null).Select(p => p!).Select(async ladderEntry =>
                {
                    CharacterProfileSummary? ProfileSummaryEntries = null;
                    var spec = (ladderEntry as ClassLadderEntry)?.Spec;
                    try
                    {
                        ProfileSummaryEntries = await _warcraftCachedData.GetCharSummary(ladderEntry.Character.Realm.Slug, ladderEntry.Character.Name, region, HttpContext.GetGameFlavor());
                        if (string.IsNullOrEmpty(spec))
                        {
                            spec = await _warcraftCachedData.GetCharacterSpecName(ladderEntry.Character.Realm.Slug, ladderEntry.Character.Name, region, HttpContext.GetGameFlavor());
                        }
                    }
                    catch (Exception ex)
                    {
                        //one player Blizzard failed on keeps their row, without the profile, and the rest of the page still loads
                        _logger.LogError(ex, "An error occurred while fetching the profile of " + ladderEntry.Character.Name + " for the filtered ladder.");
                    }
                    return new PvpCharacterSummary
                    {
                        // 3 properties pulled from class below (rbgEntry is pulling all leaderboad data & ProfileSummaryEntry is pulling CharacterSummary data)
                        PvpEntry = ladderEntry,
                        charSummary = ProfileSummaryEntries!,
                        spec = spec ?? ""
                    };
                });
                List<PvpCharacterSummary> result = (await Task.WhenAll(LadderLeaderboardEntries)).ToList();
                //displays correct ranking and returns all selected classes we want to filter
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching the filtered ladder.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }
        [HttpGet("GetLeaderboardAlts")]
        public async Task<List<CharacterIdentity>> GetLeaderboardAlts(string characterName, string server, string region, [FromServices] AltListService altLists)
        {
            return await altLists.Members(server, characterName, region, HttpContext.GetGameFlavor(), true) ?? [];
        }
    }

}
