using System.Globalization;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using StackExchange.Redis;

//Forever alt tracking. Each pet id has a set of the characters seen with it, and each character a record of the
//pets it was filed under, so its alts are the characters found under its own pets. Both are kept by region, since
//pet ids and character ids are only unique within one. ForeverPetMatch has the rules.
partial class WarcraftRedisProxy
{
    //refreshed every time a character is filed, so characters nobody sees anymore age out
    private static readonly TimeSpan ForeverAltLifetime = TimeSpan.FromDays(30);

    //As long as GetForeverPets keeps its answer: a character on file longer than this is read again after it is viewed
    private static readonly TimeSpan ForeverAltFreshFor = TimeSpan.FromHours(2);
    //for one alt list, out of the hundred calls a second Blizzard allows the whole site
    private const int ParallelForeverSpecCalls = 8;

    private static string ForeverAltKey(string region, int characterId)
        => GameFlavor.Forever.KeyPrefix() + "AltCharacter-" + region + "-" + characterId;

    //a character's id by its slug, so its record is found without asking Blizzard who it is
    private static string ForeverAltSlugKey(string region, string characterSlug)
        => GameFlavor.Forever.KeyPrefix() + "AltSlug-" + region + "-" + characterSlug;

    private static string ForeverPetOwnersKey(string region, int petId)
        => GameFlavor.Forever.KeyPrefix() + "PetOwners-" + region + "-" + petId;

    private async Task SaveForeverAlt(ForeverAltCharacter character, IEnumerable<int> petIds)
    {
        if (character.Id <= 0)
        {
            return;
        }
        var previous = await GetRedisData<ForeverAltCharacter>(ForeverAltKey(character.Region, character.Id));
        character.PetIds = ForeverPetMatch.Filed(petIds);
        character.FiledAt = DateTimeOffset.UtcNow;
        character.SpecName ??= previous?.SpecName;
        var db = redis.GetDatabase();
        RedisValue member = character.Id;
        var writes = new List<Task>();
        foreach (var petId in character.PetIds)
        {
            var key = ForeverPetOwnersKey(character.Region, petId);
            writes.Add(db.SetAddAsync(key, member));
            writes.Add(db.KeyExpireAsync(key, ForeverAltLifetime));
        }
        //pets released since the last time
        foreach (var petId in (previous?.PetIds ?? []).Except(character.PetIds))
        {
            writes.Add(db.SetRemoveAsync(ForeverPetOwnersKey(character.Region, petId), member));
        }
        await Task.WhenAll(writes);
        await SaveToRedis(ForeverAltKey(character.Region, character.Id), character, ForeverAltLifetime);
        await db.StringSetAsync(ForeverAltSlugKey(character.Region, character.Slug), character.Id, ForeverAltLifetime);
    }

