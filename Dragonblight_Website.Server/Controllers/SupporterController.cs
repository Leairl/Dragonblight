using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Dragonblight_Website.Server.Controllers
{
    //a signed-in player's supporter settings: connecting Patreon, and the Twitch channel shown on the home page.
    //Signing in is LFG's Battle.net sign-in.
    [ApiController]
    [Route("api/[controller]")]
    public class SupporterController(SupporterService supporters, PatreonService patreon, ILogger<SupporterController> logger) : ControllerBase
    {
        //the account page of the version the player came from, retail for anything else
        private static string AccountPage(string? flavor)
        {
            if (flavor == "classic" || flavor == "forever")
            {
                return $"/{flavor}/account";
            }
            return "/retail/account";
        }

        private static string PatreonFailed(string? flavor) => AccountPage(flavor) + "?error=patreon";

        private static string TwitchFailed(string? flavor) => AccountPage(flavor) + "?error=twitch";

        //signed out is not an error
        [HttpGet("Me")]
        public async Task<ActionResult<SupporterStatus>> Me()
        {
            return Ok(await supporters.Status(LfgAccountService.UserId(User)));
        }

        //the browser goes here to connect Patreon: it is sent on to Patreon
        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpGet("ConnectPatreon")]
        public IActionResult ConnectPatreon(string? flavor)
        {
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Redirect(PatreonFailed(flavor));
            }
            try
            {
                return Redirect(supporters.StartPatreon(userId.Value, flavor, Response));
            }
            catch (SupporterException)
            {
                return Redirect(PatreonFailed(flavor));
            }
        }

        //Patreon sends the player back here
        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpGet("PatreonCallback")]
        public async Task<IActionResult> PatreonCallback(string? code, string? state)
        {
            //the state starts with the version, see StartState
            var flavor = state?.Split('-')[0];
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Redirect(PatreonFailed(flavor));
            }
            try
            {
                await supporters.CompletePatreon(userId.Value, HttpContext, state, code);
                return Redirect(AccountPage(flavor));
            }
            catch (SupporterException ex)
            {
                logger.LogInformation("Patreon wasn't connected for user {UserId}: {Reason}", userId, ex.Message);
                return Redirect(PatreonFailed(flavor));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Connecting Patreon failed for user {UserId}", userId);
                return Redirect(PatreonFailed(flavor));
            }
        }

        [Authorize]
        [HttpPost("DisconnectPatreon")]
        public Task<ActionResult<SupporterStatus>> DisconnectPatreon()
        {
            return Run(userId => supporters.DisconnectPatreon(userId));
        }

        //supporters only: the browser goes here to say which Twitch channel is theirs, which the home page shows while
        //it is live. It is sent on to Twitch
        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpGet("ConnectTwitch")]
        public async Task<IActionResult> ConnectTwitch(string? flavor)
        {
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Redirect(TwitchFailed(flavor));
            }
            try
            {
                return Redirect(await supporters.StartTwitch(userId.Value, flavor, Response));
            }
            catch (SupporterException)
            {
                return Redirect(TwitchFailed(flavor));
            }
        }

        //Twitch sends the player back here
        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpGet("TwitchCallback")]
        public async Task<IActionResult> TwitchCallback(string? code, string? state)
        {
            //the state starts with the version, see StartState
            var flavor = state?.Split('-')[0];
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Redirect(TwitchFailed(flavor));
            }
            try
            {
                await supporters.CompleteTwitch(userId.Value, HttpContext, state, code);
                return Redirect(AccountPage(flavor));
            }
            catch (SupporterException ex)
            {
                logger.LogInformation("Twitch wasn't connected for user {UserId}: {Reason}", userId, ex.Message);
                return Redirect(TwitchFailed(flavor));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Connecting Twitch failed for user {UserId}", userId);
                return Redirect(TwitchFailed(flavor));
            }
        }

        [Authorize]
        [HttpPost("RemoveTwitch")]
        public Task<ActionResult<SupporterStatus>> RemoveTwitch()
        {
            return Run(userId => supporters.RemoveTwitch(userId));
        }

        //Patreon calls this when someone starts, changes or stops their membership. It is signed with the webhook's
        //secret, over the body exactly as sent.
        [ApiExplorerSettings(IgnoreApi = true)]
        [RequestSizeLimit(1024 * 1024)]
        [HttpPost("PatreonWebhook")]
        public async Task<IActionResult> PatreonWebhook()
        {
            if (!patreon.WebhookAvailable)
            {
                return NotFound();
            }
            using var buffer = new MemoryStream();
            await Request.Body.CopyToAsync(buffer);
            var body = buffer.ToArray();
            if (!patreon.SignatureMatches(body, Request.Headers["X-Patreon-Signature"]))
            {
                logger.LogWarning("A Patreon webhook with a wrong signature was refused");
                return Unauthorized();
            }
            PatreonMembership? membership;
            try
            {
                membership = patreon.ReadWebhook(Request.Headers["X-Patreon-Event"], body);
            }
            catch (System.Text.Json.JsonException)
            {
                return BadRequest();
            }
            if (membership != null)
            {
                await supporters.ApplyWebhook(membership);
            }
            return Ok();
        }

        //runs a change for the signed-in player, then answers with their settings as they are now
        private async Task<ActionResult<SupporterStatus>> Run(Func<long, Task> change)
        {
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Unauthorized();
            }
            try
            {
                await change(userId.Value);
            }
            catch (SupporterException ex)
            {
                return Problem(detail: ex.Message, statusCode: ex.Status);
            }
            return Ok(await supporters.Status(userId));
        }
    }
}
