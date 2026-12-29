using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using YamlDotNet.Core.Tokens;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AltController : ControllerBase
    {
        private readonly ILogger<AltController> _logger;
        private readonly IWarcraftRedisProxy _warcraftCachedData; //underscore is syntax to global variable
        private readonly LfgCharacterService _lfgCharacters;
        private readonly SupporterService _supporters;
        private readonly AltListService _altLists;

        public AltController(ILogger<AltController> logger, IWarcraftRedisProxy warcraftCachedData, LfgCharacterService lfgCharacters, SupporterService supporters, AltListService altLists)
        {
            _logger = logger;
            _warcraftCachedData = warcraftCachedData;
            _lfgCharacters = lfgCharacters;
            _supporters = supporters;
            _altLists = altLists;
        }

        //the alt list without the characters their owners hid (signed in on the Account page); a hidden character's own
        //profile lists no alts at all, so the link can't be seen from its side either. Applied after the cache, so a
        //change shows at once.
        private async Task<List<GetAltsResponse>> WithoutHidden(List<GetAltsResponse> alts, string server, string characterName, string region, GameFlavor flavor)
        {
            if (!LfgCatalog.HasLfg(flavor))
            {
                return alts;
            }
            var hidden = await _lfgCharacters.HiddenFromAlts(flavor, region.ToLowerInvariant());
            if (hidden.Count == 0)
            {
                return alts;
            }
            if (hidden.Contains(LfgCharacterService.AltKey(server, characterName)))
            {
                return [];
            }
            return alts.Where(a => !hidden.Contains(LfgCharacterService.AltKey(a.Realm ?? "", a.Name ?? ""))).ToList();
        }

        //wait=false answers at once with what is stored, and 202 when the account isn't known yet; the page then asks
        //again with wait=true for the alts that are pending
        [HttpGet("GetAlts")]
        public async Task<ActionResult<List<GetAltsResponse>>> GetAlts(string server, string characterName, string region, bool wait = true)
        {
            try
            {
                //flavor comes from the X-Game-Flavor header like every other endpoint
                var flavor = HttpContext.GetGameFlavor();
                if (flavor == GameFlavor.Forever)
                {
                    return await ForeverAlts(characterName, region, wait);
                }
                var alts = await _altLists.Get(server, characterName, region, flavor, wait);
                if (alts == null)
                {
                    //the account isn't known yet, which isn't the same as having no alts
                    return Accepted(new List<GetAltsResponse>());
                }
                return Ok(await WithoutHidden(alts, server, characterName, region, flavor));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching alt info for {CharacterName} in {Region}", characterName, region);
                return StatusCode(500, "Internal server error");
            }
        }

        //what is wrong with a Forever character's address, null when nothing is
        private static string? ForeverProblem(string characterSlug, string region)
        {
            if (region != "us" && region != "eu")
            {
                return "region must be us or eu";
            }
            if (characterSlug.Length > 64 || !ForeverCharacterController.IsCharacterSlug(characterSlug))
            {
                return "characterName must be name-surname";
            }
            return null;
        }

        //Forever has no realms and no ladders: characterName is the "name-surname" slug, server isn't read, and the
        //realm answered is the ruleset. Hidden characters are matched by Blizzard's id, as two rows can spell a slug
        //with accents differently. Without wait the answer is what is stored: 202 when the character was never filed.
        private async Task<ActionResult<List<GetAltsResponse>>> ForeverAlts(string characterSlug, string region, bool wait)
        {
            region = region.ToLowerInvariant();
            characterSlug = characterSlug.ToLowerInvariant();
            var problem = ForeverProblem(characterSlug, region);
            if (problem != null)
            {
                return BadRequest(problem);
            }
            var found = await _warcraftCachedData.GetForeverAlts(characterSlug, region, wait);
            if (found == null && !wait)
            {
                return Accepted(new List<GetAltsResponse>());
            }
            if (found == null || found.Alts.Count == 0)
            {
                return Ok(new List<GetAltsResponse>());
            }
            var hidden = await _lfgCharacters.HiddenIdsFromAlts(GameFlavor.Forever, region);
            if (hidden.Contains(found.Self.Id))
            {
                return Ok(new List<GetAltsResponse>());
            }
            var result = found.Alts.Where(a => !hidden.Contains(a.Id)).Select(alt => new GetAltsResponse
            {
                Name = alt.Name,
                Realm = alt.RulesetName,
                Classchar = alt.ClassName,
                Spec = alt.SpecName,
                Level = alt.Level,
                Pending = !wait && alt.SpecName == null,
            });
            return Ok(result.ToList());
        }

        //true for every character on the site developer's battle.net account, which shows the developer badge
        [HttpGet("IsDeveloper")]
        public async Task<ActionResult<bool>> IsDeveloper(string server, string characterName, string region)
        {
            try
            {
                return Ok(await _warcraftCachedData.IsDeveloper(server, characterName, region, HttpContext.GetGameFlavor()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while checking the developer badge for {CharacterName} in {Region}", characterName, region);
                return Ok(false);
            }
        }

        //true for every character on a supporter's battle.net account, which shows the supporter badge
        [HttpGet("IsSupporter")]
        public async Task<ActionResult<bool>> IsSupporter(string server, string characterName, string region)
        {
            try
            {
                var flavor = HttpContext.GetGameFlavor();
                if (flavor == GameFlavor.Forever)
                {
                    //characterName is the "name-surname" slug, as in GetAlts
                    var characterSlug = characterName.ToLowerInvariant();
                    var foreverRegion = region.ToLowerInvariant();
                    var problem = ForeverProblem(characterSlug, foreverRegion);
                    if (problem != null)
                    {
                        return BadRequest(problem);
                    }
                    return Ok(await _supporters.HasForeverBadge(characterSlug, foreverRegion));
                }
                return Ok(await _supporters.HasBadge(server, characterName, region, flavor));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while checking the supporter badge for {CharacterName} in {Region}", characterName, region);
                return Ok(false);
            }
        }
    }
    public class GetAltsResponse

    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("realm")]
        public string? Realm { get; set; }

        [JsonPropertyName("classchar")]
        public string? Classchar { get; set; }

        [JsonPropertyName("spec")]
        public string? Spec { get; set; }

        //only on Forever, which lists it in place of the ratings
        [JsonPropertyName("level")]
        public int? Level { get; set; }

        //something about this alt isn't known yet; asking again with wait=true fills it in
        [JsonPropertyName("pending")]
        public bool Pending { get; set; }

        [JsonPropertyName("ratings")]
        public Dictionary<string, int> Ratings { get; set; } = [];


        [JsonPropertyName("soloRatings")]
        public List<SoloRating> SoloRatings { get; set; } = [];

        [JsonPropertyName("previousNames")]
        public List<PreviousCharacterName> PreviousNames { get; set; } = [];
    }
    //one Shuffle or Blitz spec the alt has played
    public class SoloRating
    {
        [JsonPropertyName("slug")]
        public string slug { get; set; } = "";
        [JsonPropertyName("ladder")]
        public string ladder { get; set; } = "";
        [JsonPropertyName("className")]
        public string className { get; set; } = "";
        [JsonPropertyName("specName")]
        public string specName { get; set; } = "";
        [JsonPropertyName("specId")]
        public int specId { get; set; }
        [JsonPropertyName("rating")]
        public int rating { get; set; }
    }
}
