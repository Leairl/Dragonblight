using Dragonblight_Website.Server.Helpers;
using Microsoft.AspNetCore.Mvc;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class ProfileViewController(ProfileViewService views, IWarcraftRedisProxy warcraftCachedData, ILogger<ProfileViewController> logger) : ControllerBase
    {
        private const string VisitorCookie = "dragonblight_visitor";

        //Called when a profile opens: counts the visit and answers with how many there are. A Forever character has no
        //realm; its name is the one in the profile's address.
        [HttpPost("View")]
        public async Task<ActionResult<long>> View(string region, string characterName, string? server = null)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            try
            {
                var flavor = HttpContext.GetGameFlavor();
                //only characters that exist are counted
                var characterId = await CharacterId(flavor, region, characterName.ToLowerInvariant(), server?.ToLowerInvariant());
                if (characterId == 0)
                {
                    return NotFound();
                }
                if (VisitorAddress.IsBot(Request.Headers.UserAgent))
                {
                    return Ok(await views.Count(flavor, region, characterId));
                }
                var address = VisitorAddress.From(Request.Headers, HttpContext.Connection.RemoteIpAddress);
                return Ok(await views.View(flavor, region, characterId, Visitor(), address));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error counting a profile view");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }

        private async Task<int> CharacterId(GameFlavor flavor, string region, string characterName, string? server)
        {
            if (flavor == GameFlavor.Forever)
            {
                return (await warcraftCachedData.GetForeverCharacter(characterName, region))?.Id ?? 0;
            }
            if (string.IsNullOrEmpty(server))
            {
                return 0;
            }
            return (await warcraftCachedData.GetCharSummary(server, characterName, region, flavor))?.Id ?? 0;
        }

        //A random id that says nothing about the visitor, only that it is the same browser. The address already stops most
        //repeats; this catches a phone moving between wifi and mobile data. It isn't needed for longer than a visit counts.
        private Guid Visitor()
        {
            if (Guid.TryParse(Request.Cookies[VisitorCookie], out var known))
            {
                return known;
            }
            var visitor = Guid.NewGuid();
            Response.Cookies.Append(VisitorCookie, visitor.ToString("N"), new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                MaxAge = ProfileViewService.CountsOnceFor,
                Path = "/api/ProfileView",
            });
            return visitor;
        }
    }
}
