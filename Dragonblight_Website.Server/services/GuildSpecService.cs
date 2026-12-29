using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;
using StackExchange.Redis;

//The specs of guild members who are on no ladder, since Blizzard's rosters have none. A guild page is answered with
//the ones already stored, and the rest are asked for in the background, one call a member. A singleton, so the limits
//below are for all guilds together.
public class GuildSpecService(IConnectionMultiplexer redis, IServiceScopeFactory scopes, ILogger<GuildSpecService> logger, CallPace? pace = null)
{
    //10 calls a second out of Blizzard's 100, and 10,000 of its 36,000 an hour
    private readonly CallPace _pace = pace ?? new CallPace(TimeSpan.FromMilliseconds(100), 10_000);
    private readonly SemaphoreSlim _calls = new(CallsAtOnce);
    private const int CallsAtOnce = 4;
    //a guild past this isn't started, and its page ends up without the missing specs until a later visit
    private const int MaxGuilds = 5;
    //members Blizzard couldn't answer for aren't asked about again by the next visit right after
    private static readonly TimeSpan BetweenLookups = TimeSpan.FromMinutes(10);
    private const int MaxFailuresInARow = 10;
    //cached profiles read at once
    private const int ReadSize = 100;

    //guilds being looked up, and when the others last finished. Also the lock for both
    private readonly HashSet<string> _running = [];
    private readonly Dictionary<string, DateTimeOffset> _finished = [];

    private static string Key(int id, string region, GameFlavor flavor)
        => WarcraftRedisProxy.VersionedKey(flavor.KeyPrefix() + "GuildSpec-" + region + "-" + id);

    //The stored specs by character id, and whether more are being looked up. highestLevel is the whole guild's
    public async Task<(Dictionary<int, string> Names, bool Pending)> Get(string guildKey, List<GuildSpecMember> members, int highestLevel, string region, GameFlavor flavor)
    {
        var guild = flavor.KeyPrefix() + region + "/" + guildKey;
        try
        {
            var now = DateTimeOffset.UtcNow;
            var stored = new Dictionary<int, StoredSpec>();
            if (members.Count > 0)
            {
                var values = await redis.GetDatabase().StringGetAsync(members.Select(m => (RedisKey)Key(m.Id, region, flavor)).ToArray());
                for (var i = 0; i < members.Count; i++)
                {
                    var spec = RedisCompression.Unpack<StoredSpec>(values[i]);
                    if (spec != null)
                    {
                        stored[members[i].Id] = spec;
                    }
                }
            }
            var names = stored.ToDictionary(s => s.Key, s => s.Value.Name);
            var due = GuildSpecs.Due(members, stored, highestLevel, now);
            return (names, Start(guild, due, region, flavor, now));
        }
        catch (Exception ex)
        {
            //the page still opens with the ladder's specs
            logger.LogWarning(ex, "Could not read the specs of guild {Guild}", guild);
            return ([], false);
        }
    }

    //true when the guild is being looked up, by this visit or an earlier one
    private bool Start(string guild, List<GuildSpecMember> due, string region, GameFlavor flavor, DateTimeOffset now)
    {
        lock (_running)
        {
            if (_running.Contains(guild))
            {
                return true;
            }
            foreach (var old in _finished.Where(f => now - f.Value >= BetweenLookups).Select(f => f.Key).ToList())
            {
                _finished.Remove(old);
            }
            if (due.Count == 0 || _running.Count >= MaxGuilds || _finished.ContainsKey(guild))
            {
                return false;
            }
            _running.Add(guild);
        }
        _ = Task.Run(async () =>
        {
            //nobody waits for this, so visitors go first
            RateLimitedHttpClient.ForVisitor = false;
            try
            {
                await LookUp(guild, due, region, flavor);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not look up the specs of guild {Guild}", guild);
            }
            finally
            {
                lock (_running)
                {
                    _running.Remove(guild);
                    _finished[guild] = DateTimeOffset.UtcNow;
                }
            }
        });
        return true;
    }

