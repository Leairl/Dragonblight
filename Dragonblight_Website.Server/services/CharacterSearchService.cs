using System.Diagnostics;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using Microsoft.Extensions.Caching.Memory;
using StackExchange.Redis;

//The search box's suggestions. The list of known characters is kept in memory, and the profiles come out of the cache in
//one read; Blizzard is only asked about the few that are missing. A singleton, so every search shares the same list.
public class CharacterSearchService(IConnectionMultiplexer redis, IMemoryCache memoryCache, ILogger<CharacterSearchService> logger)
{
    private const int Shown = 10;
    //a list older than this is read again, while searches go on with the one there is
    private static readonly TimeSpan RefreshAfter = TimeSpan.FromMinutes(1);
    //and one older than this isn't used anymore, unless Redis can't be read
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(10);
    //the ladders' ratings are a lot to read and only change with a sync
    private static readonly TimeSpan RatingsRefreshAfter = TimeSpan.FromMinutes(15);
    //how long a character Blizzard has no profile for is left out
    private static readonly TimeSpan MissingFor = TimeSpan.FromMinutes(30);
    //cached profiles read at once
    private const int ReadSize = 50;
    //Blizzard calls at once for everyone's searches together
    private readonly SemaphoreSlim _calls = new(20);

    //how much of the list's end is read by every search, for the characters looked up since it was last read whole
    private const int Newest = 500;

    //the characters, their ratings and the names that are no longer someone's
    private record Known(CharacterIndex Characters, Dictionary<string, int> Ratings, HashSet<string> OldNames);

    private class LoadedIndex
    {
        public Known? Index;
        public long LoadedAt;
        public Task<Known>? Loading;
        //only touched by the one load at a time
        public Dictionary<string, int> Ratings = [];
        public long? RatingsAt;
    }
    //the parts of a RatedCharacterList the search needs
    private record RatedList(List<RatedPlayer>? Characters);
    private record RatedPlayer(string Name, string RealmSlug, List<PlayerRating>? Ratings);
    private record PlayerRating(int Rating);

    //also the lock for what is in it
    private readonly Dictionary<GameFlavor, LoadedIndex> _indexes = [];

    //the highest rating a character ever had, by CharacterIndex.Entry. Filled when a profile is opened
    public static string ExperienceKey(GameFlavor flavor) => flavor.KeyPrefix() + "CharacterExperience";

    //reads the lists before anyone searches, after the renames the site knew of already are filed
    public async Task Warm()
    {
        foreach (var flavor in new[] { GameFlavor.Retail, GameFlavor.MistsClassic })
        {
            try
            {
                await RenamedCharacters.Fill(redis, flavor);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not file the renamed {Flavor} characters", flavor);
            }
            try
            {
                await GetIndex(flavor);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not read the {Flavor} characters for the search", flavor);
            }
        }
    }

    private async Task<Known> GetIndex(GameFlavor flavor)
    {
        Known? known;
        Task<Known> loading;
        lock (_indexes)
        {
            if (!_indexes.TryGetValue(flavor, out var loaded))
            {
                loaded = new LoadedIndex();
                _indexes[flavor] = loaded;
            }
            known = loaded.Index;
            var age = TimeSpan.MaxValue;
            if (known != null)
            {
                age = Stopwatch.GetElapsedTime(loaded.LoadedAt);
            }
            if (known != null && age < RefreshAfter)
            {
                return known;
            }
            loaded.Loading ??= Task.Run(() => Load(flavor, loaded));
            loading = loaded.Loading;
            if (known != null && age < StaleAfter)
            {
                return known;
            }
        }
        try
        {
            return await loading;
        }
        catch (Exception) when (known != null)
        {
            return known;
        }
    }

    private async Task<Known> Load(GameFlavor flavor, LoadedIndex loaded)
    {
        try
        {
            var db = redis.GetDatabase();
            var entries = await db.ListRangeAsync(ListKey(flavor));
            var oldNames = (await db.HashKeysAsync(RenamedCharacters.Key(flavor))).Select(name => name.ToString()).ToHashSet();
            if (loaded.RatingsAt == null || Stopwatch.GetElapsedTime(loaded.RatingsAt.Value) >= RatingsRefreshAfter)
            {
                await LoadRatings(flavor, loaded);
            }
            var index = new Known(Build(entries, loaded.Ratings, oldNames), loaded.Ratings, oldNames);
            lock (_indexes)
            {
                loaded.Index = index;
                loaded.LoadedAt = Stopwatch.GetTimestamp();
            }
            return index;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not read the {Flavor} characters for the search", flavor);
            throw;
        }
        finally
        {
            lock (_indexes)
            {
                loaded.Loading = null;
            }
        }
    }

    private static string ListKey(GameFlavor flavor) => flavor.KeyPrefix() + "CachedCharacters";

    private static CharacterIndex Build(RedisValue[] entries, Dictionary<string, int> ratings, HashSet<string> oldNames)
        => new(entries.Select(entry => entry.ToString()).Where(entry => !oldNames.Contains(entry)).ToArray(), ratings);

