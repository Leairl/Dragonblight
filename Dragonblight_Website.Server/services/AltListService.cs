using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Controllers;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;

//The alt lists of retail and classic profiles. What is known about each alt is stored by its Blizzard id, so opening
//one character of an account also fills in the lists of the others.
public class AltListService(IWarcraftRedisProxy proxy, GuildRankingService guildRankings, IConnectionMultiplexer redis, IMemoryCache memoryCache,
    LfgCharacterService lfgCharacters, IServiceScopeFactory scopes, ILogger<AltListService> logger)
{
    //Blizzard calls at once for everyone's alt lists together. Its limit of 100 a second is shared with the ladder syncs
    private static readonly SemaphoreSlim VisitorCalls = new(16);
    private static readonly SemaphoreSlim BackgroundCalls = new(4);
    //an alt is brought up to date at most this often
    private static readonly TimeSpan RetryRefresh = TimeSpan.FromMinutes(10);

    private string AltKey(int id, string region, GameFlavor flavor)
        => proxy.ExternalVersionedKey(flavor.KeyPrefix() + "StoredAlt-" + region.ToLowerInvariant() + "-" + id);

    //The account's other characters as visitors may see them, without the ones their owners hid (signed in on the Account
    //page). A hidden character has none, so the link can't be seen from its side either. Everything that names someone's
    //alts goes through here. Read after the caches, so a change shows at once. Null means the account isn't known yet.
    public async Task<List<CharacterIdentity>?> Members(string server, string characterName, string region, GameFlavor flavor, bool wait)
    {
        region = region.ToLowerInvariant();
        //another version's region ("classic-us") would be looked up without its hidden characters
        if (region is not ("us" or "eu" or "kr" or "tw"))
        {
            return [];
        }
        var account = await proxy.GetAltMembers(server, characterName, region, flavor, wait);
        if (account == null)
        {
            return null;
        }
        if (account.Alts.Count == 0)
        {
            return [];
        }
        var hidden = await lfgCharacters.HiddenFromAlts(flavor, region);
        return hidden.Visible(account, server, characterName);
    }

    //the cutoff popup, whose alts name their main, as visitors may see it
    public async Task<EstimateDetail> Visible(EstimateDetail detail, string region, GameFlavor flavor)
    {
        var hidden = await lfgCharacters.HiddenFromAlts(flavor, region.ToLowerInvariant());
        return hidden.Visible(detail);
    }

    //Without wait only what is stored is read, and null means the account isn't known yet. With wait everything that is
    //missing is asked for first. Either way a list that is getting old is shown and brought up to date afterwards.
    public async Task<List<GetAltsResponse>?> Get(string server, string characterName, string region, GameFlavor flavor, bool wait)
    {
        var members = await Members(server, characterName, region, flavor, wait);
        if (members == null)
        {
            return null;
        }
        if (members.Count == 0)
        {
            return [];
        }
        var now = DateTimeOffset.UtcNow;
        var stored = await ReadMany<StoredAlt>(members.Select(m => AltKey(m.Id, region, flavor)));
        var season = await proxy.GetRedisData<int>(proxy.ExternalVersionedKey("GetCurrSeason" + proxy.GetDynamicRegion(region, flavor)));
        var known = new Dictionary<int, StoredAlt>();
        foreach (var alt in stored)
        {
            if (AltRatings.IsUsable(alt, season, now))
            {
                known[alt!.Id] = alt;
            }
        }
        var unknown = members.Where(m => !known.ContainsKey(m.Id)).ToList();
        var stale = members.Where(m => known.ContainsKey(m.Id) && AltRatings.IsStale(known[m.Id], now)).ToList();
        if (wait && unknown.Count > 0)
        {
            foreach (var alt in await Check(unknown, known, region, flavor, VisitorCalls))
            {
                known[alt.Id] = alt;
            }
            unknown = members.Where(m => !known.ContainsKey(m.Id)).ToList();
        }
        //a list with unknown alts is asked for again with wait, which does this
        if (stale.Count > 0 && (wait || unknown.Count == 0))
        {
            RefreshLater(stale, stale.ToDictionary(m => m.Id, m => known[m.Id]), region, flavor);
        }

        //the ladders are only needed where the stored ratings aren't enough
        var ladders = new Dictionary<int, RatedCharacter>();
        var ladderBrackets = new List<LadderBracket>();
        var classes = new Dictionary<int, string>();
        if (unknown.Count > 0 || known.Values.Any(a => now - a.CheckedAt > AltRatings.LadderAfter))
        {
            ladders = await OnLadders(region, flavor);
            ladderBrackets = await proxy.GetRedisData<List<LadderBracket>>(
                proxy.ExternalVersionedKey("getLadderBrackets" + proxy.GetDynamicRegion(region, flavor))) ?? [];
            classes = await CachedClasses(unknown, region, flavor);
        }

        var result = new List<GetAltsResponse>();
        foreach (var member in members)
        {
            known.TryGetValue(member.Id, out var alt);
            if (alt != null && alt.Missing)
            {
                continue;
            }
            ladders.TryGetValue(member.Id, out var ladder);
            var shown = AltRatings.Show(alt, classes.GetValueOrDefault(member.Id) ?? ladder?.ClassName, ladder?.Ratings ?? [], ladderBrackets, now);
            //Blizzard was asked and nothing at all came back
            if (wait && shown.ClassName == null)
            {
                continue;
            }
            result.Add(new GetAltsResponse
            {
                Name = alt?.Name ?? member.Name,
                Realm = member.Realm,
                Classchar = shown.ClassName,
                Ratings = shown.Ratings,
                SoloRatings = shown.SoloRatings.Select(s => new SoloRating
                {
                    slug = s.Slug,
                    ladder = s.Ladder,
                    className = s.ClassName,
                    specName = s.SpecName,
                    specId = s.SpecId,
                    rating = s.Rating
                }).ToList(),
                PreviousNames = member.PreviousNames,
                Pending = shown.Pending
            });
        }
        return result;
    }

    private async Task<T?[]> ReadMany<T>(IEnumerable<string> keys)
    {
        var values = await redis.GetDatabase().StringGetAsync(keys.Select(k => (RedisKey)k).ToArray());
        return values.Select(v => RedisCompression.Unpack<T>(v)).ToArray();
    }

    private async Task<Dictionary<int, RatedCharacter>> OnLadders(string region, GameFlavor flavor)
    {
        try
        {
            return (await guildRankings.Get(region.ToLowerInvariant(), flavor))?.Characters ?? [];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the ladder ratings for the alt lists");
            return [];
        }
    }

    //classes out of the profiles that are still cached
    private async Task<Dictionary<int, string>> CachedClasses(List<CharacterIdentity> alts, string region, GameFlavor flavor)
    {
        var classes = new Dictionary<int, string>();
        if (alts.Count == 0)
        {
            return classes;
        }
        var ns = proxy.GetProfileRegion(region, flavor);
        var profiles = await ReadMany<CharacterProfileSummary>(alts.Select(a => proxy.ExternalVersionedKey("GetCharacter" + a.Realm + a.Name.ToLower() + ns)));
        for (var i = 0; i < alts.Count; i++)
        {
            var className = profiles[i]?.CharacterClass?.Name;
            if (className != null && profiles[i]!.Id == alts[i].Id)
            {
                classes[alts[i].Id] = className;
            }
        }
        return classes;
    }

    //asks Blizzard about each alt and stores the answers. An alt it couldn't answer for is left out
    private async Task<List<StoredAlt>> Check(List<CharacterIdentity> alts, IReadOnlyDictionary<int, StoredAlt> before, string region, GameFlavor flavor, SemaphoreSlim calls)
    {
        var season = await proxy.GetSeason(region, flavor);
        var ladderBrackets = await proxy.GetLadderBrackets(region, flavor);
        var ladders = await OnLadders(region, flavor);
        var checks = alts.Select(async alt =>
        {
            var key = AltKey(alt.Id, region, flavor);
            try
            {
                //two characters of one account opened together share the calls
                return await WarcraftRedisProxy.FetchOnce(key, async () =>
                {
                    ladders.TryGetValue(alt.Id, out var ladder);
                    var checkedAlt = await CheckOne(alt, before.GetValueOrDefault(alt.Id), ladder?.Ratings ?? [], season, ladderBrackets, region, flavor, calls);
                    if (checkedAlt != null && !checkedAlt.Incomplete)
                    {
                        await proxy.SaveToRedis(key, checkedAlt, AltRatings.Kept);
                    }
                    return checkedAlt;
                });
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not check alt {CharacterName} on {Server}", alt.Name, alt.Realm);
                return null;
            }
        });
        return (await Task.WhenAll(checks)).OfType<StoredAlt>().ToList();
    }

    //null when Blizzard couldn't answer
    private async Task<StoredAlt?> CheckOne(CharacterIdentity alt, StoredAlt? before, List<GuildRating> onLadders, int season,
        List<LadderBracket> ladderBrackets, string region, GameFlavor flavor, SemaphoreSlim calls)
    {
        var name = alt.Name.ToLower();
        var pvpCall = Limited(calls, () => proxy.GetPlayedPvpBrackets(alt.Realm, name, region, flavor));
        var shownName = before?.Name ?? alt.Name;
        var className = before?.ClassName;
        //a character keeps its class, so its profile is only needed once, and to tell a deleted character
        //from one without PvP
        if (className == null || (await pvpCall).NotFound)
        {
            className = null;
            var summary = await Limited(calls, () => proxy.GetCharSummary(alt.Realm, name, region, flavor));
            if (summary != null && summary.Id == alt.Id)
            {
                shownName = summary.Name ?? alt.Name;
                className = summary.CharacterClass?.Name;
            }
        }
        var pvp = await pvpCall;
        var missing = new StoredAlt { Id = alt.Id, Name = shownName, Realm = alt.Realm, Season = season, CheckedAt = DateTimeOffset.UtcNow, Missing = true };
        //the name belongs to another character now
        if (pvp.CharacterId != 0 && pvp.CharacterId != alt.Id)
        {
            return missing;
        }
        if (className == null)
        {
            if (pvp.NotFound)
            {
                return missing;
            }
            return null;
        }

        var specBrackets = AltRatings.SpecBrackets(ladderBrackets, className);
        var asked = AltRatings.BracketsToAsk(pvp.Played, flavor.Brackets(), specBrackets, onLadders);
        var answers = await Task.WhenAll(asked.Select(async bracket =>
            (Bracket: bracket, Rating: await Limited(calls, () => proxy.GetSeasonRating(alt.Realm, name, bracket, season, region, flavor)))));
        var (ratings, solo) = AltRatings.FromAnswers(answers, flavor.Brackets(), specBrackets);
        return new StoredAlt
        {
            Id = alt.Id,
            Name = shownName,
            Realm = alt.Realm,
            ClassName = className,
            Ratings = ratings,
            SoloRatings = solo,
            Season = season,
            CheckedAt = DateTimeOffset.UtcNow,
            Incomplete = answers.Any(a => a.Rating == null)
        };
    }

    private static async Task<T> Limited<T>(SemaphoreSlim calls, Func<Task<T>> call)
    {
        await calls.WaitAsync();
        try
        {
            return await call();
        }
        finally
        {
            calls.Release();
        }
    }

    //runs after the request that found the list old has ended, once per alt and not again for a while if Blizzard didn't answer
    private void RefreshLater(List<CharacterIdentity> alts, Dictionary<int, StoredAlt> before, string region, GameFlavor flavor)
    {
        var due = new List<CharacterIdentity>();
        foreach (var alt in alts)
        {
            var key = "AltRefresh:" + AltKey(alt.Id, region, flavor);
            if (!memoryCache.TryGetValue(key, out _))
            {
                memoryCache.Set(key, true, RetryRefresh);
                due.Add(alt);
            }
        }
        if (due.Count == 0)
        {
            return;
        }
        _ = Task.Run(async () =>
        {
            //nobody waits for this, so visitors go first
            RateLimitedHttpClient.ForVisitor = false;
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<AltListService>().Check(due, before, region, flavor, BackgroundCalls);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not bring an alt list up to date");
            }
        });
    }
}
