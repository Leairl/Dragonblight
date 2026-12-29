using System.Net;
using System.Security.Cryptography;
using System.Text;
using Dragonblight_Website.Server.Helpers;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;

//Counts how often each profile is opened, once a day for the same visitor. A visitor is known by a cookie and by their
//IP address: opening the profile again with either one changes nothing. Neither is stored, only a hash that expires.
public class ProfileViewService(IDbContextFactory<HistoryDbContext> historyFactory, IConnectionMultiplexer redis)
{
    public static readonly TimeSpan CountsOnceFor = TimeSpan.FromHours(24);
    private const string HashKey = "ProfileViewHashKey";

    //1 when none of the visitor's keys were there, after setting the missing ones. One script, so the same visitor
    //opening the profile twice at once is counted once. A key that is there keeps its time, so the day isn't extended.
    private const string ClaimScript = """
        local new = 1
        for _, key in ipairs(KEYS) do
            if not redis.call('SET', key, 1, 'NX', 'EX', ARGV[1]) then
                new = 0
            end
        end
        return new
        """;

    //the count, after adding this visit if it is the visitor's first in a day. "address" is null when it isn't known
    public async Task<long> View(GameFlavor flavor, string region, int characterId, Guid visitor, IPAddress? address)
    {
        var db = redis.GetDatabase();
        var secret = await Secret(db);
        var profile = $"ProfileView:{flavor}:{region}:{characterId}:";
        var keys = new List<RedisKey> { profile + Hash(secret, "visitor:" + visitor) };
        if (address != null)
        {
            keys.Add(profile + Hash(secret, "address:" + VisitorAddress.Network(address)));
        }
        var isNew = (int)await db.ScriptEvaluateAsync(ClaimScript, keys.ToArray(), [(int)CountsOnceFor.TotalSeconds]) == 1;
        if (!isNew)
        {
            return await Count(flavor, region, characterId);
        }
        return await Add(flavor, region, characterId);
    }

    public async Task<long> Count(GameFlavor flavor, string region, int characterId)
    {
        var flavorName = flavor.ToString();
        await using var history = await historyFactory.CreateDbContextAsync();
        return await history.ProfileViews
            .Where(v => v.Flavor == flavorName && v.Region == region && v.CharacterId == characterId)
            .Select(v => v.Views)
            .FirstOrDefaultAsync();
    }

    //one statement, so visits at the same moment are all counted
    private async Task<long> Add(GameFlavor flavor, string region, int characterId)
    {
        var flavorName = flavor.ToString();
        await using var history = await historyFactory.CreateDbContextAsync();
        var counts = await history.Database.SqlQuery<long>($"""
            INSERT INTO "ProfileViews" ("Flavor", "Region", "CharacterId", "Views")
            VALUES ({flavorName}, {region}, {characterId}, 1)
            ON CONFLICT ("Flavor", "Region", "CharacterId") DO UPDATE SET "Views" = "ProfileViews"."Views" + 1
            RETURNING "Views" AS "Value"
            """).ToListAsync();
        return counts[0];
    }

    //made once and kept, so the hashes can't be turned back into addresses by trying them all
    private static async Task<byte[]> Secret(IDatabase db)
    {
        await db.StringSetAsync(HashKey, RandomNumberGenerator.GetBytes(32), when: When.NotExists);
        return (byte[])(await db.StringGetAsync(HashKey))!;
    }

    private static string Hash(byte[] secret, string value)
        => Convert.ToHexString(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(value)), 0, 16);
}
