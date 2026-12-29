using System.Text.Json;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using StackExchange.Redis;

//Estimated cutoffs for the percentage titles: rank one on retail 3v3, Shuffle and Blitz, retail RBG's
//Hero of the Alliance and Horde, and rank one and Gladiator on classic 2v2, 3v3 and 5v5. Recounted after every ladder sync, one spot per battle.net account.
partial class WarcraftRedisProxy
{
    private static string EstimateKey(string ladder, int achievementId, string region, GameFlavor flavor)
        => flavor.KeyPrefix() + "EstimatedCutoff-" + ladder + "-" + achievementId + "-" + region;

    private static string SpotsKey(string ladder, int cutoff, string region, GameFlavor flavor)
        => flavor.KeyPrefix() + "TitleSpots-" + ladder + "-" + cutoff + "-" + region;

    private static string HistoryKey(string ladder, int achievementId, string region, GameFlavor flavor)
        => flavor.KeyPrefix() + "EstimateHistory-" + ladder + "-" + achievementId + "-" + region;

    //rule 1-3: only the titles that are a share of the ladder
    private static bool IsEstimatedTitle(PvpSeasonReward reward, GameFlavor flavor)
    {
        if (IsRetailHeroTitle(reward, flavor))
        {
            return true;
        }
        var seasonal = PvpTitles.SeasonalTitles(reward.Achievement?.Name);
        if (seasonal == null)
        {
            return false;
        }
        var tier = seasonal.Value.tier;
        var type = reward.Bracket?.Type;
        if (flavor == GameFlavor.Retail)
        {
            if (type == "ARENA_3v3" && tier == PvpTitles.Tier.RankOne)
            {
                return true;
            }
            if (type == "SHUFFLE" && tier == PvpTitles.Tier.LegendRankOne)
            {
                return true;
            }
            if (type == "BLITZ" && tier == PvpTitles.Tier.BlitzRankOne)
            {
                return true;
            }
            return false;
        }
        if (type == "ARENA_2v2" || type == "ARENA_3v3" || type == "ARENA_5v5")
        {
            return tier == PvpTitles.Tier.RankOne || tier == PvpTitles.Tier.Gladiator;
        }
        return false;
    }

    //retail RBG's titles, "Hero of the Alliance: Venomous" and "Hero of the Horde: Venomous", which share one ladder and cutoff
    private static bool IsRetailHeroTitle(PvpSeasonReward reward, GameFlavor flavor)
        => flavor == GameFlavor.Retail
            && reward.Bracket?.Type == "BATTLEGROUNDS"
            && (reward.Achievement?.Name ?? "").StartsWith("Hero of the ");

    //classic RBG's title, "[DNT] Hero of the Faction - Season 14". It isn't estimated, only its published cutoff is kept
    private static bool IsClassicHeroTitle(PvpSeasonReward reward, GameFlavor flavor)
        => flavor == GameFlavor.MistsClassic
            && reward.Bracket?.Type == "BATTLEGROUNDS"
            && (reward.Achievement?.Name ?? "").Contains("Hero of the ");

    //the ladder a reward is earned on: 3v3, rbg, or the spec's own Shuffle or Blitz ladder
    public async Task<string> RewardLadder(string bracketType, string region, int? specId, GameFlavor flavor)
    {
        var bracket = bracketType.Replace("ARENA_", "").Replace("BATTLEGROUNDS", "rbg");
        if (bracketType == "SHUFFLE" || bracketType == "BLITZ")
        {
            var spec = await PlayableSpecialization(specId ?? 0, region, flavor);
            bracket = LadderNames.ForSpec(LadderNames.BracketName(bracketType), spec?.PlayableClass?.Name, spec?.Name);
        }
        return bracket;
    }

