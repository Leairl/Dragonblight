using System.Text.Json.Serialization;
using ArgentPonyWarcraftClient;

namespace Dragonblight_Website.Server.Helpers;

//what the site knows about a character whose player hides their profile. Everything but the name is left out when it isn't known
public record HiddenProfile
{
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("realm")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Realm { get; init; }

    [JsonPropertyName("realmSlug")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? RealmSlug { get; init; }

    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Id { get; init; }

    [JsonPropertyName("level")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Level { get; init; }

    [JsonPropertyName("className")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ClassName { get; init; }

    [JsonPropertyName("specName")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SpecName { get; init; }

    [JsonPropertyName("race")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Race { get; init; }

    [JsonPropertyName("gender")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Gender { get; init; }

    [JsonPropertyName("faction")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Faction { get; init; }

    [JsonPropertyName("lastSeen")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? LastSeen { get; init; }

    //on the site developer's account, whose characters carry the developer badge
    [JsonPropertyName("isDeveloper")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsDeveloper { get; init; }
}

//a character on the current ladders, with the names of those ladders
public record LadderPlayer(int Id, string Name, string Realm, string? Faction)
{
    public List<string> Ladders { get; } = new(1);
}

//Tells a hidden character from one that doesn't exist. Blizzard answers "not found" for both, and also for a character
//that was renamed, moved or deleted, so only a character on a current ladder under this very name counts as hidden.
public static class HiddenProfiles
{
    //accents count: with and without one are two different characters
    public static (string Realm, string Name) Key(string realm, string name)
        => (realm.ToLowerInvariant(), name.Normalize().ToLowerInvariant());

    //everyone on the ladders by realm and name. A name the ladders give to two characters, or a character they know
    //under two names, is left out: one of the two is old, and they don't say which
    public static Dictionary<(string Realm, string Name), LadderPlayer> ByName(IReadOnlyDictionary<string, PvpLeaderboard> ladders)
    {
        var byName = new Dictionary<(string Realm, string Name), LadderPlayer>();
        var byId = new Dictionary<int, (string Realm, string Name)>();
        var unclear = new HashSet<(string Realm, string Name)>();
        //one copy of each realm's name instead of one per player
        var realms = new Dictionary<string, string>();
        foreach (var (ladder, leaderboard) in ladders)
        {
            foreach (var entry in leaderboard?.Entries ?? [])
            {
                var character = entry?.Character;
                if (string.IsNullOrEmpty(character?.Name) || string.IsNullOrEmpty(character.Realm?.Slug))
                {
                    continue;
                }
                if (!realms.TryGetValue(character.Realm.Slug, out var realm))
                {
                    realm = character.Realm.Slug.ToLowerInvariant();
                    realms[character.Realm.Slug] = realm;
                }
                var key = Key(realm, character.Name);
                if (byId.TryGetValue(character.Id, out var otherName) && otherName != key)
                {
                    unclear.Add(otherName);
                    unclear.Add(key);
                }
                byId[character.Id] = key;
                if (!byName.TryGetValue(key, out var player))
                {
                    player = new LadderPlayer(character.Id, character.Name, realm, FactionName(entry!.Faction?.Type));
                    byName[key] = player;
                }
                if (player.Id != character.Id)
                {
                    unclear.Add(key);
                }
                //an overall ladder has a row per spec
                if (!player.Ladders.Contains(ladder))
                {
                    player.Ladders.Add(ladder);
                }
            }
        }
        foreach (var key in unclear)
        {
            byName.Remove(key);
        }
        return byName;
    }

    //false when the character is recorded under another name or realm
    public static bool StillNamed(LadderPlayer player, CharacterIdentity? identity)
        => identity == null || Key(identity.Realm, identity.Name) == Key(player.Realm, player.Name);

    //the profile stored with the ladders first, then what the guild rankings kept, then the ladders themselves
    public static HiddenProfile Describe(LadderPlayer player, PvpCharacterSummary? stored, RatedCharacter? rated,
        IReadOnlyList<LadderBracket> brackets, DateTimeOffset? lastPlayed)
    {
        var summary = stored?.charSummary;
        var specLadders = brackets.Where(b => !string.IsNullOrEmpty(b.SpecName) && player.Ladders.Contains(b.Slug)).ToList();
        var className = Known(summary?.CharacterClass?.Name) ?? Known(rated?.ClassName) ?? Known(specLadders.FirstOrDefault()?.ClassName);
        var specName = Known(summary?.ActiveSpec?.Name) ?? Known(rated?.SpecName);
        //only rated as one spec
        if (specName == null && specLadders.Select(b => b.SpecName).Distinct().Count() == 1)
        {
            specName = specLadders[0].SpecName;
        }
        int? level = null;
        if (summary?.Level > 0)
        {
            level = summary.Level;
        }
        return new HiddenProfile
        {
            Name = player.Name,
            Realm = Known(summary?.Realm?.Name),
            RealmSlug = player.Realm,
            Id = player.Id,
            Level = level,
            ClassName = className,
            SpecName = specName,
            Race = Known(summary?.Race?.Name),
            Gender = Known(summary?.Gender?.Name),
            Faction = player.Faction ?? Known(summary?.Faction?.Name),
            LastSeen = LastSeen(summary?.LastLoginTimestamp, lastPlayed)
        };
    }

    //the later of the last login and the last rated game. A time from before the game existed is a missing one
    public static DateTimeOffset? LastSeen(DateTimeOffset? login, DateTimeOffset? played)
    {
        DateTimeOffset? last = null;
        foreach (var time in new[] { login, played })
        {
            if (time != null && time.Value.Year >= 2004 && (last == null || time > last))
            {
                last = time;
            }
        }
        return last;
    }

    private static string? Known(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }
        return value;
    }

    private static string? FactionName(string? type)
    {
        if (type == "ALLIANCE")
        {
            return "Alliance";
        }
        if (type == "HORDE")
        {
            return "Horde";
        }
        return null;
    }
}
