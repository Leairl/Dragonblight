using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Dragonblight_Website.Server.Controllers
{
    //LFG: the board of players looking for arena partners, and a signed-in player's own characters and postings.
    //Everything is for the flavor the request names (retail or MoP Classic); signing in is with Battle.net.
    [ApiController]
    [Route("api/[controller]")]
    public class LfgController(LfgAccountService accounts, LfgCharacterService characters, LfgPostingService postings,
        LfgBlizzardService blizzard, LfgQueueService queue, LfgEmailService email, LfgSession session, IMemoryCache cache, IHostEnvironment environment,
        IWarcraftRedisProxy warcraft, LfgDbContext db, ILogger<LfgController> logger) : ControllerBase
    {
        private static readonly TimeSpan RefreshCooldown = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan ActiveTouch = TimeSpan.FromMinutes(5);

        [HttpGet("Catalog")]
        public ActionResult<LfgCatalogDto> Catalog()
        {
            var game = HttpContext.GetGameFlavor();
            var dto = new LfgCatalogDto
            {
                Available = LfgCatalog.HasLfg(game),
                Regions = LfgCatalog.Regions.ToList(),
                RatingRanges = LfgQueueService.Ranges.ToList(),
                DefaultRatingRange = LfgQueueService.DefaultRange,
                PostingLevel = LfgPostingService.PostingLevel,
            };
            if (dto.Available)
            {
                dto.Classes = LfgCatalog.Classes(game).Select(c => new LfgClassDto
                {
                    Name = c.Name,
                    Color = c.Color,
                    Specs = LfgCatalog.Playable(c).Select(s => new LfgSpecDto { Key = LfgCatalog.SpecKey(c.Name, s.Name), Name = s.Name, Role = s.Role }).ToList(),
                }).ToList();
            }
            return Ok(dto);
        }

        //who is signed in, with their characters and postings in this game; signed out is not an error
        [HttpGet("Me")]
        public async Task<ActionResult<LfgMeDto>> Me()
        {
            return Ok(await Describe(LfgAccountService.UserId(User)));
        }

        [HttpGet("Board")]
        //filter: the classes and specs to show, as the rankings' class filter sends them: "Mage" for every Mage spec,
        //"Priest:Discipline" for one spec; nothing shows everyone
        //dps: melee and ranged together; search: a character's name or realm (or BattleTag, signed in); active: posters
        //who used the site in the last day
        public async Task<ActionResult<LfgBoardDto>> Board(LfgBracket? bracket, LfgRole? role, string? region, [FromQuery] string[]? filter,
            int? minRating, string? search, bool dps = false, bool active = false, LfgBoardSort sort = LfgBoardSort.Newest, int page = 1, int pageSize = 25)
        {
            var game = HttpContext.GetGameFlavor();
            if (!LfgCatalog.HasLfg(game))
            {
                return Ok(new LfgBoardDto());
            }
            var viewer = LfgAccountService.UserId(User);
            return Ok(await postings.Board(game, bracket, role, dps, region, filter, minRating, search, active, sort, page, pageSize, viewer));
        }

        //rank icons are retail's; MoP Classic's titles come from the ladder's cutoffs
        private async Task<Dictionary<string, string>> TierIcons(GameFlavor game, string region)
        {
            if (game != GameFlavor.Retail)
            {
                return [];
            }
            return await blizzard.TierIcons(region);
        }

        //the board's player card: one open posting, with this season's record in each bracket from Blizzard
        [HttpGet("Player")]
        public async Task<ActionResult<LfgPlayerDto>> Player(long id)
        {
            var game = HttpContext.GetGameFlavor();
            var viewer = LfgAccountService.UserId(User);
            if (id == LfgBlizzardService.ExampleId)
            {
                var example = await blizzard.Example(game);
                var exampleDto = await postings.ExampleDto(game, viewer);
                if (example == null || exampleDto == null)
                {
                    return Problem(detail: "There's no example right now.", statusCode: 404);
                }
                var c = example.Character;
                var (exampleRecords, exampleFaction) = await blizzard.Records(c, new ClassBest(c.Best2v2, c.Best3v3, c.Best5v5), exampleDto.Spec);
                return Ok(new LfgPlayerDto { Posting = exampleDto, Records = exampleRecords, Faction = exampleFaction, TierIcons = await TierIcons(game, c.Region), Gear = await blizzard.Gear(c) });
            }
            var posting = await postings.One(game, id, viewer);
            if (posting == null)
            {
                return Problem(detail: "That posting is closed.", statusCode: 404);
            }
            var row = await db.Characters.AsNoTracking().FirstAsync(c => c.Id == posting.Character.Id);
            var best = new ClassBest(posting.Character.Best2v2, posting.Character.Best3v3, posting.Character.Best5v5);
            var (records, faction) = await blizzard.Records(row, best, posting.Spec);
            return Ok(new LfgPlayerDto { Posting = posting, Records = records, Faction = faction, TierIcons = await TierIcons(game, row.Region), Gear = await blizzard.Gear(row) });
        }

        //reads the player's characters' ratings from Blizzard again. New or removed characters need a new sign-in,
        //since only the player's own token can list the account.
        [Authorize]
        [HttpPost("RefreshRatings")]
        public Task<ActionResult<LfgMeDto>> RefreshRatings()
        {
            return Run(async (userId, game) =>
            {
                var key = $"lfg-refresh:{userId}:{game}";
                if (cache.TryGetValue(key, out _))
                {
                    throw new LfgException("Ratings were just refreshed. Try again in a few minutes.");
                }
                cache.Set(key, true, RefreshCooldown);
                await blizzard.RefreshRatings(userId, game);
            });
        }

        [Authorize]
        [HttpPost("CreatePosting")]
        public Task<ActionResult<LfgMeDto>> CreatePosting(CreateLfgPostingRequest request)
        {
            return Run(async (userId, game) => await postings.Create(userId, game, request));
        }

        [Authorize]
        [HttpPost("ClosePosting")]
        public Task<ActionResult<LfgMeDto>> ClosePosting(LfgIdRequest request)
        {
            return Run(async (userId, game) =>
            {
                //closed first, so it can't be queued again in between; a formed group stays
                await postings.Close(userId, request.Id);
                await queue.LeaveForPosting(userId, request.Id);
            });
        }

        //joins the queue with one of the player's open postings
        [Authorize]
        [HttpPost("Queue")]
        public Task<ActionResult<LfgMeDto>> Queue(LfgQueueRequest request)
        {
            return Run(async (userId, game) => await queue.Enqueue(userId, game, request.PostingId, request.RatingRange));
        }

        [Authorize]
        [HttpPost("SetQueueRange")]
        public Task<ActionResult<LfgMeDto>> SetQueueRange(LfgQueueRangeRequest request)
        {
            return Run(async (userId, game) => await queue.SetRange(userId, request.Id, request.RatingRange));
        }

        //leaves the queue, or declines a group still forming
        [Authorize]
        [HttpPost("LeaveQueue")]
        public Task<ActionResult<LfgMeDto>> LeaveQueue(LfgIdRequest request)
        {
            return Run(async (userId, game) => await queue.Leave(userId, request.Id));
        }

        [Authorize]
        [HttpGet("Group")]
        public Task<ActionResult<LfgGroupDto>> Group(long id)
        {
            return RunGroup(userId => queue.Group(id, userId));
        }

        [Authorize]
        [HttpPost("RespondToGroup")]
        public Task<ActionResult<LfgGroupDto>> RespondToGroup(LfgGroupRespondRequest request)
        {
            return RunGroup(userId => queue.Respond(userId, request.GroupId, request.Accept));
        }

        //declines a group still forming, or ends a formed one
        [Authorize]
        [HttpPost("CloseGroup")]
        public Task<ActionResult<LfgGroupDto>> CloseGroup(LfgIdRequest request)
        {
            return RunGroup(userId => queue.Close(userId, request.Id));
        }

        [Authorize]
        [HttpPost("SetGroupDiscord")]
        public Task<ActionResult<LfgGroupDto>> SetGroupDiscord(LfgGroupDiscordRequest request)
        {
            return RunGroup(userId => queue.SetDiscord(userId, request));
        }

        [Authorize]
        [HttpGet("GroupMessages")]
        public Task<ActionResult<List<LfgGroupMessageDto>>> GroupMessages(long id)
        {
            return RunGroup(userId => queue.Messages(userId, id));
        }

        [Authorize]
        [HttpPost("PostGroupMessage")]
        public Task<ActionResult<List<LfgGroupMessageDto>>> PostGroupMessage(LfgGroupMessageRequest request)
        {
            return RunGroup(userId => queue.PostMessage(userId, request));
        }

        //shows or hides one of the player's characters on the profiles' alt lists
        [Authorize]
        [HttpPost("SetAltVisibility")]
        public Task<ActionResult<LfgMeDto>> SetAltVisibility(LfgAltVisibilityRequest request)
        {
            return Run(lfgOnly: false, change: async (userId, game) => await characters.SetHiddenFromAlts(userId, game, request.Id, request.Hidden));
        }

        //the portraits of the player's characters in every game (retail, MoP Classic, Forever), to pick a profile icon
        //from; each game's highest level first
        [Authorize]
        [HttpGet("AvatarChoices")]
        public async Task<ActionResult<List<LfgAvatarChoiceDto>>> AvatarChoices()
        {
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Ok(new List<LfgAvatarChoiceDto>());
            }
            var games = new[] { GameFlavor.Retail, GameFlavor.MistsClassic, GameFlavor.Forever };
            var list = new List<LfgCharacter>();
            foreach (var game in games)
            {
                list.AddRange((await characters.Characters(userId.Value, game)).OrderByDescending(c => c.Level).ThenBy(c => c.Name).Take(40));
            }
            var found = await Task.WhenAll(list.Select(async c => (c, await Portrait(c))));
            return Ok(found.Where(x => x.Item2 != null).Select(x => new LfgAvatarChoiceDto
            {
                Game = GameSegment(x.c.Game),
                CharacterId = x.c.Id,
                Name = x.c.Name,
                ClassName = x.c.ClassName,
                AvatarUrl = x.Item2!,
            }).ToList());
        }

        private static string GameSegment(GameFlavor game)
        {
            return LfgCatalog.FlavorSegment(game);
        }

        //uses one of the player's characters' portrait as their profile icon; id 0 goes back to no icon
        [Authorize]
        [HttpPost("SetAvatar")]
        public Task<ActionResult<LfgMeDto>> SetAvatar(LfgIdRequest request)
        {
            return Run(lfgOnly: false, change: async (userId, game) =>
            {
                string? url = null;
                if (request.Id != 0)
                {
                    var character = await characters.OwnAnyGame(userId, request.Id);
                    url = await Portrait(character);
                    if (url == null)
                    {
                        throw new LfgException("Blizzard has no portrait for that character right now. Try another one.");
                    }
                }
                var user = await db.Users.FirstAsync(u => u.Id == userId);
                user.AvatarUrl = url;
                await db.SaveChangesAsync();
            });
        }

        //the character's small Blizzard portrait ("avatar"), or null when Blizzard has none
        private async Task<string?> Portrait(LfgCharacter c)
        {
            try
            {
                //Forever characters are looked up by their slug, kept in RealmSlug
                ArgentPonyWarcraftClient.CharacterMediaSummary? media;
                if (c.Game == GameFlavor.Forever)
                {
                    media = await warcraft.GetForeverMedia(c.RealmSlug, c.Region);
                }
                else
                {
                    media = await warcraft.GetCharMedia(c.RealmSlug, c.Name.ToLowerInvariant(), c.Region, c.Game);
                }
                var asset = media?.Assets?.FirstOrDefault(a => a.Key == "avatar");
                return asset?.Value?.ToString();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No portrait for LFG character {CharacterId}", c.Id);
                return null;
            }
        }

        //sends a confirmation link to the address match emails should go to
        [Authorize]
        [HttpPost("SetEmail")]
        public Task<ActionResult<LfgMeDto>> SetEmail(LfgEmailRequest request)
        {
            return Run(lfgOnly: false, change: async (userId, game) => await email.SetEmail(userId, request.Email));
        }

        [Authorize]
        [HttpPost("RemoveEmail")]
        public Task<ActionResult<LfgMeDto>> RemoveEmail()
        {
            return Run(lfgOnly: false, change: async (userId, game) => await email.RemoveEmail(userId));
        }

        //the button on the page the confirmation email links to; anyone with the link can use it, signed in or not
        [HttpPost("ConfirmEmail")]
        public async Task<ActionResult<LfgMeDto>> ConfirmEmail(LfgConfirmEmailRequest request)
        {
            if (!await email.Confirm(request.Token))
            {
                return Problem(detail: "That link expired or was already used.", statusCode: 400);
            }
            return Ok(await Describe(LfgAccountService.UserId(User)));
        }

        //emails sent before the page had the button link here. Opening a link confirms nothing, since mail scanners
        //open them too
        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpGet("ConfirmEmail")]
        public IActionResult ConfirmEmailLink(string? token)
        {
            Response.Headers["Referrer-Policy"] = "no-referrer";
            Response.Headers.CacheControl = "no-store";
            return Redirect(LfgEmailService.ConfirmPage(token ?? ""));
        }

        [HttpPost("SignOut")]
        public async Task<ActionResult<LfgMeDto>> SignOutOfLfg()
        {
            await HttpContext.SignOutAsync(LfgAccountService.Scheme);
            LfgSession.DropOldCookie(HttpContext);
            return Ok(new LfgMeDto());
        }

        //signs the player out in every browser they are signed in with
        [Authorize]
        [HttpPost("SignOutEverywhere")]
        public async Task<ActionResult<LfgMeDto>> SignOutEverywhere()
        {
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Unauthorized();
            }
            await session.SignOutEverywhere(userId.Value);
            return await SignOutOfLfg();
        }

        //the browser goes here to sign in: it is sent on to Battle.net
        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpGet("BattleNetSignIn")]
        public IActionResult BattleNetSignIn()
        {
            var game = HttpContext.GetGameFlavor();
            var flavor = Request.Query["flavor"].ToString();
            if (flavor == "retail")
            {
                game = GameFlavor.Retail;
            }
            if (flavor == "classic")
            {
                game = GameFlavor.MistsClassic;
            }
            if (flavor == "forever")
            {
                game = GameFlavor.Forever;
            }
            //only the site's own pages, so the link can't send players somewhere else
            var page = "lfg";
            if (Request.Query["return"].ToString() == "account")
            {
                page = "account";
            }
            try
            {
                return Redirect(accounts.StartSignIn(game, page, Response));
            }
            catch (LfgSignInException ex)
            {
                return Redirect(Page(game, page, ex.Message));
            }
        }

        //Battle.net sends the player back here
        [ApiExplorerSettings(IgnoreApi = true)]
        [HttpGet("BattleNetCallback")]
        public async Task<IActionResult> BattleNetCallback(string? code, string? state, string? error)
        {
            var game = GameFlavor.Retail;
            if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state))
            {
                //the player cancelled on Battle.net's page, or it sent nothing usable
                return Redirect(LfgPage(game, "sign-in-cancelled"));
            }
            try
            {
                var (started, warning) = await accounts.CompleteSignIn(HttpContext, state, code);
                return Redirect(Page(started.Flavor, started.Page, warning));
            }
            catch (LfgSignInException ex)
            {
                return Redirect(LfgPage(game, ex.Message));
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Battle.net sign-in failed");
                return Redirect(LfgPage(game, "sign-in-failed"));
            }
        }

        //only on a local development run: signs in as a made-up player, so LFG can be tried without Battle.net.
        //A character named in the request is read from Blizzard and stands in for the account's characters.
        //only on a local development run: a found group with two made-up players, to see the group page
        [Authorize]
        [HttpPost("DevTestMatch")]
        public async Task<ActionResult<LfgIdRequest>> DevTestMatch()
        {
            if (!environment.IsDevelopment())
            {
                return NotFound();
            }
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Unauthorized();
            }
            try
            {
                return Ok(new LfgIdRequest { Id = await queue.DevTestMatch(userId.Value, HttpContext.GetGameFlavor()) });
            }
            catch (LfgException ex)
            {
                return Problem(detail: ex.Message, statusCode: 400);
            }
        }

        [HttpPost("DevSignIn")]
        public async Task<ActionResult<LfgMeDto>> DevSignIn(LfgDevSignInRequest request)
        {
            if (!environment.IsDevelopment())
            {
                return NotFound();
            }
            //negative ids never clash with real Battle.net accounts
            var fakeId = -Math.Abs((long)request.BattleTag.ToLowerInvariant().GetHashCode()) - 1;
            var user = await accounts.Upsert(fakeId, request.BattleTag);
            await LfgAccountService.SignIn(HttpContext, user);
            if (!string.IsNullOrWhiteSpace(request.CharacterName) && !string.IsNullOrWhiteSpace(request.Realm))
            {
                var game = HttpContext.GetGameFlavor();
                var region = (request.Region ?? "us").Trim().ToLowerInvariant();
                if (!LfgCatalog.HasLfg(game) || !LfgCatalog.ValidRegion(region))
                {
                    return Problem(detail: "Pick US, EU, KR or TW, on retail or MoP Classic.", statusCode: 400);
                }
                if (!await blizzard.ImportOne(user.Id, game, region, request.Realm, request.CharacterName.Trim()))
                {
                    return Problem(detail: "Blizzard doesn't know that character.", statusCode: 400);
                }
            }
            return Ok(await Describe(user.Id));
        }

        private static string LfgPage(GameFlavor game, string? error)
        {
            return Page(game, "lfg", error);
        }

        //error: a code the page has the text for
        private static string Page(GameFlavor game, string page, string? error)
        {
            var url = $"/{LfgCatalog.FlavorSegment(game)}/{page}";
            if (error != null)
            {
                url += "?error=" + Uri.EscapeDataString(error);
            }
            return url;
        }

        //runs a change for the signed-in player in this game, then answers with their LFG as it is now
        private Task<ActionResult<LfgMeDto>> Run(Func<long, GameFlavor, Task> change)
        {
            return Run(true, change);
        }

        //lfgOnly false: an account change (profile icon, email) that the Forever site makes too
        private async Task<ActionResult<LfgMeDto>> Run(bool lfgOnly, Func<long, GameFlavor, Task> change)
        {
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Unauthorized();
            }
            var game = HttpContext.GetGameFlavor();
            if (lfgOnly && !LfgCatalog.HasLfg(game))
            {
                return Problem(detail: "LFG is on retail and MoP Classic.", statusCode: 400);
            }
            try
            {
                await change(userId.Value, game);
            }
            catch (LfgException ex)
            {
                return Problem(detail: ex.Message, statusCode: 400);
            }
            return Ok(await Describe(userId));
        }

        //runs a group action for the signed-in player; groups belong to their members, whatever flavor is shown
        private async Task<ActionResult<T>> RunGroup<T>(Func<long, Task<T>> action)
        {
            var userId = LfgAccountService.UserId(User);
            if (userId == null)
            {
                return Unauthorized();
            }
            try
            {
                return Ok(await action(userId.Value));
            }
            catch (LfgException ex)
            {
                return Problem(detail: ex.Message, statusCode: 400);
            }
        }

        private async Task<LfgMeDto> Describe(long? userId)
        {
            if (userId == null)
            {
                return new LfgMeDto();
            }
            var user = await accounts.Find(userId.Value);
            if (user == null)
            {
                return new LfgMeDto();
            }
            //"active on the site" for the board; written at most every few minutes, though this is polled
            var now = DateTimeOffset.UtcNow;
            if (now - user.LastActiveAt > ActiveTouch)
            {
                await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.LastActiveAt, now));
            }
            var game = HttpContext.GetGameFlavor();
            var dto = new LfgMeDto
            {
                SignedIn = true,
                BattleTag = user.BattleTag,
                Queue = await queue.Mine(user.Id),
                Email = user.Email,
                PendingEmail = user.PendingEmail,
                EmailAvailable = email.Available,
                AvatarUrl = user.AvatarUrl,
            };
            //Forever's are for the account page's alt list switches
            var xp = await characters.Experience(game, [user.Id]);
            dto.Characters = (await characters.Characters(user.Id, game)).Select(c => LfgCharacterService.ToDto(c, xp, user.Id)).ToList();
            if (LfgCatalog.HasLfg(game))
            {
                dto.Postings = await postings.Mine(user.Id, game);
            }
            return dto;
        }
    }
}