    //inserts the battle.net account for each character, so alts can be counted under the same account
    // reads from the AltKey redis keys, which are set during the ladder sync
    private async Task<Dictionary<int, string>> GetAccountKeys(List<PvpLeaderboardEntry> entries, string region, GameFlavor flavor)
    {
        var db = redis.GetDatabase();
        var keys = entries
            .Select(e => (RedisKey)AltKeyOf(e.Character.Realm.Slug, e.Character.Name, region, flavor))
            .ToArray();
        var values = await db.StringGetAsync(keys);
        //Keys saved before the name was written this way. They last 2 days, so this can go after the first release with it
        var earlier = await db.StringGetAsync(entries
            .Select(e => (RedisKey)VersionedKey("AltKey" + e.Character.Realm.Slug.ToLowerInvariant() + e.Character.Name.ToLowerInvariant() + region + flavor.KeyPrefix()))
            .ToArray());
        var accounts = new Dictionary<int, string>();
        for (var i = 0; i < entries.Count; i++)
        {
            //value of the altkey is the hash of the battle.net account to find mains and alts under
            var account = "char" + entries[i].Character.Id;
            if (values[i].HasValue)
            {
                account = values[i].ToString();
            }
            else if (earlier[i].HasValue)
            {
                account = earlier[i].ToString();
            }
            accounts[entries[i].Character.Id] = account;
        }
        //accounts here are the hashes of the battle.net accounts, not the characters themselves
        return accounts;
    }
    // finds the number of unique accounts inside the cutoff, including alts
    private async Task<int> GetSpots(string ladder, int cutoff, List<PvpLeaderboardEntry> entries, Dictionary<int, string> accounts, string region, GameFlavor flavor)
    {
        var db = redis.GetDatabase();
        var key = SpotsKey(ladder, cutoff, region, flavor);
        var saved = await db.StringGetAsync(key);
        if (saved.HasValue)
        {
            return (int)saved;
        }
        var seen = new HashSet<string>();
        foreach (var entry in entries.Where(e => e.Rating >= cutoff))
        {
            seen.Add(accounts[entry.Character.Id]);
        }
        if (seen.Count > 0)
        {
            await db.StringSetAsync(key, seen.Count, TimeSpan.FromDays(30));
        }
        return seen.Count;
    }

    // walks the ladder until the number of unique accounts inside the cutoff is reached
    // counting alts and saving the last character's rating and rank
    private static EstimatedCutoff WalkSpots(List<PvpLeaderboardEntry> entries, Dictionary<int, string> accounts, int spots)
    {
        var estimate = new EstimatedCutoff { Spots = spots };
        if (spots == 0)
        {
            return estimate;
        }
        var seen = new HashSet<string>();
        var holders = new Dictionary<string, string>();
        foreach (var entry in entries)
        {
            var account = accounts[entry.Character.Id];
            var isAlt = !seen.Add(account);
            var mainName = "";
            if (isAlt)
            {
                estimate.AltsInside++;
                mainName = holders[account];
            }
            //the last account inside the cutoff sets the rating and rank
            else
            {
                holders[account] = entry.Character.Name;
                estimate.EstimatedRating = entry.Rating;
                estimate.EstimatedRank = entry.Rank;
            }
            //the estimate inside list is used to show the characters that hold the spots, and which are alts of those accounts
            estimate.Inside.Add(new EstimateInsideEntry
            {
                CharacterId = entry.Character.Id,
                Account = account,
                IsAlt = isAlt,
                Name = entry.Character.Name,
                Realm = entry.Character.Realm.Slug,
                Rank = entry.Rank,
                Rating = entry.Rating,
                MainName = mainName
            });
            //cutoff reached, but keep going to count alts of the accounts already inside. stops at the last main and doesnt count alts after
            if (!isAlt && seen.Count == spots)
            {
                break;
            }
        }
        return estimate;
    }

    private static void CompareWithPrevious(EstimatedCutoff estimate, EstimatedCutoff previous)
    {
        estimate.PreviousRank = previous.EstimatedRank;
        estimate.PreviousRating = previous.EstimatedRating;
        //list of character in the previous estimate and the new one, to see which alts entered or left, and which accounts changed holders
        var nowIds = estimate.Inside.Select(i => i.CharacterId).ToHashSet();
        var beforeIds = previous.Inside.Select(i => i.CharacterId).ToHashSet();
        //set of main characters inside the cutoff, to see which accounts entered or left. One id per account, alts are ignored
        var nowHolders = estimate.Inside.Where(i => !i.IsAlt).ToDictionary(i => i.Account, i => i.CharacterId);
        var beforeHolders = previous.Inside.Where(i => !i.IsAlt).ToDictionary(i => i.Account, i => i.CharacterId);

        estimate.AltsLeft = previous.Inside.Count(i => i.IsAlt && !nowIds.Contains(i.CharacterId));
        estimate.AltsEntered = estimate.Inside.Count(i => i.IsAlt && !beforeIds.Contains(i.CharacterId));
        estimate.AccountsEntered = nowHolders.Keys.Count(a => !beforeHolders.ContainsKey(a));
        estimate.AccountsLeft = beforeHolders.Keys.Count(a => !nowHolders.ContainsKey(a));
        //holderreplaced looks at the current sync and says on this entry does it have the same b.net hash, if so save to before. 
        //if before has a different id it just moved one alt to a main
        estimate.HoldersReplaced = nowHolders.Count(h => beforeHolders.TryGetValue(h.Key, out var before) && before != h.Value);
    }