    private async Task LookUp(string guild, List<GuildSpecMember> due, string region, GameFlavor flavor)
    {
        await using var scope = scopes.CreateAsyncScope();
        var proxy = scope.ServiceProvider.GetRequiredService<IWarcraftRedisProxy>();
        var unknown = new List<GuildSpecMember>();
        foreach (var chunk in due.Chunk(ReadSize))
        {
            unknown.AddRange(await FromCache(chunk, proxy, region, flavor));
        }

        var asked = 0;
        var failuresInARow = 0;
        using var stop = new CancellationTokenSource();
        try
        {
            await Parallel.ForEachAsync(unknown.Take(GuildSpecs.MaxCalls), new ParallelOptions { MaxDegreeOfParallelism = CallsAtOnce, CancellationToken = stop.Token }, async (member, token) =>
            {
                await _calls.WaitAsync(token);
                try
                {
                    var wait = _pace.Take(DateTimeOffset.UtcNow);
                    if (wait == null)
                    {
                        logger.LogWarning("Guild specs: this hour's calls are used up, leaving the rest of {Guild}", guild);
                        stop.Cancel();
                        return;
                    }
                    await Task.Delay(wait.Value, token);
                    Interlocked.Increment(ref asked);
                    if (await Ask(member, proxy, region, flavor))
                    {
                        Interlocked.Exchange(ref failuresInARow, 0);
                    }
                    else if (Interlocked.Increment(ref failuresInARow) == MaxFailuresInARow)
                    {
                        logger.LogWarning("Guild specs: Blizzard keeps failing, leaving the rest of {Guild}", guild);
                        stop.Cancel();
                    }
                }
                finally
                {
                    _calls.Release();
                }
            });
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
        }
        logger.LogInformation("Guild specs: {Guild} had {Due} members to look up, {Asked} of them at Blizzard", guild, due.Count, asked);
    }

    //Stores the specs other pages already have in the cache, and returns the members who have to be asked about.
    //A classic profile doesn't have the spec, so there it is cached on its own.
    private async Task<List<GuildSpecMember>> FromCache(GuildSpecMember[] members, IWarcraftRedisProxy proxy, string region, GameFlavor flavor)
    {
        var ns = proxy.GetProfileRegion(region, flavor);
        var keys = members.Select(m =>
        {
            if (flavor == GameFlavor.Retail)
            {
                return (RedisKey)WarcraftRedisProxy.VersionedKey("GetCharacter" + m.RealmSlug + m.Name.ToLower() + ns);
            }
            return (RedisKey)WarcraftRedisProxy.VersionedKey(flavor.KeyPrefix() + "characterSpecName" + m.Name.ToLower() + m.RealmSlug + region);
        }).ToArray();
        var values = await redis.GetDatabase().StringGetAsync(keys);
        var unknown = new List<GuildSpecMember>();
        var saves = new List<Task>();
        for (var i = 0; i < members.Length; i++)
        {
            string? name = null;
            if (flavor == GameFlavor.Retail)
            {
                var profile = RedisCompression.Unpack<CharacterProfileSummary>(values[i]);
                if (profile?.Id == members[i].Id)
                {
                    name = profile.ActiveSpec?.Name;
                }
            }
            else
            {
                name = RedisCompression.Unpack<string>(values[i]);
            }
            if (string.IsNullOrEmpty(name))
            {
                unknown.Add(members[i]);
                continue;
            }
            saves.Add(Save(members[i], name, proxy, region, flavor));
        }
        await Task.WhenAll(saves);
        return unknown;
    }

    //false when Blizzard couldn't answer, which isn't stored
    private async Task<bool> Ask(GuildSpecMember member, IWarcraftRedisProxy proxy, string region, GameFlavor flavor)
    {
        try
        {
            var answer = await proxy.AskCharacterSpec(member.RealmSlug, member.Name.ToLower(), region, flavor);
            if (answer == null)
            {
                return false;
            }
            var name = answer.Value.SpecName;
            //the name belongs to another character now
            if (answer.Value.CharacterId != member.Id)
            {
                name = "";
            }
            await Save(member, name, proxy, region, flavor);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not look up the spec of {CharacterName} on {Server}", member.Name, member.RealmSlug);
            return false;
        }
    }

    private static Task Save(GuildSpecMember member, string name, IWarcraftRedisProxy proxy, string region, GameFlavor flavor)
        => proxy.SaveToRedis(Key(member.Id, region, flavor), new StoredSpec(name, DateTimeOffset.UtcNow), GuildSpecs.Kept);
}
