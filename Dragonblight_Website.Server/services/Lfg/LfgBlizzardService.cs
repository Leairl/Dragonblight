using ArgentPonyWarcraftClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

//what LFG asks Blizzard: which characters are on the player's account (with the player's own token, wow.profile
//scope, so only at sign-in), and each character's ratings (with the site's own token, so any time):
//  CR: the rating in the 2v2 and 3v3 bracket this season;
//  XP: the in-game statistics "highest 2v2 / 3v3 personal rating". A posting shows the best of these among the
//      account's characters of the same class (see LfgCharacterService.ClassExperience).
//A Blizzard call that fails leaves what was stored before; a character Blizzard doesn't know (404) has no rating.
public class LfgBlizzardService(LfgDbContext db, WarcraftClient warcraft, IMemoryCache cache, IConfiguration config, ILogger<LfgBlizzardService> logger)
{
    //characters below this level can't play arena, so they aren't imported
    public const int MinLevel = 10;
    //the most characters whose ratings are read in one go, highest level first; each costs up to three calls
    public const int MaxChecked = 60;
    private const int Parallel = 8;
    public static readonly GameFlavor[] Games = [GameFlavor.Retail, GameFlavor.MistsClassic];

    //the in-game statistics with each character's all-time highest personal rating (see GetHighestRatings)
    private const int HighestTwos = 370;
    private const int HighestThrees = 595;
    private const int HighestFives = 596;

    //playable_class ids; the class names LfgCatalog uses, whatever language Blizzard answered in
    private static readonly Dictionary<int, string> ClassNames = new()
    {
        [1] = "Warrior", [2] = "Paladin", [3] = "Hunter", [4] = "Rogue", [5] = "Priest", [6] = "Death Knight",
        [7] = "Shaman", [8] = "Mage", [9] = "Warlock", [10] = "Monk", [11] = "Druid", [12] = "Demon Hunter", [13] = "Evoker",
    };

    private record AccountEntry(long BlizzardId, string Name, string RealmName, string RealmSlug, string ClassName, int Level);

    //what Blizzard said about one character's ratings; null means that call failed and the stored value stays
    private record Checked(int? Rating2v2, int? Rating3v3, int? Best2v2, int? Best3v3, int? Best5v5);

    //sign-in: imports the account's characters in both games, every region, then reads their ratings.
    //Returns false when Battle.net couldn't list the characters anywhere.
    public async Task<bool> SyncAccount(long userId, string accessToken)
    {
        var listed = false;
        foreach (var game in Games)
        {
            var regions = LfgCatalog.Regions.ToList();
            var lists = await Task.WhenAll(regions.Select(r => AccountCharacters(accessToken, game, r)));
            var byRegion = new Dictionary<string, List<AccountEntry>>();
            for (var i = 0; i < regions.Count; i++)
            {
                if (lists[i] != null)
                {
                    byRegion[regions[i]] = lists[i]!;
                    listed = true;
                }
            }
            await Store(userId, game, byRegion);
            await RefreshRatings(userId, game);
        }
        await SyncForever(userId, accessToken);
        return listed;
    }

    //the account's WoW: Forever characters, kept as profile icon choices and to hide from alt lists: no ratings
    //and no LFG there.
    //Forever characters have no realm; their slug ("name-surname") is stored as RealmSlug. Best effort: a
    //failure here leaves the Forever list as it was and doesn't fail the sign-in.
    private async Task SyncForever(long userId, string accessToken)
    {
        try
        {
            var regions = LfgCatalog.Regions.ToList();
            var lists = await Task.WhenAll(regions.Select(r => AccountCharacters(accessToken, GameFlavor.Forever, r)));
            var byRegion = new Dictionary<string, List<AccountEntry>>();
            for (var i = 0; i < regions.Count; i++)
            {
                if (lists[i] != null)
                {
                    byRegion[regions[i]] = lists[i]!;
                }
            }
            await Store(userId, GameFlavor.Forever, byRegion);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG Forever characters failed for user {UserId}", userId);
        }
    }

