using System.Text;
using ArgentPonyWarcraftClient;
using Microsoft.AspNetCore.Mvc;

namespace Dragonblight_Website.Server.Controllers
{
    //WoW: Forever character pages. Kept apart from ProfileController because Forever
    //characters have no realm: they are looked up by region and "name-surname".
    [ApiController]
    [Route("api/[controller]")]
    public partial class ForeverCharacterController : ControllerBase
    {
        private readonly ILogger<ForeverCharacterController> _logger;
        private readonly IWarcraftRedisProxy _warcraftCachedData;
        private readonly ForeverStatsQueue _statsQueue;

        public ForeverCharacterController(ILogger<ForeverCharacterController> logger, IWarcraftRedisProxy warcraftCachedData, ForeverStatsQueue statsQueue)
        {
            _logger = logger;
            _warcraftCachedData = warcraftCachedData;
            _statsQueue = statsQueue;
        }

        //a name, a hyphen and a surname, each made of letters (accented ones included)
        internal static bool IsCharacterSlug(string slug)
        {
            var parts = slug.Split('-');
            if (parts.Length != 2)
            {
                return false;
            }
            foreach (var part in parts)
            {
                if (part.Length == 0 || !part.All(char.IsLetter))
                {
                    return false;
                }
            }
            return true;
        }