    // shows 300 syncs on the timeline graph at a maximum and expires after 30 days.
    private async Task AddEstimateHistory(EstimatedCutoff estimate, string region, GameFlavor flavor)
    {
        var point = new EstimateHistoryPoint
        {
            Time = DateTimeOffset.UtcNow,
            EstimatedRating = estimate.EstimatedRating,
            EstimatedRank = estimate.EstimatedRank,
            RatingCutoff = estimate.RatingCutoff,
            Spots = estimate.Spots,
            AltsInside = estimate.AltsInside
        };
        await AddHistoryPoint(HistoryKey(estimate.Bracket, estimate.AchievementId, region, flavor), point);
    }

    private async Task AddHistoryPoint(string key, EstimateHistoryPoint point)
    {
        var db = redis.GetDatabase();
        await db.ListRightPushAsync(key, JsonSerializer.Serialize(point));
        await db.ListTrimAsync(key, -300, -1);
        await db.KeyExpireAsync(key, TimeSpan.FromDays(30));
    }

    private async Task<List<EstimateHistoryPoint>> ReadHistory(string key)
    {
        var history = new List<EstimateHistoryPoint>();
        foreach (var point in await redis.GetDatabase().ListRangeAsync(key))
        {
            var parsed = JsonSerializer.Deserialize<EstimateHistoryPoint>(point.ToString());
            if (parsed != null)
            {
                history.Add(parsed);
            }
        }
        return history;
    }

    //how far a title's published cutoff moved in the past day, or null when that isn't known
    public async Task<int?> GetCutoffChange(PvpSeasonReward reward, string region, GameFlavor flavor)
    {
        if (!IsEstimatedTitle(reward, flavor) && !IsClassicHeroTitle(reward, flavor))
        {
            return null;
        }
        var recorded = reward;
        if (reward.Bracket.Type == "BLITZ" || IsRetailHeroTitle(reward, flavor))
        {
            //only the first faction's title is recorded, so the other one reads that history
            var rewards = await GetPvPRewards(region, flavor);
            recorded = rewards?.Rewards?.FirstOrDefault(r => IsEstimatedTitle(r, flavor)
                && r.Bracket.Type == reward.Bracket.Type
                && r.Specialization?.Id == reward.Specialization?.Id
                && r.RatingCutoff == reward.RatingCutoff) ?? reward;
        }
        var ladder = await RewardLadder(reward.Bracket.Type, region, reward.Specialization?.Id, flavor);
        var history = await ReadHistory(HistoryKey(ladder, recorded.Achievement?.Id ?? 0, region, flavor));
        return CutoffHistory.ChangeOverDay(reward.RatingCutoff, history, DateTimeOffset.UtcNow);
    }

