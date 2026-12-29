using ArgentPonyWarcraftClient;
using Microsoft.AspNetCore.Mvc;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SearchController : ControllerBase
    {
        private readonly ILogger<SearchController> _logger;
        private readonly IWarcraftRedisProxy _warcraftCachedData; //underscore is syntax to global variable
        private readonly CharacterSearchService _characterSearch;

        public SearchController(ILogger<SearchController> logger, IWarcraftRedisProxy warcraftCachedData, CharacterSearchService characterSearch)
        {
            _logger = logger;
            _warcraftCachedData = warcraftCachedData; //dependency injection to IWarcraftRedisProxy cs file
            _characterSearch = characterSearch;
        }
        /* 
        Allows a user to do a character search from the Home screen, "Name" or "Name-Realm".
        With a class, and a spec, only characters of it who logged out in that spec: the compare page's search
        */
        [HttpGet("SearchChar")]
        //Iactionresult used when you have action results incoming (200/401/404)
        public async Task<ActionResult<CharacterProfileSummary[]>> SearchChar(string search, int? classId = null, int? specId = null)
        {
            try
            {
                var result = await _characterSearch.Search(search, classId, specId, HttpContext.GetGameFlavor(), _warcraftCachedData);
                return Ok(result.ToArray());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while searching for characters.");
                return StatusCode(500, "An error occurred while processing your request.");
            }

        }
    }
}
