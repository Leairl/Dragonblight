using ArgentPonyWarcraftClient;
using StackExchange.Redis;

namespace Dragonblight_Website.Server.Helpers;

//The names characters no longer have, each with the id of the character that had it, kept in one hash a version. An old
//name leads to the character's page, and the search leaves it out. A name someone else takes is removed from it.
public static class RenamedCharacters
{
    private const int ReadSize = 500;

    //fields are CharacterIndex.Entry
    public static string Key(GameFlavor flavor) => flavor.KeyPrefix() + "RenamedCharacters";

    //set once the renames from before this hash existed are in it
    private static string FilledKey(GameFlavor flavor) => Key(flavor) + "Filled";

    //every old name nobody has now. When two characters had the same one it belongs to the last
    public static Dictionary<string, int> OldNames(IReadOnlyList<(CharacterIdentity Identity, string Namespace)> characters)
    {
        var current = characters.Select(c => CharacterIndex.Entry(c.Identity.Name, c.Identity.Realm, c.Namespace)).ToHashSet();
        var names = new Dictionary<string, int>();
        foreach (var (previous, id, ns) in characters.SelectMany(c => c.Identity.PreviousNames.Select(p => (p, c.Identity.Id, c.Namespace))).OrderBy(p => p.p.ChangedAt))
        {
            var entry = CharacterIndex.Entry(previous.Name, previous.Realm, ns);
            if (!current.Contains(entry))
            {
                names[entry] = id;
            }
        }
        return names;
    }

    //only does something the first time
    public static async Task Fill(IConnectionMultiplexer redis, GameFlavor flavor)
    {
        var db = redis.GetDatabase();
        if (await db.KeyExistsAsync(FilledKey(flavor)))
        {
            return;
        }
        var characters = new List<(CharacterIdentity, string)>();
        foreach (var region in new[] { "us", "eu", "kr", "tw" })
        {
            var ns = "profile-" + flavor.NamespaceSegment() + region;
            var keys = new HashSet<RedisKey>();
            foreach (var server in redis.GetServers().Where(s => s.IsConnected && !s.IsReplica))
            {
                await foreach (var key in server.KeysAsync(db.Database, flavor.KeyPrefix() + "identity-" + region + "-*", 1000))
                {
                    keys.Add(key);
                }
            }
            foreach (var chunk in keys.Chunk(ReadSize))
            {
                foreach (var value in await db.StringGetAsync(chunk))
                {
                    var identity = RedisCompression.Unpack<CharacterIdentity>(value);
                    if (identity != null)
                    {
                        characters.Add((identity, ns));
                    }
                }
            }
        }
        foreach (var (entry, id) in OldNames(characters))
        {
            //one that was recorded since the site started is newer
            await db.HashSetAsync(Key(flavor), entry, id, When.NotExists);
        }
        await db.StringSetAsync(FilledKey(flavor), "1");
    }
}