        //Everything the Forever character page shows, in one call. Blizzard's API has no profile
        //for some characters its guild rosters and the Armory already show, so when the profile
        //is missing the page gets what the stats crawl last saw of the character in a roster
        //instead. 404 only when there is neither.
        [HttpGet("GetCharacter")]
        public async Task<ActionResult<ForeverCharacterPage>> GetCharacter(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug))
            {
                return BadRequest("characterSlug must be name-surname");
            }
            try
            {
                var profileTask = _warcraftCachedData.GetForeverCharacter(characterSlug, region);
                var equipmentTask = _warcraftCachedData.GetForeverEquipment(characterSlug, region);
                var mediaTask = _warcraftCachedData.GetForeverMedia(characterSlug, region);
                //the talents tab's own data, kept two hours, so the header's spec matches the talents shown and
                //follows a respec; GetForeverSpecName keeps its answer three days for the stats crawl
                var specTask = _warcraftCachedData.GetForeverSpecializations(characterSlug, region);
                await Task.WhenAll(profileTask, equipmentTask, mediaTask, specTask);

                var profile = profileTask.Result;
                if (profile == null)
                {
                    var rosterCharacter = await _warcraftCachedData.GetForeverStatsCharacter(characterSlug, region);
                    if (rosterCharacter == null)
                    {
                        return NotFound();
                    }
                    return Ok(new ForeverCharacterPage
                    {
                        rosterCharacter = rosterCharacter,
                    });
                }
                //found characters become suggestions in the Forever search box. Blizzard finds
                //"lucid-dreamx" for "Lucid Ðreamx" too, so the list records the name as Blizzard
                //spells it rather than as it was typed, or one character would be listed twice
                await _warcraftCachedData.InsertForeverCachedCharacter((profile.Name + "-" + profile.Surname).ToLowerInvariant(), region);
                //their guild joins the stats sample now rather than at the next hourly run, which
                //also lets guildmates Blizzard has no profile for show from the roster right away
                _statsQueue.QueueGuild(region, ForeverStatsService.GuildSlugOf(profile.Guild));
                return Ok(new ForeverCharacterPage
                {
                    profile = profile,
                    equipment = equipmentTask.Result,
                    media = mediaTask.Result,
                    specName = SpecNameOf(specTask.Result),
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever character {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        //The character page's Refresh button: drops the character's cached data so the page reloads it
        //from Blizzard. 429 while the character was refreshed in the last few minutes.
        [HttpPost("RefreshCharacter")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        public async Task<ActionResult> RefreshCharacter(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug))
            {
                return BadRequest("characterSlug must be name-surname");
            }
            try
            {
                var cleared = await _warcraftCachedData.ClearForeverCharacterCache(characterSlug, region);
                if (!cleared)
                {
                    return StatusCode(429, "This character was refreshed recently. Try again in a few minutes.");
                }
                return NoContent();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while refreshing Forever character {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        [HttpGet("GetProfessions")]
        [ProducesResponseType(typeof(CharacterProfessionsSummary), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<CharacterProfessionsSummary>> GetProfessions(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug))
            {
                return BadRequest("characterSlug must be name-surname");
            }
            try
            {
                var result = await _warcraftCachedData.GetForeverProfessions(characterSlug, region);
                if (result == null)
                {
                    return NotFound(new ProblemDetails
                    {
                        Status = StatusCodes.Status404NotFound,
                        Title = "Profession data is not available for this character."
                    });
                }
                CacheCharacterData();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever professions for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        [HttpGet("GetPvpSummary")]
        [ProducesResponseType(typeof(ForeverPvpSummary), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ForeverPvpSummary>> GetPvpSummary(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug))
            {
                return BadRequest("characterSlug must be name-surname");
            }
            try
            {
                var result = await _warcraftCachedData.GetForeverPvpSummary(characterSlug, region);
                if (result == null)
                {
                    return NotFound(new ProblemDetails
                    {
                        Status = StatusCodes.Status404NotFound,
                        Title = "PvP data is not available for this character."
                    });
                }
                CacheCharacterData();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever PvP summary for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        [HttpGet("GetStats")]
        [ProducesResponseType(typeof(ForeverCharacterStatistics), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ForeverCharacterStatistics>> GetStats(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug))
            {
                return BadRequest("characterSlug must be name-surname");
            }
            try
            {
                var result = await _warcraftCachedData.GetForeverCharacterStats(characterSlug, region);
                if (result == null)
                {
                    return NotFound(new ProblemDetails
                    {
                        Status = StatusCodes.Status404NotFound,
                        Title = "Stats are not available for this character."
                    });
                }
                CacheCharacterData();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever stats for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        [HttpGet("GetReputations")]
        [ProducesResponseType(typeof(ForeverReputationsSummary), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ForeverReputationsSummary>> GetReputations(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug))
            {
                return BadRequest("characterSlug must be name-surname");
            }
            try
            {
                var result = await _warcraftCachedData.GetForeverReputations(characterSlug, region);
                if (result == null)
                {
                    return NotFound(new ProblemDetails
                    {
                        Status = StatusCodes.Status404NotFound,
                        Title = "Reputation data is not available for this character."
                    });
                }
                CacheCharacterData();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever reputations for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        [HttpGet("GetAchievements")]
        [ProducesResponseType(typeof(ForeverAchievementsSummary), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ForeverAchievementsSummary>> GetAchievements(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu") return BadRequest("region must be us or eu");
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug)) return BadRequest("characterSlug must be name-surname");
            try
            {
                var result = await _warcraftCachedData.GetForeverAchievements(characterSlug, region);
                if (result == null) return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Achievement data is not available for this character."
                });
                CacheCharacterData();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever achievements for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        //A character's mounts, pets, toys and appearances in one call, with Forever's totals for each.
        //Appearances are the whole account's, not only this character's, and are counted per slot.
        //404 when Blizzard has none of the four for the character.
        [HttpGet("GetCollections")]
        [ProducesResponseType(typeof(ForeverCollectionsPage), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ForeverCollectionsPage>> GetCollections(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu") return BadRequest("region must be us or eu");
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug)) return BadRequest("characterSlug must be name-surname");
            try
            {
                var mountsTask = _warcraftCachedData.GetForeverMounts(characterSlug, region);
                var petsTask = _warcraftCachedData.GetForeverPets(characterSlug, region);
                var toysTask = _warcraftCachedData.GetForeverToys(characterSlug, region);
                var transmogsTask = _warcraftCachedData.GetForeverTransmogs(characterSlug, region);
                var totalsTask = _warcraftCachedData.GetForeverCollectionTotals(region);
                var wornTask = WornItems(characterSlug, region);
                await Task.WhenAll(mountsTask, petsTask, toysTask, transmogsTask, totalsTask, wornTask);
                var (mounts, pets, toys, transmogs) = (mountsTask.Result, petsTask.Result, toysTask.Result, transmogsTask.Result);
                if (mounts == null && pets == null && toys == null && transmogs == null) return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Collection data is not available for this character."
                });
                //the pets also tell which characters share this account
                await _warcraftCachedData.FileForeverPets(characterSlug, region, pets);
                CacheCharacterData();
                return Ok(new ForeverCollectionsPage
                {
                    mounts = mounts?.Mounts?.Where(m => m.Mount != null).OrderBy(m => m.Mount!.Name).ToArray() ?? [],
                    pets = pets?.Pets?.Where(p => p.Species != null).OrderBy(p => p.Species!.Name).ToArray() ?? [],
                    toys = toys?.Toys?.Where(t => t.Toy != null).OrderBy(t => t.Toy!.Name).ToArray() ?? [],
                    unlockedBattlePetSlots = pets?.UnlockedBattlePetSlots,
                    appearanceSlots = await AppearanceSlots(transmogs, wornTask.Result, region),
                    totals = totalsTask.Result,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever collections for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        //The items the character has on, and the ones their transmogs show: looks known to come from that item.
        //Only used to list those first, so the page does without them when they can't be read.
        private async Task<HashSet<int>> WornItems(string characterSlug, string region)
        {
            var worn = new HashSet<int>();
            try
            {
                var equipment = await _warcraftCachedData.GetForeverEquipment(characterSlug, region);
                foreach (var equipped in equipment?.EquippedItems ?? [])
                {
                    if (equipped.Item != null)
                    {
                        worn.Add(equipped.Item.Id);
                    }
                    if (equipped.Transmog?.Item != null)
                    {
                        worn.Add(equipped.Transmog.Item.Id);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Forever equipment of {Slug} in {Region} unavailable for their collections.", characterSlug, region);
            }
            return worn;
        }

        //Blizzard splits some slots that share a name (chest and robe, both "Chest"), so slots are merged
        //by name, in Blizzard's order, listing each appearance once. Every look the account collected is
        //listed, with the items it can have come from. Only those that can't be named and the game's
        //"Hidden Helm"-style items that hide a slot are left out.
        private async Task<ForeverAppearanceSlot[]> AppearanceSlots(ForeverTransmogsCollection? transmogs, HashSet<int> worn, string region)
        {
            var groups = (transmogs?.Slots ?? [])
                .GroupBy(slot => slot.Slot?.Name ?? slot.Slot?.Type ?? "Unknown slot")
                .Select(group => (type: group.First().Slot?.Type ?? "", name: group.Key,
                    ids: group.SelectMany(slot => slot.Appearances ?? []).Select(a => a.Id).Distinct().ToArray()))
                .ToArray();
            var allIds = groups.SelectMany(g => g.ids).Distinct().ToArray();
            var fromSearch = new Dictionary<int, ForeverAppearanceItem[]>();
            try
            {
                fromSearch = await _warcraftCachedData.GetForeverAppearanceItems(allIds, region);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Forever item search unavailable in {Region}; appearances are named from the game file alone.", region);
            }
            //Blizzard has no page for the items the game file can't name, so they are left out rather than asked for
            var items = allIds.ToDictionary(id => id, id => ForeverAppearances.ItemsOf(id, fromSearch.GetValueOrDefault(id) ?? [], worn).Where(item => item.name != null).ToArray());
            return groups.Select(group => (group.type, group.name, ids: group.ids.Where(id => !ForeverAppearances.IsHidden(items[id])).ToArray())).Select(group => new ForeverAppearanceSlot
            {
                type = group.type,
                name = group.name,
                count = group.ids.Length,
                appearances = group.ids.Select(id => new ForeverAppearance { id = id, items = items[id] }).ToArray(),
            }).ToArray();
        }

        public const int MaxCollectionIconBatch = 50;

        //Pictures for a page of collected mounts, pets or toys. Each kind finds its picture differently
        //(a mount's creature render, a pet's own icon, a toy's item icon), so the kind is part of the request.
        [HttpGet("GetCollectionIcons")]
        public async Task<ActionResult<ForeverCollectionIcon[]>> GetCollectionIcons(string region, string kind, [FromQuery] int[] ids)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu") return BadRequest("region must be us or eu");
            Func<int, string, Task<string?>>? lookup = kind switch
            {
                "mount" => _warcraftCachedData.GetForeverMountImage,
                "pet" => _warcraftCachedData.GetForeverPetIcon,
                "toy" => _warcraftCachedData.GetForeverToyIcon,
                "appearance" => _warcraftCachedData.GetForeverAppearanceIcon,
                _ => null,
            };
            if (lookup == null) return BadRequest("kind must be mount, pet, toy or appearance");
            if (ids.Length == 0 || ids.Length > MaxCollectionIconBatch || ids.Any(id => id <= 0))
                return BadRequest($"Provide between 1 and {MaxCollectionIconBatch} positive IDs.");
            try
            {
                var rows = await Task.WhenAll(ids.Distinct().Select(async id =>
                {
                    var icon = lookup(id, region);
                    int? itemId = null;
                    if (kind == "toy")
                    {
                        itemId = await _warcraftCachedData.GetForeverToyItemId(id, region);
                    }
                    return new ForeverCollectionIcon { id = id, icon = await icon, itemId = itemId };
                }));
                CacheStaticRows(rows.All(row => row.icon != null));
                return Ok(rows);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever {Kind} icons in {Region}.", kind, region);
                return StatusCode(500);
            }
        }

        //Legacy Points the character's account has earned, out of every point Forever's achievements
        //award. Blizzard has no Legacy Point endpoint, so this counts completed achievements whose
        //reward is Legacy Points. Points spent, or earned some other way, aren't in the API.
        [HttpGet("GetLegacyPoints")]
        [ProducesResponseType(typeof(ForeverLegacyPoints), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ForeverLegacyPoints>> GetLegacyPoints(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu") return BadRequest("region must be us or eu");
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug)) return BadRequest("characterSlug must be name-surname");
            try
            {
                var achievementsTask = _warcraftCachedData.GetForeverAchievements(characterSlug, region);
                var rewardsTask = _warcraftCachedData.GetForeverLegacyRewards(region);
                await Task.WhenAll(achievementsTask, rewardsTask);
                var achievements = achievementsTask.Result;
                if (achievements == null) return NotFound(new ProblemDetails
                {
                    Status = StatusCodes.Status404NotFound,
                    Title = "Achievement data is not available for this character."
                });
                var rewards = rewardsTask.Result;
                if (rewards == null) throw new HttpRequestException("Forever achievement definitions could not all be read.");
                //the same test the achievements tab uses for "completed"
                var completed = (achievements.Achievements ?? [])
                    .Where(a => a.Criteria?.IsCompleted == true || a.CompletedTimestamp > 0)
                    .Select(a => a.Id > 0 ? a.Id : a.Achievement?.Id ?? 0)
                    .ToHashSet();
                CacheCharacterData();
                return Ok(new ForeverLegacyPoints
                {
                    earned = completed.Sum(id => rewards.GetValueOrDefault(id)),
                    total = rewards.Values.Sum(),
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever Legacy Points for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }

        //Static definitions and icons for a character's whole achievement list. Forever characters report a few
        //dozen, so one request covers them. Cached lookups answer at once; Blizzard calls on a cold cache are
        //throttled process-wide in the proxy, not per request.
        public const int MaxAchievementBatch = 50;

        [HttpGet("GetAchievementDetails")]
        public async Task<ActionResult<ForeverAchievementDetails[]>> GetAchievementDetails(string region, [FromQuery] int[] achievementIds)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu") return BadRequest("region must be us or eu");
            if (achievementIds.Length == 0 || achievementIds.Length > MaxAchievementBatch || achievementIds.Any(id => id <= 0))
                return BadRequest($"Provide between 1 and {MaxAchievementBatch} positive achievement IDs.");
            try
            {
                var rows = await Task.WhenAll(achievementIds.Distinct().Select(async id =>
                {
                    var achievement = _warcraftCachedData.GetForeverAchievement(id, region);
                    var icon = _warcraftCachedData.GetForeverAchievementIcon(id, region);
                    return new ForeverAchievementDetails { id = id, achievement = await achievement, icon = await icon };
                }));
                CacheStaticRows(rows.All(row => row.achievement != null && row.icon != null));
                return Ok(rows);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever achievement details in {Region}.", region);
                return StatusCode(500);
            }
        }

        //The header's spec: null when Blizzard didn't answer, so the page leaves the icon out.
        private static string? SpecNameOf(ForeverSpecializations? specializations)
        {
            if (specializations == null)
            {
                return null;
            }
            return WarcraftRedisProxy.MostPointsTree(specializations);
        }

        //Only the visible page is enriched, ten recipes at a time.
        [HttpGet("GetRecipes")]
        public async Task<ActionResult<ForeverRecipeDetails[]>> GetRecipes(string region, [FromQuery] int[] recipeIds)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            if (recipeIds.Length == 0 || recipeIds.Length > 10 || recipeIds.Any(id => id <= 0))
            {
                return BadRequest("Provide between 1 and 10 positive recipe IDs.");
            }
            try
            {
                var results = await Task.WhenAll(recipeIds.Distinct().Select(async id =>
                {
                    var recipe = _warcraftCachedData.GetForeverRecipe(id, region);
                    var icon = _warcraftCachedData.GetForeverRecipeIcon(id, region);
                    ForeverRecipes.data.TryGetValue(id, out var info);
                    return new ForeverRecipeDetails { id = id, recipe = await recipe, icon = await icon, taughtBy = TaughtBy(info), source = SourceOf(info), sources = info?.sources ?? [] };
                }));
                CacheStaticRows(results.All(row => row.recipe != null && row.icon != null));
                return Ok(results);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever recipes in {Region}.", region);
                return StatusCode(500);
            }
        }

        //Every recipe in one of a character's skill tiers, for the professions tab's "not learned" list:
        //the page takes away the ones the character knows. 404 when Blizzard has no such tier.
        [HttpGet("GetSkillTierRecipes")]
        [ProducesResponseType(typeof(ForeverSkillTierRecipe[]), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
        public async Task<ActionResult<ForeverSkillTierRecipe[]>> GetSkillTierRecipes(string region, int professionId, int skillTierId)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            if (professionId <= 0 || skillTierId <= 0)
            {
                return BadRequest("professionId and skillTierId must be positive");
            }
            try
            {
                var recipes = await _warcraftCachedData.GetForeverSkillTierRecipes(professionId, skillTierId, region);
                if (recipes == null)
                {
                    return NotFound(new ProblemDetails { Status = StatusCodes.Status404NotFound, Title = "Blizzard has no recipe list for this skill tier." });
                }
                CacheStaticRows(true);
                //recipes no one can learn are left out, so they never show as not learned
                var learnable = recipes.Where(recipe => !(ForeverRecipes.data.TryGetValue(recipe.id, out var info) && info.hidden));
                return Ok(learnable.Select(WithRequiredSkill).ToArray());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever skill tier {Profession}/{Tier} recipes in {Region}.", professionId, skillTierId, region);
                return StatusCode(500);
            }
        }

        //The pattern (plans, formula...) that teaches a recipe, with its icon; null for a trainer recipe.
        private static ForeverRecipeItem? TaughtBy(ForeverRecipeInfo? info)
        {
            if (info?.itemId == null)
            {
                return null;
            }
            string? icon = null;
            if (info.itemIcon != "")
            {
                icon = info.itemIcon;
            }
            return new ForeverRecipeItem { id = info.itemId.Value, name = info.itemName, icon = icon };
        }

        //Where a recipe comes from; null when the file doesn't say.
        private static string? SourceOf(ForeverRecipeInfo? info)
        {
            if (info == null || info.source == "")
            {
                return null;
            }
            return info.source;
        }

        //Adds the skill a recipe needs and where it comes from. They come from the file, not the cached tier, so a new file
        //takes effect without waiting for the week-long tier cache to expire.
        private static ForeverSkillTierRecipe WithRequiredSkill(ForeverSkillTierRecipe recipe)
        {
            if (!ForeverRecipes.data.TryGetValue(recipe.id, out var known))
            {
                return recipe;
            }
            return new ForeverSkillTierRecipe
            {
                id = recipe.id,
                name = recipe.name,
                category = recipe.category,
                requiredSkill = known.requiredSkill,
                requiredSkillEstimated = known.estimated,
                source = known.source,
            };
        }

        //Static game data changes with patches, not with play, so a complete answer can sit in the browser and
        //any shared cache for a day. A batch missing a definition or icon is left uncached, since a transient failure
        //looks the same as a missing row, and "Retry details" has to reach the server.
        private void CacheStaticRows(bool complete)
        {
            if (complete)
            {
                Response.Headers.CacheControl = "public, max-age=86400";
            }
        }

        //A character's tabs are cached for two hours on the server; a few minutes in the browser makes a reload or
        //a second tab instant without showing anything older than the server would.
        private void CacheCharacterData()
        {
            Response.Headers.CacheControl = "private, max-age=300";
        }

        //Letters typed with alt codes that have no accent to strip, so RemoveDiacritics leaves
        //them alone, mapped to the plain letters people type instead: "Ðreamx" is found by "dreamx".
        private static readonly Dictionary<char, string> PlainLetters = new()
        {
            ['ð'] = "d", ['đ'] = "d", ['ø'] = "o", ['ł'] = "l", ['ı'] = "i",
            ['æ'] = "ae", ['œ'] = "oe", ['þ'] = "th", ['ß'] = "b",
        };

        //a name reduced to plain lowercase letters: accents stripped, alt-code letters mapped,
        //and any spaces or hyphens between name and surname made a single hyphen
        private static string FoldName(string text)
        {
            var folded = SearchController.RemoveDiacritics(text.Trim().ToLowerInvariant());
            var builder = new StringBuilder(folded.Length);
            foreach (var c in folded)
            {
                if (char.IsWhiteSpace(c) || c == '-')
                {
                    //only the first of a run of separators is kept; the text was trimmed, so a
                    //separator never comes first
                    if (builder.Length > 0 && builder[^1] != '-')
                    {
                        builder.Append('-');
                    }
                }
                else if (PlainLetters.TryGetValue(c, out var plain))
                {
                    builder.Append(plain);
                }
                else
                {
                    builder.Append(c);
                }
            }
            return builder.ToString();
        }

        //Suggestions for the Forever search box: up to 10 characters already looked up whose
        //"name surname" starts with what was typed. Matches the realm search in SearchController,
        //with a space or hyphen between name and surname, and ignores accents and alt-code letters
        //on both sides, so "lucid dreamx" and "Lucid Ðreamx" find the same character.
        [HttpGet("Search")]
        public async Task<ActionResult<ForeverCharacterProfile[]>> Search(string search)
        {
            try
            {
                var typed = FoldName(search);
                if (typed == "")
                {
                    return Ok(Array.Empty<ForeverCharacterProfile>());
                }
                var allCharacters = await _warcraftCachedData.ForeverCachedCharacters();
                var matches = allCharacters
                    .Where(entry => FoldName(entry).StartsWith(typed, StringComparison.Ordinal))
                    .Take(10)
                    .Select(async entry =>
                    {
                        var parts = entry.Split(',');
                        return await _warcraftCachedData.GetForeverCharacter(parts[0], parts[1]);
                    });
                var found = await Task.WhenAll(matches);
                var result = found.Where(p => p != null).Select(p => p!).DistinctBy(p => p.Links?.Self?.Href).ToArray();
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while searching Forever characters for {Search}.", search);
                return StatusCode(500);
            }
        }
    }

    public class ForeverAchievementDetails
    {
        public int id { get; init; }
        public ForeverAchievement? achievement { get; init; }
        public string? icon { get; init; }
    }

    public class ForeverRecipeDetails
    {
        public int id { get; init; }
        //Keep the known recipe visible even when Blizzard has no static details or icon.
        public Recipe? recipe { get; init; }
        public string? icon { get; init; }
        //the pattern (plans, formula...) that teaches the recipe; null when a trainer teaches it
        public ForeverRecipeItem? taughtBy { get; init; }
        //where the recipe comes from: "Vendor: Qia (Winterspring)", "Drop", "Trainer"; null when unknown
        public string? source { get; init; }
        //the same, in parts the page can link to Wowhead; empty when unknown
        public ForeverRecipeSource[] sources { get; init; } = [];
    }

    public class ForeverRecipeItem
    {
        public int id { get; init; }
        public string name { get; init; } = "";
        public string? icon { get; init; }
    }

    public class ForeverCollectionsPage
    {
        //each list is sorted by name and empty, never null, when the character has none
        public ForeverCollectedMount[] mounts { get; init; } = [];
        public ForeverCollectedPet[] pets { get; init; } = [];
        public ForeverCollectedToy[] toys { get; init; } = [];
        public int? unlockedBattlePetSlots { get; init; }
        public ForeverAppearanceSlot[] appearanceSlots { get; init; } = [];
        //null when Forever's game data couldn't be read; the page shows counts without totals then
        public ForeverCollectionTotals? totals { get; init; }
    }

    public class ForeverAppearanceSlot
    {
        public string type { get; init; } = "";
        public string name { get; init; } = "";
        public int count { get; init; }
        public ForeverAppearance[] appearances { get; init; } = [];
    }

    public class ForeverAppearance
    {
        public int id { get; init; }
        //the items it can have come from, likeliest first: Blizzard doesn't say which one the account owns.
        //Empty when none of them has a name.
        public ForeverAppearanceItem[] items { get; init; } = [];
    }

    public class ForeverCollectionIcon
    {
        public int id { get; init; }
        //null when Blizzard has no picture for it, or the lookup failed and will be tried again
        public string? icon { get; init; }
        //a toy's item, for its Wowhead tooltip; null for the other kinds
        public int? itemId { get; init; }
    }

    public class ForeverLegacyPoints
    {
        public int earned { get; init; }
        //every Legacy Point Forever's achievements award
        public int total { get; init; }
    }

    public partial class ForeverCharacterController
    {
        //The talents tab: the character's class's three trees as the game lays them out, and the
        //points in each of the character's talent groups (two with dual spec). 404 when Blizzard
        //has no profile for the character, since the class comes from it.
        [HttpGet("GetTalents")]
        public async Task<ActionResult<ForeverTalentsPage>> GetTalents(string region, string characterSlug)
        {
            region = region.ToLowerInvariant();
            if (region != "us" && region != "eu")
            {
                return BadRequest("region must be us or eu");
            }
            characterSlug = characterSlug.ToLowerInvariant();
            if (characterSlug.Length > 64 || !IsCharacterSlug(characterSlug))
            {
                return BadRequest("characterSlug must be name-surname");
            }
            try
            {
                //the character's talents don't need the class, so they load alongside the profile
                var specializationsTask = _warcraftCachedData.GetForeverSpecializations(characterSlug, region);
                var profile = await _warcraftCachedData.GetForeverCharacter(characterSlug, region);
                if (profile?.CharacterClass == null)
                {
                    await specializationsTask;
                    return NotFound();
                }
                var talentsTask = _warcraftCachedData.GetForeverClassTalents(profile.CharacterClass.Id, region);
                await Task.WhenAll(talentsTask, specializationsTask);

                var page = new ForeverTalentsPage();
                if (talentsTask.Result != null)
                {
                    page.Trees = talentsTask.Result.Trees;
                }
                foreach (var group in specializationsTask.Result?.SpecializationGroups ?? [])
                {
                    var ranks = new Dictionary<int, int>();
                    foreach (var tree in group.Specializations ?? [])
                    {
                        foreach (var talent in tree.Talents ?? [])
                        {
                            if (talent.Talent != null)
                            {
                                ranks[talent.Talent.Id] = talent.TalentRank;
                            }
                        }
                    }
                    page.Groups.Add(new ForeverTalentGroup { IsActive = group.IsActive, Ranks = ranks });
                }
                return Ok(page);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred while getting Forever talents for {Slug} in {Region}.", characterSlug, region);
                return StatusCode(500);
            }
        }
    }

    public class ForeverCharacterPage
    {
        //null when Blizzard's API has no profile for the character; rosterCharacter is set then
        public ForeverCharacterProfile? profile { get; set; }
        //what the stats crawl last saw of the character in a guild roster, sent only when the
        //profile is missing
        public ForeverStatsCharacter? rosterCharacter { get; set; }
        //null when Blizzard returned nothing; the page shows the profile without gear
        public CharacterEquipmentSummary? equipment { get; set; }
        //null while Blizzard's render of a new character is still missing
        public CharacterMediaSummary? media { get; set; }
        //the talent tree with the most points, as Blizzard names it ("Feral Combat"); empty when the
        //character has spent none, null when Blizzard didn't answer
        public string? specName { get; set; }
    }
}
