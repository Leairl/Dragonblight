using Dragonblight_Website.Server.Helpers;
using Dragonblight_Website.Server.Simulation;
using Microsoft.AspNetCore.Mvc;

namespace Dragonblight_Website.Server.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class SimulationController(SimulationService simulations, ILogger<SimulationController> logger) : ControllerBase
    {
        //What the second character's gear is worth on the first one. The first call queues the sim, the same call again
        //says how far along it is. 429 when too many are waiting. With start=false nothing is queued: "ready" says that
        //there is no result yet and one can be asked for.
        [HttpGet("Compare")]
        public async Task<ActionResult<SimulationResponse>> Compare(string region, string server, string characterName,
            string region2, string server2, string characterName2, bool pvp = true, bool start = true)
        {
            region = region.ToLowerInvariant();
            region2 = region2.ToLowerInvariant();
            if (region is not ("us" or "eu") || region2 is not ("us" or "eu"))
            {
                return BadRequest("region must be us or eu");
            }
            if (!simulations.Available)
            {
                return Ok(new SimulationResponse { Status = "unavailable" });
            }
            if (HttpContext.GetGameFlavor() != GameFlavor.Retail)
            {
                return Ok(SimulationResponse.Unsupported(null));
            }
            try
            {
                var left = await simulations.Load(region, server.ToLowerInvariant(), characterName.ToLowerInvariant());
                var right = await simulations.Load(region2, server2.ToLowerInvariant(), characterName2.ToLowerInvariant());
                if (left == null || right == null)
                {
                    return NotFound();
                }
                var address = VisitorAddress.From(Request.Headers, HttpContext.Connection.RemoteIpAddress);
                string? visitor = null;
                if (address != null)
                {
                    visitor = VisitorAddress.Network(address);
                }
                var response = await simulations.Compare(left, right, pvp, visitor, start);
                if (response == null)
                {
                    return StatusCode(429, "Too many sims are waiting. Try again in a few minutes.");
                }
                return Ok(response);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error comparing two characters' damage");
                return StatusCode(500, "An error occurred while processing your request.");
            }
        }
    }
}