    //Files a character whose pets were just read for its page. Never throws: the page shows the pets either way.
    public async Task FileForeverPets(string characterSlug, string region, ForeverPetsCollection? pets)
    {
        if (pets == null)
        {
            return;
        }
        try
        {
            var character = await ForeverAltOf(characterSlug, region);
            if (character != null)
            {
                await SaveForeverAlt(character, (pets.Pets ?? []).Select(p => p.Id));
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not file the Forever pets of {Slug} in {Region}", characterSlug, region);
        }
    }

    //The crawl's way in: reads the character's pets and files them, without keeping the whole collection.
    public async Task<ForeverAltFiling> CrawlForeverPets(ForeverStatsCharacter character)
    {
        var ns = GetProfileRegion(character.Region, GameFlavor.Forever);
        var result = await warcraftClient.GetForeverCharacterPetsAsync(character.Slug, ns, GetRegion(character.Region), GetLocale(character.Region));
        var filing = ForeverAltFiling.Filed;
        var petIds = Enumerable.Empty<int>();
        if (result?.Success == true)
        {
            petIds = (result.Value.Pets ?? []).Select(p => p.Id);
        }
        else if (result?.Error?.Code == 404)
        {
            //a 404 doesn't say that the pets are gone: a renamed or hidden character has one too. What is on file is kept
            var onFile = await GetRedisData<ForeverAltCharacter>(ForeverAltKey(character.Region, character.CharacterId));
            if (onFile != null)
            {
                await SaveForeverAlt(onFile, onFile.PetIds);
                return ForeverAltFiling.Missing;
            }
            //filed without pets, so it isn't asked for again until it is due
            filing = ForeverAltFiling.Missing;
        }
        else
        {
            return ForeverAltFiling.Failed;
        }
        string? specName = null;
        if (character.SpecChecked)
        {
            specName = character.SpecName;
        }
        await SaveForeverAlt(new ForeverAltCharacter
        {
            Id = character.CharacterId,
            Region = character.Region,
            Slug = character.Slug,
            Name = (character.Name + " " + character.Surname).Trim(),
            RulesetName = character.RulesetName,
            ClassName = character.ClassName,
            Level = character.Level,
            SpecName = specName,
        }, petIds);
        return filing;
    }

    //the characters that were never filed, then the ones filed before the given time, oldest first.
    //A renamed character is in the sample under both names for a while; only the one seen last is its own
    public async Task<List<ForeverStatsCharacter>> ForeverCharactersToFile(IEnumerable<ForeverStatsCharacter> characters, DateTimeOffset filedBefore)
    {
        var due = new List<(ForeverStatsCharacter Character, DateTimeOffset FiledAt)>();
        var newest = characters.Where(c => c.CharacterId > 0).GroupBy(c => (c.Region, c.CharacterId)).Select(same => same.MaxBy(c => c.SeenAt)!);
        foreach (var chunk in newest.Chunk(200))
        {
            var records = await redis.GetDatabase().StringGetAsync(chunk.Select(c => (RedisKey)ForeverAltKey(c.Region, c.CharacterId)).ToArray());
            for (var i = 0; i < chunk.Length; i++)
            {
                var filedAt = RedisCompression.Unpack<ForeverAltCharacter>(records[i])?.FiledAt ?? DateTimeOffset.MinValue;
                if (filedAt < filedBefore)
                {
                    due.Add((chunk[i], filedAt));
                }
            }
        }
        return due.OrderBy(d => d.FiledAt).Select(d => d.Character).ToList();
    }

    //A character and its account's other characters, highest level first. A character on file is answered from Redis,
    //and its pets are read again in the background when they are old. One that was never filed is read from Blizzard
    //when wait is set, and null without it. Null also when Blizzard has no profile for it.
    //Without wait nothing asks Blizzard, so an alt's SpecName can be null.
    public async Task<ForeverAltList?> GetForeverAlts(string characterSlug, string region, bool wait = true)
    {
        var self = await FiledForeverAlt(characterSlug, region);
        if (self == null)
        {
            if (!wait)
            {
                return null;
            }
            self = await ReadForeverAlt(characterSlug, region);
            if (self == null)
            {
                return null;
            }
        }
        else if (DateTimeOffset.UtcNow - self.FiledAt > ForeverAltFreshFor)
        {
            ForeverAltQueue.Add(characterSlug, region);
        }
        var alts = await SameForeverAccount(self);
        await FillForeverAltSpecs(alts, region, wait);
        return new ForeverAltList(self, alts.OrderByDescending(a => a.Level).ThenBy(a => a.Name, StringComparer.Ordinal).ToList());
    }

    //Files a character again from Blizzard's answers, for ForeverAltJob.
    public async Task RefreshForeverAlt(string characterSlug, string region)
    {
        await ReadForeverAlt(characterSlug, region);
    }

    //The character's record, found without Blizzard: its id is known from the last time it was filed under this slug,
    //or from the stats sample. Null when it was never filed.
    private async Task<ForeverAltCharacter?> FiledForeverAlt(string characterSlug, string region)
    {
        var indexed = redis.GetDatabase().StringGetAsync(ForeverAltSlugKey(region, characterSlug));
        var sampled = GetForeverStatsCharacter(characterSlug, region);
        await Task.WhenAll(indexed, sampled);
        foreach (var id in new[] { (int)indexed.Result, sampled.Result?.CharacterId ?? 0 }.Where(id => id > 0).Distinct())
        {
            var record = await GetRedisData<ForeverAltCharacter>(ForeverAltKey(region, id));
            if (record != null && SameForeverSlug(record.Slug, characterSlug))
            {
                return record;
            }
        }
        return null;
    }

    //accents can be spelled differently; anything else means the character was renamed since
    private static bool SameForeverSlug(string a, string b)
    {
        return string.Compare(a, b, CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) == 0;
    }

    //Reads a character's profile and pets from Blizzard at the same time and files it. Null when it has no profile.
    private async Task<ForeverAltCharacter?> ReadForeverAlt(string characterSlug, string region)
    {
        var petsRead = TryForeverPets(characterSlug, region);
        var self = await ForeverAltOf(characterSlug, region);
        var (answered, pets) = await petsRead;
        if (self == null)
        {
            return null;
        }
        if (pets == null)
        {
            //no answer, or no collections: the pets it was last filed under still tell its account
            self.PetIds = (await GetRedisData<ForeverAltCharacter>(ForeverAltKey(region, self.Id)))?.PetIds ?? [];
        }
        else
        {
            self.PetIds = ForeverPetMatch.Filed((pets.Pets ?? []).Select(p => p.Id));
        }
        if (answered)
        {
            await SaveForeverAlt(self, self.PetIds);
            await redis.GetDatabase().StringSetAsync(ForeverAltSlugKey(region, characterSlug), self.Id, ForeverAltLifetime);
        }
        return self;
    }

    private async Task<(bool Answered, ForeverPetsCollection? Pets)> TryForeverPets(string characterSlug, string region)
    {
        try
        {
            return (true, await GetForeverPets(characterSlug, region));
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Forever pets of {Slug} in {Region} unavailable for their alts", characterSlug, region);
            return (false, null);
        }
    }

    //the filed characters that share this one's account, in no order
    private async Task<List<ForeverAltCharacter>> SameForeverAccount(ForeverAltCharacter self)
    {
        var alts = new List<ForeverAltCharacter>();
        if (self.PetIds.Length == 0)
        {
            return alts;
        }
        var db = redis.GetDatabase();
        var owners = self.PetIds.Select(petId => (RedisKey)ForeverPetOwnersKey(self.Region, petId)).ToArray();
        var ids = (await db.SetCombineAsync(SetOperation.Union, owners)).Select(member => (int)member).Where(id => id != self.Id).ToArray();
        if (ids.Length == 0)
        {
            return alts;
        }
        var records = await db.StringGetAsync(ids.Select(id => (RedisKey)ForeverAltKey(self.Region, id)).ToArray());
        for (var i = 0; i < ids.Length; i++)
        {
            var alt = RedisCompression.Unpack<ForeverAltCharacter>(records[i]);
            if (alt == null)
            {
                //its record aged out
                await Task.WhenAll(owners.Select(owner => db.SetRemoveAsync(owner, ids[i])));
                continue;
            }
            if (ForeverPetMatch.SameAccount(self.PetIds, alt.PetIds))
            {
                alts.Add(alt);
            }
        }
        return alts;
    }

    //Sets each alt's spec from the newest stored answer: GetForeverSpecName's, the stats sample's, then the alt's own
    //record. Only an alt found in none of them takes a Blizzard call, which wait allows, and its record keeps the answer.
    private async Task FillForeverAltSpecs(List<ForeverAltCharacter> alts, string region, bool wait)
    {
        if (alts.Count == 0)
        {
            return;
        }
        var db = redis.GetDatabase();
        var ns = GetProfileRegion(region, GameFlavor.Forever);
        var cached = db.StringGetAsync(alts.Select(a => (RedisKey)VersionedKey("GetForeverSpecName" + a.Slug + ns)).ToArray());
        var sampled = GetForeverStatsCharacters(alts.Select(a => a.Slug), region);
        await Task.WhenAll(cached, sampled);
        for (var i = 0; i < alts.Count; i++)
        {
            var specName = RedisCompression.Unpack<string>(cached.Result[i]);
            if (specName == null && sampled.Result.TryGetValue(alts[i].Slug, out var seen) && seen.SpecChecked)
            {
                specName = seen.SpecName;
            }
            alts[i].SpecName = specName ?? alts[i].SpecName;
        }
        if (!wait)
        {
            return;
        }
        var options = new ParallelOptions { MaxDegreeOfParallelism = ParallelForeverSpecCalls };
        await Parallel.ForEachAsync(alts.Where(a => a.SpecName == null), options, async (alt, _) =>
        {
            try
            {
                alt.SpecName = await GetForeverSpecName(alt.Slug, region);
                if (alt.SpecName != null)
                {
                    await db.StringSetAsync(ForeverAltKey(region, alt.Id), RedisCompression.Pack(alt), keepTtl: true);
                }
            }
            catch (Exception ex)
            {
                //the list shows without this one's spec
                logger.LogWarning(ex, "Could not read the Forever spec of {Slug} in {Region}", alt.Slug, region);
            }
        });
    }

    //the character as its profile names it, before its pets are known; null when Blizzard has no profile for it
    private async Task<ForeverAltCharacter?> ForeverAltOf(string characterSlug, string region)
    {
        var profile = await GetForeverCharacter(characterSlug, region);
        if (profile == null || profile.Id <= 0)
        {
            return null;
        }
        //the profile page's talents, when they are cached
        string? specName = null;
        var talents = await GetRedisData<ForeverSpecializations>(VersionedKey("GetForeverSpecializations" + characterSlug + GetProfileRegion(region, GameFlavor.Forever)));
        if (talents != null)
        {
            specName = MostPointsTree(talents);
        }
        return new ForeverAltCharacter
        {
            Id = profile.Id,
            Region = region,
            Slug = (profile.Name + "-" + profile.Surname).ToLowerInvariant(),
            Name = profile.Name + " " + profile.Surname,
            RulesetName = profile.Ruleset?.Name ?? "",
            ClassName = profile.CharacterClass?.Name ?? "",
            Level = profile.Level,
            SpecName = specName,
        };
    }
}
