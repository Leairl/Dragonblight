using ArgentPonyWarcraftClient;
using Microsoft.AspNetCore.Mvc;

namespace Dragonblight_Website.Server.Controllers
{
    //Retail and MoP Classic guild pages: the guild and every member of its roster, for the
    //flavor the request is for. Forever guilds are ForeverGuildController's.
    [ApiController]
    [Route("api/[controller]")]
    public class GuildController : ControllerBase
    {
        private readonly ILogger<GuildController> _logger;
        private readonly IWarcraftRedisProxy _warcraftCachedData;

        public GuildController(ILogger<GuildController> logger, IWarcraftRedisProxy warcraftCachedData)
        {
            _logger = logger;
            _warcraftCachedData = warcraftCachedData;
        }

        //a realm or guild slug: letters (accented ones included), digits and hyphens, e.g. "area-52"
        private static bool IsSlug(string slug)
        {
            if (slug.Length == 0 || slug.Length > 64)
            {
                return false;
            }
            foreach (var c in slug)
            {
                if (!char.IsLetterOrDigit(c) && c != '-')
                {
                    return false;
                }
            }
            return true;
        }

        //The guild and its whole roster, sorted by rank (guild master first), then by level and
        //name. Rosters carry class and race ids only, so they are named here. 404 when Blizzard
        //has no such guild.
        [HttpGet("GetGuild")]
        public async Task<ActionResult<GuildPage>> GetGuild(string region, string realmSlug, string guildSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu" && region != "kr" && region != "tw")
            {
                return BadRequest("region must be us, eu, kr or tw");
            }
            realmSlug = realmSlug.ToLowerInvariant();
            guildSlug = guildSlug.ToLowerInvariant();
            if (!IsSlug(realmSlug) || !IsSlug(guildSlug))
            {
                return BadRequest("realmSlug and guildSlug must be slugs");
            }
            var flavor = HttpContext.GetGameFlavor();
            if (flavor == GameFlavor.Forever)
            {
                return BadRequest("Forever guilds are at ForeverGuild/GetGuild");
            }
            try
            {
                var guildTask = _warcraftCachedData.GetGuild(realmSlug, guildSlug, region, flavor);
                var rosterTask = _warcraftCachedData.GetGuildRoster(realmSlug, guildSlug, region, flavor);
                var namesTask = _warcraftCachedData.GetNameLists(region, flavor);
                await Task.WhenAll(guildTask, rosterTask, namesTask);

                var guild = guildTask.Result;
                var roster = rosterTask.Result;
                if (guild == null || roster?.Members == null)
                {
                    return NotFound();
                }
                var names = namesTask.Result ?? new ForeverNameLists();

                var members = roster.Members
                    .Where(m => m.Character != null && !string.IsNullOrEmpty(m.Character.Name))
                    .Select(m =>
                    {
                        var c = m.Character;
                        return new GuildPageMember
                        {
                            Name = c.Name,
                            RealmSlug = c.Realm?.Slug ?? realmSlug,
                            Rank = m.Rank,
                            Level = c.Level,
                            ClassName = NameOf(names.Classes, c.PlayableClass?.Id),
                            RaceName = NameOf(names.Races, c.PlayableRace?.Id),
                        };
                    })
                    .OrderBy(m => m.Rank)
                    .ThenByDescending(m => m.Level)
                    .ThenBy(m => m.Name)
                    .ToList();

                return Ok(new GuildPage
                {
                    Name = guild.Name ?? "",
                    Slug = guildSlug,
                    Region = region,
                    RealmSlug = guild.Realm?.Slug ?? realmSlug,
                    RealmName = guild.Realm?.Name ?? realmSlug,
                    Faction = guild.Faction?.Type ?? "",
                    AchievementPoints = guild.AchievementPoints,
                    Members = members,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting guild {Guild} on {Realm} in {Region}.", guildSlug, realmSlug, region);
                return StatusCode(500);
            }
        }

        private static string NameOf(Dictionary<int, string> names, int? id)
        {
            if (id != null && names.TryGetValue(id.Value, out var name))
            {
                return name;
            }
            return "Unknown";
        }
    }

    public class GuildPage
    {
        public required string Name { get; set; }
        public required string Slug { get; set; }
        public required string Region { get; set; }
        public required string RealmSlug { get; set; }
        public required string RealmName { get; set; }
        //ALLIANCE or HORDE
        public required string Faction { get; set; }
        public int AchievementPoints { get; set; }
        //sorted by rank, then level (highest first), then name
        public required List<GuildPageMember> Members { get; set; }
    }

    public class GuildPageMember
    {
        public required string Name { get; set; }
        public required string RealmSlug { get; set; }
        //0 is the guild master. Blizzard's API gives rank numbers only, not the guild's rank names
        public int Rank { get; set; }
        public int Level { get; set; }
        public required string ClassName { get; set; }
        public required string RaceName { get; set; }
    }
}