    //the known characters that match, and the ones looked up a moment ago with them
    private async Task<List<(IndexedCharacter Character, bool IsExact)>> Find(string search, int limit, GameFlavor flavor)
    {
        var known = await GetIndex(flavor);
        var newest = Build(await redis.GetDatabase().ListRangeAsync(ListKey(flavor), -Newest, -1), known.Ratings, known.OldNames);
        return newest.Find(search, limit).Concat(known.Characters.Find(search, limit)).Distinct()
            .OrderByDescending(m => m.IsExact)
            .ThenByDescending(m => m.Character.Rating)
            .Take(limit)
            .ToList();
    }

    //each character's best rating on the current ladders, or their experience when that is higher
    private async Task LoadRatings(GameFlavor flavor, LoadedIndex loaded)
    {
        try
        {
            var db = redis.GetDatabase();
            var ratings = new Dictionary<string, int>();
            foreach (var region in new[] { "us", "eu" })
            {
                var ns = "profile-" + flavor.NamespaceSegment() + region;
                var rated = RedisCompression.Unpack<RatedList>(await db.StringGetAsync(GuildRankingService.Key(region, flavor)));
                foreach (var player in rated?.Characters ?? [])
                {
                    ratings[CharacterIndex.Entry(player.Name, player.RealmSlug, ns)] = (player.Ratings ?? []).Select(r => r.Rating).DefaultIfEmpty().Max();
                }
            }
            foreach (var entry in await db.HashGetAllAsync(ExperienceKey(flavor)))
            {
                var character = entry.Name.ToString();
                ratings[character] = Math.Max((int)entry.Value, ratings.GetValueOrDefault(character));
            }
            loaded.Ratings = ratings;
            loaded.RatingsAt = Stopwatch.GetTimestamp();
        }
        catch (Exception ex)
        {
            //the search goes on with the ratings it has
            logger.LogWarning(ex, "Could not read the {Flavor} ratings for the search", flavor);
        }
    }

    //Up to ten characters whose name starts with what was typed, "Name" or "Name-Realm".
    //With a class, and a spec, only characters of it who logged out in that spec: the compare page's search.
    public async Task<List<CharacterProfileSummary>> Search(string search, int? classId, int? specId, GameFlavor flavor, IWarcraftRedisProxy proxy)
    {
        //more to pick from with a class, since most of them are another class or spec
        var looked = 40;
        var asked = Shown;
        if (classId != null)
        {
            looked = 300;
            asked = 30;
        }
        var candidates = await Find(search, looked, flavor);

        var found = new CharacterProfileSummary?[candidates.Count];
        var missing = new List<int>();
        var fits = 0;
        for (var start = 0; start < candidates.Count && fits < Shown; start += ReadSize)
        {
            var end = Math.Min(start + ReadSize, candidates.Count);
            var keys = new List<RedisKey>();
            for (var i = start; i < end; i++)
            {
                keys.Add(ProfileKey(candidates[i].Character));
            }
            var values = await redis.GetDatabase().StringGetAsync(keys.ToArray());
            for (var i = start; i < end && fits < Shown; i++)
            {
                var profile = RedisCompression.Unpack<CharacterProfileSummary>(values[i - start]);
                if (profile?.Name == null)
                {
                    missing.Add(i);
                }
                else if (Fits(profile, classId, specId))
                {
                    found[i] = profile;
                    fits++;
                }
            }
        }

        //a name typed in full, or a rated character, is worth asking Blizzard about even when there are enough others
        var ask = missing.Where(i => (fits < Shown || candidates[i].IsExact || candidates[i].Character.Rating > 0) && !memoryCache.TryGetValue(MissingKey(candidates[i].Character), out _)).Take(asked);
        await Task.WhenAll(ask.Select(async i =>
        {
            var profile = await Ask(candidates[i].Character, flavor, proxy);
            if (profile != null && Fits(profile, classId, specId))
            {
                found[i] = profile;
            }
        }));
        //a renamed character can be there under both names
        return found.OfType<CharacterProfileSummary>().DistinctBy(profile => (profile.Id, profile.Links?.Self?.Href?.Host)).Take(Shown).ToList();
    }

    private static bool Fits(CharacterProfileSummary profile, int? classId, int? specId)
    {
        if (classId == null)
        {
            return true;
        }
        return profile.CharacterClass?.Id == classId && (specId == null || profile.ActiveSpec?.Id == specId);
    }

    private static string ProfileKey(IndexedCharacter character)
        => WarcraftRedisProxy.VersionedKey("GetCharacter" + character.Realm + character.Name + character.Namespace);

    private static string MissingKey(IndexedCharacter character) => "NoProfile:" + ProfileKey(character);

    //null when Blizzard has no profile, which is remembered for a while, or couldn't answer
    private async Task<CharacterProfileSummary?> Ask(IndexedCharacter character, GameFlavor flavor, IWarcraftRedisProxy proxy)
    {
        await _calls.WaitAsync();
        try
        {
            var (profile, notFound) = await proxy.FindCharSummary(character.Realm, character.Name, RegionHelper.SimplifyRegion(character.Namespace), flavor);
            if (notFound)
            {
                memoryCache.Set(MissingKey(character), true, MissingFor);
            }
            return profile;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not look up {CharacterName} on {Server} for the search", character.Name, character.Realm);
            return null;
        }
        finally
        {
            _calls.Release();
        }
    }
}