    //every saved cutoff of a ladder's titles, with the character's own faction's title where there is one for each
    public async Task<List<TitleCutoffs>> GetTitleCutoffs(string bracketType, int? specId, string? faction, string region, GameFlavor flavor)
    {
        var isSolo = bracketType == "SHUFFLE" || bracketType == "BLITZ";
        var rewards = (await GetPvPRewards(region, flavor))?.Rewards ?? [];
        var ladderRewards = rewards
            .Where(r => r.Bracket?.Type == bracketType && (!isSolo || r.Specialization?.Id == specId))
            .Where(r => IsEstimatedTitle(r, flavor) || IsClassicHeroTitle(r, flavor))
            .ToList();
        if (ladderRewards.Count == 0)
        {
            return [];
        }
        var ladder = await RewardLadder(bracketType, region, specId, flavor);
        var histories = await Task.WhenAll(ladderRewards.Select(r => ReadHistory(HistoryKey(ladder, r.Achievement?.Id ?? 0, region, flavor))));

        var titles = new List<TitleCutoffs>();
        for (var i = 0; i < ladderRewards.Count; i++)
        {
            var rewardFaction = ladderRewards[i].Faction?.Type;
            var history = histories[i];
            if (rewardFaction != null && faction != null)
            {
                if (rewardFaction != faction)
                {
                    continue;
                }
                var other = ladderRewards.FindIndex(r => r.Faction?.Type != null && r.Faction.Type != faction);
                if (other >= 0)
                {
                    history = RatingCutoffs.FillFromOtherFaction(history, histories[other]);
                }
            }
            titles.Add(new TitleCutoffs(RatingCutoffs.CleanTitle(ladderRewards[i].Achievement?.Name), history));
        }
        return titles;
    }

    //with the accounts and hidden characters: AltListService takes those out for visitors
    //historykey holds data for each sync and each point is the data from that bracket at a specific timestamp
    public async Task<EstimateDetail> GetEstimateDetail(string bracket, int achievementId, string region, GameFlavor flavor)
    {
        //reading every profile is slow, so this keeps the result briefly. A sync replaces the estimate, so it can't stay stale for long
        return await GetBlizzardDataCached<EstimateDetail>(
            flavor.KeyPrefix() + "EstimateDetail-" + bracket + "-" + achievementId + "-" + region,
            () => BuildEstimateDetail(bracket, achievementId, region, flavor),
            TimeSpan.FromMinutes(5));
    }
    private async Task<EstimateDetail> BuildEstimateDetail(string bracket, int achievementId, string region, GameFlavor flavor)
    {
        var detail = new EstimateDetail();
        detail.Estimate = await GetRedisData<EstimatedCutoff>(EstimateKey(bracket, achievementId, region, flavor));
        detail.History = await ReadHistory(HistoryKey(bracket, achievementId, region, flavor));
        if (detail.Estimate != null)
        {
            var leaderboard = await GetLeaderboard(region, bracket, flavor);
            var ladder = leaderboard?.Entries?.Where(e => e != null).OrderBy(e => e.Rank).ToList() ?? [];
            var qualified = ladder.Where(e => e.Rating >= detail.Estimate.RatingCutoff).ToList();
            var accounts = await GetAccountKeys(qualified, region, flavor);
            //no spot limit, so the walk marks the alts of everyone above the cutoff without stopping early
            detail.QualifiedAtCutoff = WalkSpots(qualified, accounts, int.MaxValue).Inside;

            //the walk only keeps what the estimate needs, so wins and losses come from the ladder
            var records = ladder.GroupBy(e => e.Character.Id).ToDictionary(g => g.Key, g => g.First().SeasonMatchStatistics);
            var profiles = (await GetPvpLeaderSummaries(bracket, region, flavor))
                .OfType<PvpCharacterSummary>()
                .GroupBy(s => s.PvpEntry.Character.Id)
                .ToDictionary(g => g.Key, g => g.First());
            //the class lists hold the spec a character was in when synced, which is the one the rankings table shows
            var syncedSpecs = new Dictionary<int, string>();
            foreach (var wowClass in await GetPlayableClasses(region, flavor))
            {
                foreach (var classEntry in (await CachedClassCharacters(region, wowClass.Name, bracket, flavor)).OfType<ClassLadderEntry>())
                {
                    if (!string.IsNullOrEmpty(classEntry.Spec))
                    {
                        syncedSpecs.TryAdd(classEntry.Character.Id, classEntry.Spec);
                    }
                }
            }
            foreach (var entry in detail.QualifiedAtCutoff.Concat(detail.Estimate.Inside))
            {
                if (records.TryGetValue(entry.CharacterId, out var record))
                {
                    entry.Won = record.Won;
                    entry.Lost = record.Lost;
                }
                if (profiles.TryGetValue(entry.CharacterId, out var profile))
                {
                    entry.ClassName = profile.charSummary?.CharacterClass?.Name ?? "";
                    entry.RaceName = profile.charSummary?.Race?.Name ?? "";
                    entry.Gender = profile.charSummary?.Gender?.Name ?? "";
                    entry.SpecName = profile.spec;
                    if (string.IsNullOrEmpty(entry.SpecName))
                    {
                        entry.SpecName = profile.charSummary?.ActiveSpec?.Name ?? "";
                    }
                }
                if (syncedSpecs.TryGetValue(entry.CharacterId, out var syncedSpec))
                {
                    entry.SpecName = syncedSpec;
                }
            }
        }
        return detail;
    }

