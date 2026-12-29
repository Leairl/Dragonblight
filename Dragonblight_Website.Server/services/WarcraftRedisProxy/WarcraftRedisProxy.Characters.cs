using System.Text;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using StackExchange.Redis;
using YamlDotNet.Core.Tokens;

//A character's profile endpoints: summary, appearance, achievements, equipment, stats and bracket
//ratings. Each comes from Blizzard and is cached, and an empty result is fetched once more in
//case the first call caught Blizzard mid-failure.
partial class WarcraftRedisProxy
{
    // get character summary in redis
    public async Task<CharacterPvpBracketStatistics> GetPvpBracketRating(string server, string characterName, string pvpBracket, string region, GameFlavor flavor)
    {
        //creates unique character key from their server, character name, and region (this will prevent any duplicates)
        var ns = GetProfileRegion(region, flavor);
        var result = await GetBlizzardDataCached<CharacterPvpBracketStatistics>("GetCharacterRating" + server + characterName + pvpBracket + ns, async () =>
        {
            //gets character data from wow api
            //storing into GetCharacter and pulls data with server, characterName, and region
            var GetCharacter = await warcraftClient.GetCharacterPvpBracketStatisticsAsync(server, characterName, pvpBracket, ns, GetRegion(region), GetLocale(region));
            if (GetCharacter != null && GetCharacter.Value != null)
            {
                return GetCharacter.Value;
            }
            return new CharacterPvpBracketStatistics();
        }, TimeSpan.FromHours(2)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        if (result == new CharacterPvpBracketStatistics())
        {
            redis.GetDatabase().KeyDelete(VersionedKey("GetCharacterRating" + server + characterName + pvpBracket + ns));
            result = await GetBlizzardDataCached<CharacterPvpBracketStatistics>("GetCharacterRating" + server + characterName + pvpBracket + ns, async () =>
            {
                //gets character data from wow api
                //storing into GetCharacter and pulls data with server, characterName, and region
                var GetCharacter = await warcraftClient.GetCharacterPvpBracketStatisticsAsync(server, characterName, pvpBracket, ns, GetRegion(region), GetLocale(region));
                if (GetCharacter != null)
                {
                    return GetCharacter.Value;
                }
                return new CharacterPvpBracketStatistics();
            }, TimeSpan.FromHours(2)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        }
        return result;
    }
    //the character's rendered images from blizzard: "avatar" (a small head shot) and "main-raw" (the full body)
    public async Task<CharacterMediaSummary?> GetCharMedia(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        return await GetBlizzardDataCached<CharacterMediaSummary?>("GetCharacterMedia" + server + characterName + ns, async () =>
        {
            var media = await warcraftClient.GetCharacterMediaSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
            return media.Success ? media.Value : null;
        }, TimeSpan.FromDays(1));
    }

    public async Task<CharacterStatisticsSummary> GetCharacterStats(string server, string characterName, string region, GameFlavor flavor)
    {
        //creates unique character key from their server, character name, and region (this will prevent any duplicates)
        var ns = GetProfileRegion(region, flavor);
        var result = await GetBlizzardDataCached<CharacterStatisticsSummary>("GetCharacterStats" + server + characterName + ns, async () =>
        {
            //gets character data from wow api
            //storing into GetCharacter and pulls data with server, characterName, and region
            var GetCharacterStats = await warcraftClient.GetCharacterStatisticsSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
            if (GetCharacterStats != null)
            {
                return GetCharacterStats.Value;
            }
            return new CharacterStatisticsSummary();
        }, TimeSpan.FromHours(6)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        if (result == new CharacterStatisticsSummary())
        {
            redis.GetDatabase().KeyDelete(VersionedKey("GetCharacterStats" + server + characterName + ns));
            result = await GetBlizzardDataCached<CharacterStatisticsSummary>("GetCharacterStats" + server + characterName + ns, async () =>
            {
                //gets character data from wow api
                //storing into GetCharacter and pulls data with server, characterName, and region
                var GetCharacterStats = await warcraftClient.GetCharacterStatisticsSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
                if (GetCharacterStats != null)
                {
                    return GetCharacterStats.Value;
                }
                return new CharacterStatisticsSummary();
            }, TimeSpan.FromHours(6)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        }
        return result;
    }

    public async Task<CharacterProfileSummary> GetCharSummary(string server, string characterName, string region, GameFlavor flavor)
    {
        logger.LogInformation("Getting char summary for" + " " + characterName + " " + server);
        //creates unique character key from their server, character name, and region (this will prevent any duplicates)
        var ns = GetProfileRegion(region, flavor);
        var result = (await FindCharSummary(server, characterName, region, flavor)).Summary;
        if (result == new CharacterProfileSummary())
        {
            redis.GetDatabase().KeyDelete(VersionedKey("GetCharacter" + server + characterName + ns));
            result = await GetBlizzardDataCached<CharacterProfileSummary>("GetCharacter" + server + characterName + ns, async () =>
            {
                //gets character data from wow api
                //storing into GetCharacter and pulls data with server, characterName, and region
                var GetCharacter = await warcraftClient.GetCharacterProfileSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
                if (GetCharacter != null)
                {
                    //call method to insert char name in cache
                    return GetCharacter.Value;
                }
                return new CharacterProfileSummary();
            }, TimeSpan.FromDays(1)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        }
        return result;
    }

    //short, for a character that was just made or is no longer hidden
    private static readonly TimeSpan MissingCharacterFor = TimeSpan.FromMinutes(1);

    //The summary, or why there is none: NotFound is Blizzard saying it has no such profile, which it says for a character
    //that is hidden as well as for one that doesn't exist. False when Blizzard couldn't be reached or answered with an error.
    public async Task<(CharacterProfileSummary? Summary, bool NotFound)> FindCharSummary(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        var key = "GetCharacter" + server + characterName + ns;
        var cached = await GetRedisData<CharacterProfileSummary>(VersionedKey(key));
        if (cached != null)
        {
            return (cached, false);
        }
        var missing = MissingKey("GetCharacter", server, characterName, ns);
        if (await IsMissing(missing))
        {
            return (null, true);
        }
        return await FetchOnce<(CharacterProfileSummary? Summary, bool NotFound)>(key, async () =>
        {
            var response = await warcraftClient.GetCharacterProfileSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
            if (response == null || !response.Success || response.Value == null)
            {
                var notFound = response?.Error?.Code == 404;
                if (notFound)
                {
                    //every part of a profile page asks for it
                    await RememberMissing(missing, MissingCharacterFor);
                }
                return (null, notFound);
            }
            //as Blizzard spells it: this list is kept for good, and the name asked for can be spelled in many ways
            await InsertCacheCharacter(response.Value.Name, response.Value.Realm.Slug, ns, flavor);
            await RecordCharacter(response.Value.Id, response.Value.Name, response.Value.Realm.Slug, region, flavor, true);
            await SaveToRedis(VersionedKey(key), response.Value, TimeSpan.FromDays(1));
            return (response.Value, false);
        });
    }

    // get character summary in redis for character appearance
    public async Task<CharacterAppearanceSummary> GetCharAppearance(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        var result = await GetBlizzardDataCached<CharacterAppearanceSummary>("GetCharacterAppearance" + server + characterName + ns, async () =>
        {
            //gets character data from wow api
            //storing into GetCharacter and pulls data with server, characterName, and region
            var GetCharacter = await warcraftClient.GetCharacterAppearanceSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
            if (GetCharacter != null)
            {
                //call method to insert char name in cache
                return GetCharacter.Value;
            }
            return new CharacterAppearanceSummary();
        }, TimeSpan.FromDays(1)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        if (result == new CharacterAppearanceSummary())
        {
            redis.GetDatabase().KeyDelete(VersionedKey("GetCharacterAppearance" + server + characterName + ns));
            result = await GetBlizzardDataCached<CharacterAppearanceSummary>("GetCharacterAppearance" + server + characterName + ns, async () =>
            {
                //gets character data from wow api
                //storing into GetCharacter and pulls data with server, characterName, and region
                var GetCharacter = await warcraftClient.GetCharacterAppearanceSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
                if (GetCharacter != null)
                {
                    //call method to insert char name in cache
                    return GetCharacter.Value;
                }
                return new CharacterAppearanceSummary();
            }, TimeSpan.FromDays(1)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        }
        return result;
    }
    //Blizzard's achievements payload is 1-4 MB a character, nearly all of it criteria progress and
    //unfinished achievements. Everything that reads it (seasonal PvP titles, the alt list key) only looks
    //at finished achievements' id, name and completion time, so only those are cached.
    private static CharacterAchievementsSummary? SlimAchievements(CharacterAchievementsSummary? full)
    {
        if (full == null)
        {
            return null;
        }
        return new CharacterAchievementsSummary
        {
            Character = full.Character,
            TotalPoints = full.TotalPoints,
            TotalQuantity = full.TotalQuantity,
            Achievements = (full.Achievements ?? [])
                .Where(a => a.CompletedTimestamp != null)
                .Select(a => new AchievementProgress { Id = a.Id, Achievement = a.Achievement, CompletedTimestamp = a.CompletedTimestamp })
                .ToArray(),
        };
    }

    // get character summary in redis for character appearance
    public async Task<CharacterAchievementsSummary> GetCharacterAchievements(string server, string characterName, string region, GameFlavor flavor)
    {
        //the alt list is keyed by the region the caller asked for, so hold on to it before the line
        //below overwrites region with the blizzard namespace
        var ns = GetProfileRegion(region, flavor);
        var result = await GetBlizzardDataCached<CharacterAchievementsSummary>("GetCharacterAchievements" + server + characterName + ns, async () =>
        {
            //gets character data from wow api
            //storing into GetCharacter and pulls data with server, characterName, and region
            var GetCharacter = await warcraftClient.GetCharacterAchievementsSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
            if (GetCharacter != null)
            {
                //call method to insert char name in cache
                return SlimAchievements(GetCharacter.Value)!;
            }
            return new CharacterAchievementsSummary();
        }, TimeSpan.FromDays(1)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        if (result == new CharacterAchievementsSummary())
        {
            redis.GetDatabase().KeyDelete(VersionedKey("GetCharacterAchievements" + server + characterName + ns));
            result = await GetBlizzardDataCached<CharacterAchievementsSummary>("GetCharacterAchievements" + server + characterName + ns, async () =>
            {
                //gets character data from wow api
                //storing into GetCharacter and pulls data with server, characterName, and region
                var GetCharacter = await warcraftClient.GetCharacterAchievementsSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
                if (GetCharacter != null)
                {
                    //call method to insert char name in cache
                    return SlimAchievements(GetCharacter.Value)!;
                }
                return new CharacterAchievementsSummary();
            }, TimeSpan.FromDays(1)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        }
        //every character whose achievements are read joins its account's alt list, so viewing one
        //character is what puts it within reach of the others
        await InsertAltList(server, characterName, region, result, flavor);
        return result;
    }
    //all-time highs from the in-game Statistics tab. Blizzard only keeps them for the arena brackets,
    //not Shuffle, Blitz or RBG. The payload is large, so only the numbers are cached.
    public async Task<Dictionary<string, int>> GetHighestRatings(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        var key = VersionedKey("HighestRatings" + server + characterName + ns);
        var cached = await GetRedisData<Dictionary<string, int>>(key);
        if (cached != null)
        {
            return cached;
        }
        var highest = new Dictionary<string, int>();
        var response = await warcraftClient.GetCharacterAchievementStatisticsAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
        if (response == null || !response.Success)
        {
            //not cached, so a failed call is tried again on the next visit
            return highest;
        }
        //370 and 595 confirmed on Awakenx; 596 is the classic 5v5 id and has not been checked
        var statBrackets = new Dictionary<int, string> { [370] = "2v2", [595] = "3v3", [596] = "5v5" };
        void Collect(Category[]? categories)
        {
            foreach (var category in categories ?? [])
            {
                foreach (var stat in category.Statistics ?? [])
                {
                    if (statBrackets.TryGetValue(stat.Id, out var bracket))
                    {
                        highest[bracket] = (int)stat.Quantity;
                    }
                }
                Collect(category.SubCategories);
            }
        }
        Collect(response.Value.Categories);
        await SaveToRedis(key, highest, TimeSpan.FromHours(2));
        var best = highest.Values.DefaultIfEmpty().Max();
        var character = response.Value.Character;
        if (best > 0 && character?.Name != null && character.Realm?.Slug != null)
        {
            //kept for good, since the search lists the most experienced first, so under the name Blizzard gives it
            await redis.GetDatabase().HashSetAsync(CharacterSearchService.ExperienceKey(flavor), CharacterIndex.Entry(character.Name, character.Realm.Slug, ns), best);
        }
        return highest;
    }
    // get character summary in redis for character equipment
    public async Task<CharacterEquipmentSummary> GetCharEquipment(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        var result = await GetBlizzardDataCached<CharacterEquipmentSummary>("GetCharacterEquipment" + server + characterName + ns, async () =>
        {
            //gets character data from wow api
            //storing into GetCharacter and pulls data with server, characterName, and region
            var GetCharacter = await warcraftClient.GetCharacterEquipmentSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
            if (GetCharacter != null)
            {
                //call method to insert char name in cache
                return GetCharacter.Value;
            }
            return new CharacterEquipmentSummary();
        }, TimeSpan.FromDays(1)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        if (result == new CharacterEquipmentSummary())
        {
            redis.GetDatabase().KeyDelete(VersionedKey("GetCharacterEquipment" + server + characterName + ns));
            result = await GetBlizzardDataCached<CharacterEquipmentSummary>("GetCharacterEquipment" + server + characterName + ns, async () =>
            {
                //gets character data from wow api
                //storing into GetCharacter and pulls data with server, characterName, and region
                var GetCharacter = await warcraftClient.GetCharacterEquipmentSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
                if (GetCharacter != null)
                {
                    //call method to insert char name in cache
                    return GetCharacter.Value;
                }
                return new CharacterEquipmentSummary();
            }, TimeSpan.FromDays(1)); //uses getredisproxy generic type of characterprofilesummer to get profile summary + region from redis
        }
        return result;
    }

    //Forgets everything cached for one character, so the profile's next requests go to Blizzard and
    //come back current. Returns false while the character is on cooldown: a refresh turns every one of
    //those requests into a Blizzard call, so a character can only be refreshed every few minutes.
    public async Task<bool> ClearCharacterCache(string server, string characterName, string region, GameFlavor flavor)
    {
        var db = redis.GetDatabase();
        var profileRegion = GetProfileRegion(region, flavor);
        var profile = await GetRedisData<CharacterProfileSummary>(VersionedKey("GetCharacter" + server + characterName + profileRegion));
        //the realm and name run together like in the keys below, so splitting them in another place meets the same cooldown
        var cooldown = flavor.KeyPrefix() + "RefreshCooldown" + PlainSpelling(server + characterName) + region;
        if (!await db.StringSetAsync(cooldown, "1", RefreshCooldown, When.NotExists))
        {
            return false;
        }
        //and by id, for a spelling Blizzard takes for the same character
        if (profile?.Id > 0 && !await db.StringSetAsync(flavor.KeyPrefix() + "RefreshCooldownId-" + region + "-" + profile.Id, "1", RefreshCooldown, When.NotExists))
        {
            return false;
        }
        var keys = new List<RedisKey>
        {
            VersionedKey("GetCharacter" + server + characterName + profileRegion),
            VersionedKey("GetCharacterAppearance" + server + characterName + profileRegion),
            VersionedKey("GetCharacterAchievements" + server + characterName + profileRegion),
            VersionedKey("GetCharacterEquipment" + server + characterName + profileRegion),
            VersionedKey("GetCharacterStats" + server + characterName + profileRegion),
            VersionedKey("characterSpecSummary" + characterName + server + profileRegion),
            VersionedKey(flavor.KeyPrefix() + "characterSpecName" + characterName + server + region),
            VersionedKey(flavor.KeyPrefix() + "FullAltString" + server + characterName + region),
            MissingKey("GetCharacter", server, characterName, profileRegion)
        };
        //one rating key per bracket, and Shuffle and Blitz have one per spec
        keys.AddRange((await RatingBrackets(region, flavor)).Select(bracket =>
            (RedisKey)VersionedKey("GetCharacterRating" + server + characterName + bracket + profileRegion)));
        await db.KeyDeleteAsync(keys.ToArray());
        return true;
    }

    private static readonly TimeSpan RefreshCooldown = TimeSpan.FromMinutes(5);

    //every bracket a character can have a cached rating in
    private async Task<IEnumerable<string>> RatingBrackets(string region, GameFlavor flavor)
    {
        try
        {
            return flavor.Brackets().Concat((await GetLadderBrackets(region, flavor)).Select(b => b.Slug)).Distinct().ToList();
        }
        catch (Exception ex)
        {
            //the spec ratings then stay until they expire, two hours at most
            logger.LogWarning(ex, "Could not read the ladder brackets for a refresh");
            return flavor.Brackets();
        }
    }

    //"Zul'jin" and "zuljin", "Area 52" and "area-52", and an accent typed apart or not
    private static string PlainSpelling(string text)
        => string.Concat(text.Normalize(NormalizationForm.FormC).ToLowerInvariant().Where(c => char.IsLetterOrDigit(c)));
}