    //only on a local development run: one named character stands in for an account
    public async Task<bool> ImportOne(long userId, GameFlavor game, string region, string realm, string name)
    {
        var slug = LfgCharacterService.Slug(realm);
        var summary = await warcraft.GetCharacterProfileSummaryAsync(slug, name.ToLowerInvariant(), "profile-" + game.NamespaceSegment() + region,
            ToRegion(region), ToLocale(region));
        if (!summary.Success || summary.Value == null)
        {
            return false;
        }
        var c = summary.Value;
        if (!ClassNames.TryGetValue(c.CharacterClass?.Id ?? 0, out var className))
        {
            return false;
        }
        var entry = new AccountEntry(c.Id, c.Name, c.Realm?.Name ?? realm, c.Realm?.Slug ?? slug, className, c.Level);
        await Store(userId, game, new Dictionary<string, List<AccountEntry>> { [region] = [entry] });
        await RefreshRatings(userId, game);
        return true;
    }

    //the characters on the account in one game and region; empty when it has none there, null when the call failed
    private async Task<List<AccountEntry>?> AccountCharacters(string accessToken, GameFlavor game, string region)
    {
        var ns = "profile-" + game.NamespaceSegment() + region;
        try
        {
            var result = await warcraft.GetAccountProfileSummaryAsync(accessToken, ns, ToRegion(region), ToLocale(region));
            if (!result.Success)
            {
                //404: no WoW characters in this region and game
                if (result.Error?.Code == 404)
                {
                    return [];
                }
                logger.LogWarning("LFG account characters failed for {Namespace}: {Code} {Detail}", ns, result.Error?.Code, result.Error?.Detail);
                return null;
            }
            var entries = new List<AccountEntry>();
            foreach (var account in result.Value?.WowAccounts ?? [])
            {
                foreach (var c in account.Characters ?? [])
                {
                    if (game == GameFlavor.Forever)
                    {
                        var forever = ForeverEntry(c);
                        if (forever != null)
                        {
                            entries.Add(forever);
                        }
                        continue;
                    }
                    if (c.Level < MinLevel || c.Realm == null || string.IsNullOrEmpty(c.Name))
                    {
                        continue;
                    }
                    if (!ClassNames.TryGetValue(c.PlayableClass?.Id ?? 0, out var className) || LfgCatalog.Class(game, className) == null)
                    {
                        continue;
                    }
                    entries.Add(new AccountEntry(c.Id, c.Name, c.Realm.Name ?? c.Realm.Slug, c.Realm.Slug, className, c.Level));
                }
            }
            return entries;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG account characters failed for {Namespace}", ns);
            return null;
        }
    }

    //a Forever character from the account list, its slug taken from the end of its profile link
    //(.../profile/wow/character/{slug}?namespace=profile-forever-us); null when it can't be named
    private static AccountEntry? ForeverEntry(AccountCharacter c)
    {
        var href = c.Character?.Href?.ToString();
        if (string.IsNullOrEmpty(href) || string.IsNullOrEmpty(c.Name) || c.Level < MinLevel)
        {
            return null;
        }
        var slug = href.Split('?')[0].TrimEnd('/').Split('/').Last().ToLowerInvariant();
        if (!ClassNames.TryGetValue(c.PlayableClass?.Id ?? 0, out var className))
        {
            return null;
        }
        return new AccountEntry(c.Id, c.Name, c.Realm?.Name ?? "", slug, className, c.Level);
    }