    //runs at the end of a ladder sync, once every character on it is filed under its account
    public async Task UpdateEstimatedCutoffs(string bracket, string region, PvpLeaderboardEntry[] ladder, GameFlavor flavor)
    {
        var rewards = await GetPvPRewards(region, flavor);
        var entries = ladder.Where(e => e != null).OrderBy(e => e.Rank).ToList();
        Dictionary<int, string>? accounts = null;
        var cutoffsDone = new HashSet<int>();
        foreach (var reward in rewards?.Rewards ?? [])
        {
            // only titles we want
            var isHero = IsClassicHeroTitle(reward, flavor);
            if (!isHero && !IsEstimatedTitle(reward, flavor))
            {
                continue;
            }
            // makes sure we are only doing the estimate for that bracket
            if (await RewardLadder(reward.Bracket.Type, region, reward.Specialization?.Id, flavor) != bracket)
            {
                continue;
            }
            if (isHero)
            {
                await AddHistoryPoint(HistoryKey(bracket, reward.Achievement?.Id ?? 0, region, flavor),
                    new EstimateHistoryPoint { Time = DateTimeOffset.UtcNow, RatingCutoff = reward.RatingCutoff });
                continue;
            }
            //blitz and retail RBG list their cutoff once per faction, so we only do one estimate
            if (!cutoffsDone.Add(reward.RatingCutoff))
            {
                continue;
            }
            //makes sure we use the same account dictionary for all rewards
            if (accounts == null)
            {
                accounts = await GetAccountKeys(entries, region, flavor);
            }
            //getting out of blizzards cache
            // so the estimate can be saved for the next sync without having to walk the ladder again
            var spots = await GetSpots(bracket, reward.RatingCutoff, entries, accounts, region, flavor);
            var estimate = WalkSpots(entries, accounts, spots);
            estimate.Title = reward.Achievement?.Name ?? "";
            estimate.Bracket = bracket;
            estimate.RatingCutoff = reward.RatingCutoff;
            estimate.AchievementId = reward.Achievement?.Id ?? 0;

            var key = EstimateKey(bracket, estimate.AchievementId, region, flavor);
            //previous sync's estimate, to compare with the new one and see what changed
            var previous = await GetRedisData<EstimatedCutoff>(key);
            if (previous != null)
            {
                CompareWithPrevious(estimate, previous);
            }
            await SaveToRedis(key, estimate, TimeSpan.FromDays(30));
            await AddEstimateHistory(estimate, region, flavor);
        }
    }

    //every saved estimate for the region, without the inside lists the page doesn't need. Reading them all is slow and
    //they only change with a sync, so the answer is kept for a minute
    public async Task<List<EstimatedCutoff>> GetEstimatedCutoffs(string region, GameFlavor flavor)
        => await KeptInMemory(flavor.KeyPrefix() + "EstimatedCutoffs-" + region, TimeSpan.FromMinutes(1), () => ReadEstimatedCutoffs(region, flavor));

    private async Task<List<EstimatedCutoff>> ReadEstimatedCutoffs(string region, GameFlavor flavor)
    {
        var rewards = await GetPvPRewards(region, flavor);
        var estimates = new List<EstimatedCutoff>();
        foreach (var reward in rewards?.Rewards ?? [])
        {
            if (!IsEstimatedTitle(reward, flavor))
            {
                continue;
            }
            var ladder = await RewardLadder(reward.Bracket.Type, region, reward.Specialization?.Id, flavor);
            //the other faction's Blitz or RBG title was never saved, so it comes back null here
            var estimate = await GetRedisData<EstimatedCutoff>(EstimateKey(ladder, reward.Achievement?.Id ?? 0, region, flavor));
            if (estimate == null)
            {
                continue;
            }
            estimate.Inside = [];
            estimates.Add(estimate);
        }
        return estimates;
    }
}
