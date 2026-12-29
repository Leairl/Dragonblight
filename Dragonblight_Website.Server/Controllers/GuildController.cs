using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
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
        private readonly GuildRankingService _guildRankings;
        private readonly GuildSpecService _guildSpecs;

        public GuildController(ILogger<GuildController> logger, IWarcraftRedisProxy warcraftCachedData, GuildRankingService guildRankings, GuildSpecService guildSpecs)
        {
            _guildSpecs = guildSpecs;
            _guildRankings = guildRankings;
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
                var ladder = await Ladder(region, flavor);

                var guildKey = (guild.Realm?.Slug ?? realmSlug) + "/" + guildSlug;
                var characters = roster.Members.Where(m => m.Character != null && !string.IsNullOrEmpty(m.Character.Name)).ToList();
                var withoutSpec = characters
                    .Where(m => string.IsNullOrEmpty(SpecOf(ladder, m.Character.Id)))
                    .Select(m => new GuildSpecMember(m.Character.Id, m.Character.Name, m.Character.Realm?.Slug ?? realmSlug, m.Character.Level))
                    .ToList();
                var highestLevel = characters.Select(m => m.Character.Level).DefaultIfEmpty().Max();
                var specs = await _guildSpecs.Get(guildKey, withoutSpec, highestLevel, region, flavor);

                var members = characters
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
                            SpecName = specs.Names.GetValueOrDefault(c.Id) ?? SpecOf(ladder, c.Id),
                            Ratings = RatingsOf(ladder, c.Id),
                        };
                    })
                    .OrderBy(m => m.Rank)
                    .ThenByDescending(m => m.Level)
                    .ThenBy(m => m.Name)
                    .ToList();

                DateTimeOffset? foundedAt = null;
                if (guild.CreatedTimestamp > DateTimeOffset.UnixEpoch)
                {
                    foundedAt = guild.CreatedTimestamp;
                }
                return Ok(new GuildPage
                {
                    Name = guild.Name ?? "",
                    Slug = guildSlug,
                    Region = region,
                    RealmSlug = guild.Realm?.Slug ?? realmSlug,
                    RealmName = guild.Realm?.Name ?? realmSlug,
                    Faction = guild.Faction?.Type ?? "",
                    AchievementPoints = guild.AchievementPoints,
                    FoundedAt = foundedAt,
                    Score = ScoreOf(ladder, guildKey),
                    SpecsPending = specs.Pending,
                    Members = members,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting guild {Guild} on {Realm} in {Region}.", guildSlug, realmSlug, region);
                return StatusCode(500);
            }
        }

        //The guilds of a region by score, or by their average in one bracket
        [HttpGet("GetRankings")]
        public async Task<ActionResult<GuildRankings>> GetRankings(string region, string sort = "score", int skip = 0, int take = 25)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            if (skip < 0 || take < 1 || take > 100)
            {
                return BadRequest("skip must be 0 or more and take 1 to 100");
            }
            var ladder = await Ladder(region, HttpContext.GetGameFlavor());
            if (ladder == null)
            {
                return Ok(new GuildRankings { Guilds = [] });
            }
            var guilds = ladder.Guilds;
            if (sort != "score")
            {
                guilds = ladder.Brackets.GetValueOrDefault(sort) ?? [];
            }
            var shown = guilds.Skip(skip).Take(take).ToList();
            var factions = await Task.WhenAll(shown.Select(g => Faction(g.Guild, region, HttpContext.GetGameFlavor())));
            return Ok(new GuildRankings
            {
                UpdatedAt = ladder.UpdatedAt,
                Total = guilds.Count,
                Guilds = shown.Select((g, i) => new GuildRankingRow
                {
                    Position = skip + i + 1,
                    Name = g.Guild.Name,
                    Slug = g.Guild.Slug,
                    RealmSlug = g.Guild.RealmSlug,
                    RealmName = g.Guild.RealmName,
                    Faction = factions[i],
                    Score = g.Score,
                    Rated = g.Rated,
                    Averages = g.Averages,
                }).ToList(),
            });
        }

        //The guild's own faction. The one in a member's profile is the member's, and guilds can have both
        private async Task<string> Faction(GuildName guild, string region, GameFlavor flavor)
        {
            try
            {
                var found = await _warcraftCachedData.GetGuild(guild.RealmSlug, guild.Slug, region, flavor);
                return found?.Faction?.Type ?? guild.Faction;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not read the faction of {Guild} on {Realm}.", guild.Slug, guild.RealmSlug);
                return guild.Faction;
            }
        }

        //a guild page still opens without the ratings
        private async Task<GuildLadder?> Ladder(string region, GameFlavor flavor)
        {
            try
            {
                return await _guildRankings.Get(region, flavor);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not read the guild rankings of {Region}.", region);
                return null;
            }
        }

        private static string SpecOf(GuildLadder? ladder, int characterId)
        {
            if (ladder != null && ladder.Characters.TryGetValue(characterId, out var character))
            {
                return character.SpecName;
            }
            return "";
        }

        private static List<GuildRating> RatingsOf(GuildLadder? ladder, int characterId)
        {
            if (ladder != null && ladder.Characters.TryGetValue(characterId, out var character))
            {
                return character.Ratings;
            }
            return [];
        }

        private static GuildScore? ScoreOf(GuildLadder? ladder, string key)
        {
            var guild = ladder?.Guilds.Find(g => g.Guild.Key == key);
            if (ladder == null || guild == null)
            {
                return null;
            }
            return new GuildScore
            {
                Score = guild.Score,
                Position = ladder.Guilds.IndexOf(guild) + 1,
                Total = ladder.Guilds.Count,
                Rated = guild.Rated,
                Brackets = guild.Best.Select(b => BracketScore(b.Key, b.Value)).ToList(),
            };
        }

        private static GuildBracketScore BracketScore(string bracket, List<RatedCharacter> players)
        {
            return new GuildBracketScore
            {
                Bracket = bracket,
                Players = players.Select(p =>
                {
                    var rating = GuildScoring.RatingIn(p, bracket)!;
                    return new GuildBracketPlayer { Name = p.Name, RealmSlug = p.RealmSlug, ClassName = p.ClassName, Ladder = rating.Ladder, Rating = rating.Rating };
                }).ToList(),
            };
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
        public DateTimeOffset? FoundedAt { get; set; }
        //null when none of its members are on a ladder
        public GuildScore? Score { get; set; }
        //members' specs are being looked up, so asking again soon gives more of them
        public bool SpecsPending { get; set; }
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
        //"" when it isn't known: not looked up yet, hidden, or below the guild's highest level
        public required string SpecName { get; set; }
        //the best rating in each bracket they are on a ladder of
        public required List<GuildRating> Ratings { get; set; }
    }

    public class GuildScore
    {
        public int Score { get; set; }
        public int Position { get; set; }
        //how many guilds are ranked
        public int Total { get; set; }
        public int Rated { get; set; }
        public required List<GuildBracketScore> Brackets { get; set; }
    }

    public class GuildBracketScore
    {
        public required string Bracket { get; set; }
        //the ten best, alts counted once
        public required List<GuildBracketPlayer> Players { get; set; }
    }

    public class GuildBracketPlayer
    {
        public required string Name { get; set; }
        public required string RealmSlug { get; set; }
        public required string ClassName { get; set; }
        public required string Ladder { get; set; }
        public int Rating { get; set; }
    }

    public class GuildRankings
    {
        //null until the first ranking is made
        public DateTimeOffset? UpdatedAt { get; set; }
        public int Total { get; set; }
        public required List<GuildRankingRow> Guilds { get; set; }
    }

    public class GuildRankingRow
    {
        public int Position { get; set; }
        public required string Name { get; set; }
        public required string Slug { get; set; }
        public required string RealmSlug { get; set; }
        public required string RealmName { get; set; }
        public required string Faction { get; set; }
        public int Score { get; set; }
        public int Rated { get; set; }
        //the average of the three best in a bracket, for the brackets with that many rated
        public required Dictionary<string, int> Averages { get; set; }
    }
}