    //makes the player's rows match their account in the regions Blizzard answered for. Characters that left the
    //account are put away with their postings, and so are other players' rows for a character now on this account.
    private async Task Store(long userId, GameFlavor game, Dictionary<string, List<AccountEntry>> byRegion)
    {
        if (byRegion.Count == 0)
        {
            return;
        }
        var now = DateTimeOffset.UtcNow;
        var rows = await db.Characters.Where(c => c.UserId == userId && c.Game == game).ToListAsync();
        var putAway = new List<LfgCharacter>();
        foreach (var (region, entries) in byRegion)
        {
            var ids = entries.Select(e => e.BlizzardId).ToHashSet();
            foreach (var e in entries)
            {
                var row = rows.FirstOrDefault(c => c.Region == region && c.BlizzardId == e.BlizzardId);
                if (row == null)
                {
                    row = new LfgCharacter { UserId = userId, Game = game, Region = region, BlizzardId = e.BlizzardId, CreatedAt = now };
                    db.Characters.Add(row);
                    rows.Add(row);
                }
                row.Name = e.Name;
                row.RealmName = e.RealmName;
                row.RealmSlug = e.RealmSlug;
                row.ClassName = e.ClassName;
                row.Level = e.Level;
                row.Active = true;
            }
            //gone from the account, and rows from before characters were verified
            foreach (var row in rows.Where(c => c.Region == region && c.Active && !ids.Contains(c.BlizzardId)))
            {
                row.Active = false;
                putAway.Add(row);
            }
            //a character moved to this account from someone else's
            var idList = ids.ToList();
            var others = await db.Characters
                .Where(c => c.UserId != userId && c.Game == game && c.Region == region && c.Active && idList.Contains(c.BlizzardId))
                .ToListAsync();
            foreach (var row in others)
            {
                row.Active = false;
                putAway.Add(row);
            }
        }
        await db.SaveChangesAsync();
        if (putAway.Count > 0)
        {
            using var held = await LfgLock.Enter();
            var gone = putAway.Select(c => c.Id).ToList();
            var closing = await db.Postings.Where(p => gone.Contains(p.CharacterId) && p.Status == LfgPostingStatus.Active)
                .Select(p => p.Id).ToListAsync();
            await db.Postings.Where(p => closing.Contains(p.Id))
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, LfgPostingStatus.Closed).SetProperty(p => p.UpdatedAt, now));
            //and out of the queue; a group already found for them is left to time out or be declined
            await db.QueueEntries.Where(e => closing.Contains(e.PostingId) && e.Status == LfgQueueStatus.Queued)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, LfgQueueStatus.Left));
        }
        logger.LogInformation("LFG user {UserId}: {Count} {Game} characters on the account, {Gone} put away",
            userId, rows.Count(c => c.Active), game, putAway.Count);
    }

    //reads the ratings of the player's characters in one game from Blizzard and stores them
    public async Task RefreshRatings(long userId, GameFlavor game)
    {
        var rows = await db.Characters.Where(c => c.UserId == userId && c.Game == game && c.Active).ToListAsync();
        if (rows.Count == 0)
        {
            return;
        }
        //only characters at the account's top level can have a rating this season; lower ones still have statistics
        var topLevel = rows.Max(c => c.Level);
        var picked = rows.OrderByDescending(c => c.Level).ThenByDescending(c => Math.Max(c.Best2v2, c.Best3v3)).Take(MaxChecked).ToList();
        var seasons = new Dictionary<string, int?>();
        foreach (var region in picked.Select(c => c.Region).Distinct())
        {
            seasons[region] = await Season(game, region);
        }
        using var gate = new SemaphoreSlim(Parallel);
        var results = await Task.WhenAll(picked.Select(async row =>
        {
            await gate.WaitAsync();
            try
            {
                return (row, await Check(row, row.Level >= topLevel, seasons[row.Region]));
            }
            finally
            {
                gate.Release();
            }
        }));
        var now = DateTimeOffset.UtcNow;
        foreach (var (row, found) in results)
        {
            if (found.Rating2v2 != null)
            {
                row.Rating2v2 = found.Rating2v2.Value;
            }
            if (found.Rating3v3 != null)
            {
                row.Rating3v3 = found.Rating3v3.Value;
            }
            if (found.Best2v2 != null)
            {
                row.Best2v2 = found.Best2v2.Value;
            }
            if (found.Best3v3 != null)
            {
                row.Best3v3 = found.Best3v3.Value;
            }
            if (found.Best5v5 != null)
            {
                row.Best5v5 = found.Best5v5.Value;
            }
            //the statistic should never be below the current rating, but take the higher in case it lags
            row.Best2v2 = Math.Max(row.Best2v2, row.Rating2v2);
            row.Best3v3 = Math.Max(row.Best3v3, row.Rating3v3);
            if (found.Rating2v2 != null || found.Rating3v3 != null || found.Best2v2 != null)
            {
                row.RatingsUpdatedAt = now;
            }
        }
        await db.SaveChangesAsync();
    }

    private async Task<Checked> Check(LfgCharacter row, bool currentSeason, int? season)
    {
        var ns = "profile-" + row.Game.NamespaceSegment() + row.Region;
        var name = row.Name.ToLowerInvariant();
        int? twos = 0;
        int? threes = 0;
        if (currentSeason)
        {
            var bracketTasks = new[] { "2v2", "3v3" }.Select(b => BracketRating(row, ns, name, b, season)).ToList();
            var ratings = await Task.WhenAll(bracketTasks);
            twos = ratings[0];
            threes = ratings[1];
        }

        int? best2 = null;
        int? best3 = null;
        int? best5 = null;
        try
        {
            var stats = await warcraft.GetCharacterAchievementStatisticsAsync(row.RealmSlug, name, ns, ToRegion(row.Region), ToLocale(row.Region));
            if (stats.Success)
            {
                best2 = 0;
                best3 = 0;
                best5 = 0;
                foreach (var stat in AllStatistics(stats.Value?.Categories))
                {
                    if (stat.Id == HighestTwos)
                    {
                        best2 = (int)stat.Quantity;
                    }
                    if (stat.Id == HighestThrees)
                    {
                        best3 = (int)stat.Quantity;
                    }
                    //retail has no 5v5, so only MoP Classic characters keep this one
                    if (stat.Id == HighestFives && row.Game == GameFlavor.MistsClassic)
                    {
                        best5 = (int)stat.Quantity;
                    }
                }
            }
            else if (stats.Error?.Code == 404)
            {
                //Blizzard doesn't show this character (not logged in for a long time, or just renamed)
                best2 = 0;
                best3 = 0;
                best5 = 0;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG statistics failed for character {CharacterId}", row.Id);
        }
        return new Checked(twos, threes, best2, best3, best5);
    }

    //the bracket's rating this season; 0 when unplayed this season, null when Blizzard failed
    private async Task<int?> BracketRating(LfgCharacter row, string ns, string name, string bracket, int? season)
    {
        try
        {
            var result = await warcraft.GetCharacterPvpBracketStatisticsAsync(row.RealmSlug, name, bracket, ns, ToRegion(row.Region), ToLocale(row.Region));
            if (!result.Success)
            {
                if (result.Error?.Code == 404)
                {
                    return 0;
                }
                return null;
            }
            //the endpoint keeps answering with the last season the character played
            if (season != null && result.Value?.Season?.Id != season)
            {
                return 0;
            }
            return result.Value?.Rating ?? 0;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG {Bracket} rating failed for character {CharacterId}", bracket, row.Id);
            return null;
        }
    }

    private static IEnumerable<Statistic> AllStatistics(Category[]? categories)
    {
        foreach (var category in categories ?? [])
        {
            foreach (var stat in category.Statistics ?? [])
            {
                yield return stat;
            }
            foreach (var stat in AllStatistics(category.SubCategories))
            {
                yield return stat;
            }
        }
    }

    //the board's example posting: a real character named in config (Lfg:ExampleRetail / Lfg:ExampleClassic, as
    //"region/realm/name"), with its ratings read from Blizzard and sample compositions. Nothing is stored; it has id
    //ExampleId and no owner. Null when none is set or Blizzard can't find it.
    public const long ExampleId = -1;

    public async Task<LfgExample?> Example(GameFlavor game)
    {
        var setting = config["Lfg:ExampleRetail"];
        if (game == GameFlavor.MistsClassic)
        {
            setting = config["Lfg:ExampleClassic"];
        }
        var parts = (setting ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 3)
        {
            return null;
        }
        var key = "lfg-example:" + game + ":" + setting;
        if (cache.TryGetValue<LfgExample?>(key, out var known))
        {
            return known;
        }
        var example = await ReadExample(game, parts[0].ToLowerInvariant(), parts[1], parts[2]);
        //a failed lookup is tried again sooner than a found one is refreshed
        var keep = TimeSpan.FromMinutes(30);
        if (example == null)
        {
            keep = TimeSpan.FromMinutes(5);
        }
        cache.Set(key, example, keep);
        return example;
    }

    private async Task<LfgExample?> ReadExample(GameFlavor game, string region, string realm, string name)
    {
        try
        {
            var slug = LfgCharacterService.Slug(realm);
            var summary = await warcraft.GetCharacterProfileSummaryAsync(slug, name.ToLowerInvariant(), "profile-" + game.NamespaceSegment() + region,
                ToRegion(region), ToLocale(region));
            if (!summary.Success || summary.Value == null || !ClassNames.TryGetValue(summary.Value.CharacterClass?.Id ?? 0, out var className))
            {
                logger.LogWarning("LFG example {Region}/{Realm}/{Name} not found", region, realm, name);
                return null;
            }
            var cls = LfgCatalog.Class(game, className);
            if (cls == null)
            {
                return null;
            }
            //their active spec, unless it's a tank one, which LFG doesn't take
            var spec = LfgCatalog.Spec(game, className, summary.Value.ActiveSpec?.Name ?? "");
            if (spec == null || spec.Role == LfgRole.Tank)
            {
                spec = LfgCatalog.Playable(cls).FirstOrDefault();
            }
            if (spec == null)
            {
                return null;
            }
            var s = summary.Value;
            var row = new LfgCharacter
            {
                Id = ExampleId,
                UserId = ExampleId,
                BlizzardId = s.Id,
                Game = game,
                Region = region,
                Name = s.Name,
                RealmName = s.Realm?.Name ?? realm,
                RealmSlug = s.Realm?.Slug ?? slug,
                ClassName = className,
                Level = s.Level,
                Active = true,
            };
            var found = await Check(row, true, await Season(game, region));
            row.Rating2v2 = found.Rating2v2 ?? 0;
            row.Rating3v3 = found.Rating3v3 ?? 0;
            row.Best2v2 = Math.Max(found.Best2v2 ?? 0, row.Rating2v2);
            row.Best3v3 = Math.Max(found.Best3v3 ?? 0, row.Rating3v3);
            row.Best5v5 = found.Best5v5 ?? 0;
            row.RatingsUpdatedAt = DateTimeOffset.UtcNow;
            var posting = new LfgPosting
            {
                Id = ExampleId,
                UserId = ExampleId,
                CharacterId = ExampleId,
                Game = game,
                Bracket = LfgBracket.ThreeVsThree,
                Spec = spec.Name,
                Role = spec.Role,
                Comps = LfgCatalog.CompsText(ExampleComps(spec.Role)),
                Status = LfgPostingStatus.Active,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            return new LfgExample(posting, row);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG example {Region}/{Realm}/{Name} failed", region, realm, name);
            return null;
        }
    }

    //3v3 compositions to show on the example: two DPS for a healer, a healer and a DPS for everyone else
    private static List<List<string>> ExampleComps(LfgRole role)
    {
        if (role == LfgRole.Healer)
        {
            return
            [
                [LfgCatalog.SpecKey("Rogue", "Subtlety"), LfgCatalog.SpecKey("Mage", "Frost")],
                [LfgCatalog.SpecKey("Warrior", "Arms"), LfgCatalog.SpecKey("Paladin", "Retribution")],
                [LfgCatalog.SpecKey("Warlock", "Affliction"), LfgCatalog.SpecKey("Hunter", "Marksmanship")],
                [LfgCatalog.AnyDps, LfgCatalog.AnyDps],
            ];
        }
        return
        [
            [LfgCatalog.SpecKey("Priest", "Discipline"), LfgCatalog.SpecKey("Mage", "Frost")],
            [LfgCatalog.SpecKey("Druid", "Restoration"), LfgCatalog.SpecKey("Warlock", "Affliction")],
            [LfgCatalog.SpecKey("Shaman", "Restoration"), LfgCatalog.SpecKey("Hunter", "Marksmanship")],
            [LfgCatalog.AnyHealer, LfgCatalog.AnyDps],
        ];
    }

    //this season's rating and games in each bracket, for the board's player card; cached for a few minutes
    //also the character's faction ("ALLIANCE" / "HORDE"), when any bracket answer had it
    //on retail, also the posted spec's Solo Shuffle and Blitz, which Blizzard keeps per spec
    public async Task<(List<LfgBracketRecordDto> Records, string? Faction)> Records(LfgCharacter c, ClassBest best, string spec)
    {
        //label, Blizzard's bracket slug, XP, and the bracket type rating history uses
        var brackets = new List<(string Name, string Slug, int Best, string Type)>
        {
            ("2v2", "2v2", best.Best2v2, "ARENA_2v2"),
            ("3v3", "3v3", best.Best3v3, "ARENA_3v3"),
        };
        if (c.Game == GameFlavor.MistsClassic)
        {
            brackets.Add(("5v5", "5v5", best.Best5v5, "ARENA_5v5"));
        }
        if (c.Game == GameFlavor.Retail && !string.IsNullOrEmpty(spec))
        {
            var specSlug = Squash(c.ClassName) + "-" + Squash(spec);
            brackets.Add(("Shuffle", "shuffle-" + specSlug, 0, "SHUFFLE"));
            brackets.Add(("Blitz", "blitz-" + specSlug, 0, "BLITZ"));
        }
        var key = "lfg-records:" + c.Game + ":" + c.Id + ":" + spec;
        if (!cache.TryGetValue<List<BracketAnswer>>(key, out var found) || found == null)
        {
            var ns = "profile-" + c.Game.NamespaceSegment() + c.Region;
            var season = await Season(c.Game, c.Region);
            var name = c.Name.ToLowerInvariant();
            var answers = await Task.WhenAll(brackets.Select(b => Record(c, ns, name, b.Slug, season)));
            found = answers.ToList();
            cache.Set(key, found, TimeSpan.FromMinutes(10));
        }
        var records = new List<LfgBracketRecordDto>();
        foreach (var b in brackets)
        {
            var r = found.FirstOrDefault(x => x.Bracket == b.Slug);
            //Shuffle and Blitz have no highest-rating statistic, so no XP
            var xp = 0;
            if (b.Type.StartsWith("ARENA"))
            {
                xp = Math.Max(b.Best, r.Rating);
            }
            var type = b.Type;
            if (!string.IsNullOrEmpty(r.Type))
            {
                type = r.Type;
            }
            records.Add(new LfgBracketRecordDto { Bracket = b.Name, Type = type, SpecId = r.SpecId, Rating = r.Rating, Best = xp, Won = r.Won, Lost = r.Lost });
        }
        var faction = found.Select(x => x.Faction).FirstOrDefault(f => !string.IsNullOrEmpty(f));
        return (records, faction);
    }

    //"Death Knight" → "deathknight", "Beast Mastery" → "beastmastery", as Blizzard's spec bracket slugs spell them
    private static string Squash(string name)
    {
        return new string(name.Where(char.IsLetter).ToArray()).ToLowerInvariant();
    }

    private record struct BracketAnswer(string Bracket, int Rating, int Won, int Lost, string? Faction, int SpecId, string? Type = null);

    //the character's equipped item level and secondary stats, for the player card; cached for a few minutes
    public async Task<LfgGearDto?> Gear(LfgCharacter c)
    {
        var key = "lfg-gear:" + c.Game + ":" + c.Region + ":" + c.RealmSlug + ":" + c.Name.ToLowerInvariant();
        if (cache.TryGetValue<LfgGearDto?>(key, out var known))
        {
            return known;
        }
        LfgGearDto? gear = null;
        var ns = "profile-" + c.Game.NamespaceSegment() + c.Region;
        var name = c.Name.ToLowerInvariant();
        try
        {
            var summaryTask = warcraft.GetCharacterProfileSummaryAsync(c.RealmSlug, name, ns, ToRegion(c.Region), ToLocale(c.Region));
            var statsTask = warcraft.GetCharacterStatisticsSummaryAsync(c.RealmSlug, name, ns, ToRegion(c.Region), ToLocale(c.Region));
            await Task.WhenAll(summaryTask, statsTask);
            var summary = summaryTask.Result;
            var stats = statsTask.Result;
            if (summary.Success && summary.Value != null)
            {
                gear = new LfgGearDto { ItemLevel = summary.Value.EquippedItemLevel };
                if (stats.Success && stats.Value != null)
                {
                    var s = stats.Value;
                    gear.Crit = Math.Max(s.MeleeCrit?.Value ?? 0, s.SpellCrit?.Value ?? 0);
                    gear.Haste = s.MeleeHaste?.Value ?? 0;
                    gear.Mastery = s.Mastery?.Value ?? 0;
                    gear.Versatility = s.VersatilityDamageDoneBonus;
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG gear failed for character {CharacterId}", c.Id);
        }
        cache.Set(key, gear, TimeSpan.FromMinutes(10));
        return gear;
    }

    private async Task<BracketAnswer> Record(LfgCharacter c, string ns, string name, string bracket, int? season)
    {
        try
        {
            var result = await warcraft.GetCharacterPvpBracketStatisticsAsync(c.RealmSlug, name, bracket, ns, ToRegion(c.Region), ToLocale(c.Region));
            if (!result.Success || result.Value == null)
            {
                return new BracketAnswer(bracket, 0, 0, 0, null, 0);
            }
            var faction = result.Value.Faction?.Type;
            var specId = result.Value.Specialization?.Id ?? 0;
            var type = result.Value.Bracket?.Type;
            //only played in an earlier season: the endpoint keeps answering with that one
            if (season != null && result.Value.Season?.Id != season)
            {
                return new BracketAnswer(bracket, 0, 0, 0, faction, specId, type);
            }
            //Shuffle and Blitz count rounds, as the profile page shows them; a whole Shuffle lobby is six rounds
            var games = result.Value.SeasonMatchStatistics;
            if (result.Value.Specialization != null && result.Value.SeasonRoundStatistics != null)
            {
                games = result.Value.SeasonRoundStatistics;
            }
            if (games == null)
            {
                return new BracketAnswer(bracket, result.Value.Rating, 0, 0, faction, specId, type);
            }
            return new BracketAnswer(bracket, result.Value.Rating, games.Won, games.Lost, faction, specId, type);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG {Bracket} record failed for character {CharacterId}", bracket, c.Id);
            return new BracketAnswer(bracket, 0, 0, 0, null, 0);
        }
    }

    //retail's rank icons from Blizzard's PvP tier media, by title ("Combatant", "Challenger", "Rival", "Duelist", "Elite");
    //Blizzard names the tiers "Combatant I", "Rival II" and so on, and the first of each title is used
    public async Task<Dictionary<string, string>> TierIcons(string region)
    {
        var key = "lfg-tier-icons:" + region;
        if (cache.TryGetValue<Dictionary<string, string>>(key, out var known) && known != null)
        {
            return known;
        }
        var icons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var ns = "static-" + region;
        try
        {
            var index = await warcraft.GetPvpTiersIndexAsync(ns, ToRegion(region), ToLocale(region));
            if (index.Success)
            {
                foreach (var tier in index.Value?.Tiers ?? [])
                {
                    var title = (tier.Name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (string.IsNullOrEmpty(title) || icons.ContainsKey(title))
                    {
                        continue;
                    }
                    var media = await warcraft.GetPvpTierMediaAsync(tier.Id, ns, ToRegion(region), ToLocale(region));
                    var url = media.Value?.Assets?.FirstOrDefault()?.Value?.ToString();
                    if (media.Success && !string.IsNullOrEmpty(url))
                    {
                        icons[title] = url;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG PvP tier icons failed for {Region}", region);
        }
        //a failed or empty answer is asked again sooner
        var keep = TimeSpan.FromHours(24);
        if (icons.Count == 0)
        {
            keep = TimeSpan.FromMinutes(30);
        }
        cache.Set(key, icons, keep);
        return icons;
    }

    //the current PvP season in a game and region, or null when Blizzard didn't say
    private async Task<int?> Season(GameFlavor game, string region)
    {
        var ns = "dynamic-" + game.NamespaceSegment() + region;
        var key = "lfg-season:" + ns;
        if (cache.TryGetValue<int>(key, out var known))
        {
            return known;
        }
        try
        {
            var result = await warcraft.GetPvpSeasonsIndexAsync(ns, ToRegion(region), ToLocale(region));
            if (result.Success && result.Value?.CurrentSeason != null)
            {
                cache.Set(key, result.Value.CurrentSeason.Id, TimeSpan.FromHours(6));
                return result.Value.CurrentSeason.Id;
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "LFG season lookup failed for {Namespace}", ns);
        }
        return null;
    }

    private static Region ToRegion(string region)
    {
        if (region == "eu")
        {
            return Region.Europe;
        }
        if (region == "kr")
        {
            return Region.Korea;
        }
        if (region == "tw")
        {
            return Region.Taiwan;
        }
        return Region.US;
    }

    private static Locale ToLocale(string region)
    {
        if (region == "eu")
        {
            return Locale.en_GB;
        }
        if (region == "kr")
        {
            return Locale.ko_KR;
        }
        if (region == "tw")
        {
            return Locale.zh_TW;
        }
        return Locale.en_US;
    }
}

//the board's example posting and its character, built from Blizzard and never stored
public record LfgExample(LfgPosting Posting, LfgCharacter Character);
