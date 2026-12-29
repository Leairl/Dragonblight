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

        public AltController(ILogger<AltController> logger, IWarcraftRedisProxy warcraftCachedData, LfgCharacterService lfgCharacters, SupporterService supporters)
        {
            _logger = logger;
            _warcraftCachedData = warcraftCachedData;
            _lfgCharacters = lfgCharacters;
            _supporters = supporters;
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

        [HttpGet("GetAlts")]
        public async Task<ActionResult<List<GetAltsResponse>>> GetAlts(string server, string characterName, string region)
        {
            try
            {
                //flavor comes from the X-Game-Flavor header like every other endpoint
                var flavor = HttpContext.GetGameFlavor();
                var key = _warcraftCachedData.ExternalVersionedKey(flavor.KeyPrefix() + "FullAltString" + server.ToLower() + characterName.ToLower() + region);
                var cachedKey = await _warcraftCachedData.GetRedisData<List<GetAltsResponse>>(key);
                if (cachedKey != null && cachedKey.Count != 0)
                {
                    return Ok(await WithoutHidden(cachedKey, server, characterName, region, flavor));
                }
                var season = await _warcraftCachedData.GetSeason(region, flavor);
                server = server.ToLower();
                characterName = characterName.ToLower();
                var ladderBrackets = await _warcraftCachedData.GetLadderBrackets(region, flavor);
                //the account's other characters, as "charactername,server"
                var altInfo = await _warcraftCachedData.GetAlts(server, characterName, region, flavor);
                var altInfos = altInfo.Select(async alt =>
                {

                    var altName = alt.Name.ToLower();
                    var altServer = alt.Realm;
                    //class and spec come out of the summary caches the profile pages already fill
                    var summary = await _warcraftCachedData.GetCharSummary(altServer, altName, region, flavor);

                    if (summary == null || summary.Id != alt.Id)
                    {
                        return null;
                    }
                    var ratingTasks = flavor.Brackets().Select(async bracket =>
                    {
                        return (bracket, await BracketRating(altServer, altName, bracket, region, flavor, season));
                    }).ToList();
                    var specBrackets = ladderBrackets.Where(b => b.SpecName != null && b.ClassName == summary.CharacterClass?.Name);
                    var specBracketTasks = specBrackets.Select(async specBracket =>
                    {
                        var rating = await BracketRating(altServer, altName, specBracket.Slug, region, flavor, season);
                        if (rating > 0)
                        {
                            return new SoloRating
                            {
                                slug = specBracket.Slug,
                                ladder = specBracket.Ladder,
                                className = specBracket.ClassName ?? "",
                                specName = specBracket.SpecName ?? "",
                                specId = specBracket.SpecId ?? 0,
                                rating = rating
                            };
                        }
                        else
                        {
                            return null;
                        }
                    }).ToList();
                    var soloRatings = (await Task.WhenAll(specBracketTasks)).OfType<SoloRating>().ToList();
                    var ratings = (await Task.WhenAll(ratingTasks)).ToDictionary();
                    return new GetAltsResponse
                    {
                        Name = summary?.Name ?? altName,
                        Realm = altServer,
                        Classchar = summary?.CharacterClass?.Name,
                        Ratings = ratings,
                        SoloRatings = soloRatings,
                        PreviousNames = alt.PreviousNames
                    };

                });

                //a character with no alts is an empty list, not a missing character
                var result = (await Task.WhenAll(altInfos)).Where(a => a != null).ToList();
                await _warcraftCachedData.SaveToRedis(key, result, TimeSpan.FromDays(1));
                return Ok(await WithoutHidden(result.OfType<GetAltsResponse>().ToList(), server, characterName, region, flavor));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while fetching alt info for {CharacterName} in {Region}", characterName, region);
                return StatusCode(500, "Internal server error");
            }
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
                return Ok(await _supporters.HasBadge(server, characterName, region, HttpContext.GetGameFlavor()));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while checking the supporter badge for {CharacterName} in {Region}", characterName, region);
                return Ok(false);
            }
        }

        //an unplayed bracket comes back as an empty statistics object, which reads as rating 0
        private async Task<int> BracketRating(string server, string characterName, string bracket, string region, GameFlavor flavor, int season)
        {
            var stats = await _warcraftCachedData.GetPvpBracketRating(server, characterName, bracket, region, flavor);
            if (season == stats?.Season?.Id && stats != null)
            {
                return stats?.Rating ?? 0;
            }
            else
            {
                return 0;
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
