using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;
using StackExchange.Redis;

namespace Dragonblight_Website.Server.Controllers
{
    //uses "api/ to seperate our backend controllers from our frontend
    [ApiController]
    [Route("api/[controller]")]
    public class ProfileController : ControllerBase
    {
        private readonly ILogger<ProfileController> _logger;
        private readonly IWarcraftRedisProxy _warcraftCachedData; //underscore is syntax to global variable
        private readonly HiddenProfileService _hiddenProfiles;
        private readonly LadderRefreshQueue _ladderRefreshes;

        public ProfileController(ILogger<ProfileController> logger, IWarcraftRedisProxy warcraftCachedData, HiddenProfileService hiddenProfiles, LadderRefreshQueue ladderRefreshes)
        {
            _ladderRefreshes = ladderRefreshes;
            _hiddenProfiles = hiddenProfiles;
            _logger = logger;
            _warcraftCachedData = warcraftCachedData; //dependency injection to IWarcraftRedisProxy cs file
        }
        /* 
        Allows a user to load up character profiles from blizzard API.
        */
        [HttpGet("GetProfile")]
        //Iactionresult used when you have action results incoming (200/401/404)
        public async Task<ActionResult<CharacterProfileSummaryAndSpec>> GetProfile(string server, string characterName, string region)
        {
            try
            {
                var (result, notFound) = await _warcraftCachedData.FindCharSummary(server.ToLower(), characterName.ToLower(), region, HttpContext.GetGameFlavor());
                var specName = "";
                if (!notFound)
                {
                    specName = await _warcraftCachedData.GetCharacterSpecName(server.ToLower(), characterName.ToLower(), region, HttpContext.GetGameFlavor());
                }
                List<PreviousCharacterName> previousNames = [];
                var flavor = HttpContext.GetGameFlavor();
                if (result != null)
                {
                    await _warcraftCachedData.RecordCharacter(result.Id, result.Name, result.Realm.Slug, region, flavor);
                    var identity = await _warcraftCachedData.GetCharacterIdentity(result.Id, region, flavor);
                    previousNames = identity?.PreviousNames ?? [];
                }
                HiddenProfile? hidden = null;
                RenamedCharacter? renamedTo = null;
                //only when Blizzard says it has no such profile, not when it couldn't answer
                if (result == null && notFound)
                {
                    hidden = await _hiddenProfiles.Find(server, characterName, region, flavor);
                    if (hidden == null)
                    {
                        renamedTo = await _warcraftCachedData.FindRenamed(server, characterName, region, flavor);
                    }
                }
                return Ok(new CharacterProfileSummaryAndSpec
                {
                    // 2 properties pulled from class below (rbgEntry is pulling all leaderboad data & ProfileSummaryEntry is pulling CharacterSummary data)
                    charSummary = result,
                    spec = specName,
                    previousNames = previousNames,
                    hidden = hidden,
                    renamedTo = renamedTo
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting character profile.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [HttpGet("GetAppearance")]
        public async Task<ActionResult<CharacterAppearanceSummary>> GetAppearance(string server, string characterName, string region)
        {
            try
            {
                var result = await _warcraftCachedData.GetCharAppearance(server.ToLower(), characterName.ToLower(), region, HttpContext.GetGameFlavor());
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting character appearance.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        [HttpGet("GetEquipment")]
        public async Task<ActionResult<CharacterEquipmentSummary>> GetEquipment(string server, string characterName, string region)
        {
            try
            {
                var result = await _warcraftCachedData.GetCharEquipment(server.ToLower(), characterName.ToLower(), region, HttpContext.GetGameFlavor());
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting character equipment.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        //The profile page's refresh button: drops the character's cached data so the page reloads it
        //from Blizzard. 429 while the character was refreshed in the last few minutes.
        [HttpPost("RefreshCharacter")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<ActionResult> RefreshCharacter(string server, string characterName, string region)
        {
            try
            {
                var flavor = HttpContext.GetGameFlavor();
                server = server.ToLower();
                characterName = characterName.ToLower();
                var cleared = await _warcraftCachedData.ClearCharacterCache(server, characterName, region, flavor);
                if (!cleared)
                {
                    return StatusCode(429, "This character was refreshed recently. Try again in a few minutes.");
                }
                //The rankings show what the last sync stored, so the character's rows there (profile, rating, wins,
                //losses and rank) are brought up to date too. This reads whole ladders, so it only runs on a
                //refresh, which is limited to once every few minutes, and in a queue after the response has been sent.
                _ladderRefreshes.Add(server, characterName, region, flavor);
                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while refreshing a character.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }
        //the full-body render shown in place of the 3D model while the model viewer is off
        [HttpGet("GetCharacterImage")]
        public async Task<ActionResult<string>> GetCharacterImage(string server, string characterName, string region, [FromServices] CharacterPictures pictures)
        {
            try
            {
                var media = await _warcraftCachedData.GetCharMedia(server.ToLower(), characterName.ToLower(), region, HttpContext.GetGameFlavor());
                var picture = media?.Assets?.FirstOrDefault(a => a.Key == "main-raw")?.Value;
                pictures.Prepare(picture?.ToString());
                return Ok(picture);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting character image.");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        public class CharacterProfileSummaryAndSpec
        {
            [JsonPropertyName("charSummary")]
            public required CharacterProfileSummary charSummary { get; init; }

            [JsonPropertyName("spec")]
            public required string spec { get; init; }

            [JsonPropertyName("previousNames")]
            public List<PreviousCharacterName> previousNames { get; init; } = [];

            //set when there is no profile because the player hides it
            [JsonPropertyName("hidden")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public HiddenProfile? hidden { get; init; }

            //set when there is no profile because the character has another name now
            [JsonPropertyName("renamedTo")]
            [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
            public RenamedCharacter? renamedTo { get; init; }
        }
    }
}
