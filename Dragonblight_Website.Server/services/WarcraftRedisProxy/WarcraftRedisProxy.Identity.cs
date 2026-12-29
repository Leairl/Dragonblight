using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;

//A character's profile endpoints: summary, appearance, achievements, equipment, stats and bracket
//ratings. Each comes from Blizzard and is cached, and an empty result is fetched once more in
//case the first call caught Blizzard mid-failure.
partial class WarcraftRedisProxy
{

    private static string IdentityKey(int id, string region, GameFlavor flavor)
    {
        return flavor.KeyPrefix() + "identity-" + region.ToLowerInvariant() + "-" + id;
    }

    public async Task<CharacterIdentity?> GetCharacterIdentity(int id, string region, GameFlavor flavor)
    {
        return await GetRedisData<CharacterIdentity>(IdentityKey(id, region, flavor));
    }
    //Saves who an id is, new or already known. A name or realm that changed goes into the previous names, and into
    //RenamedCharacters, so the old name leads to the new one and is gone from the search.
    //confirmed: Blizzard's profile was just read under this name. Ladders and achievements can be older than a rename,
    //so without it a name the character is known to have left doesn't come back.
    public async Task RecordCharacter(int id, string name, string realm, string region, GameFlavor flavor, bool confirmed = false)
    {
        var db = redis.GetDatabase();
        var ns = GetProfileRegion(region.ToLowerInvariant(), flavor);
        var entry = CharacterIndex.Entry(name, realm, ns);
        var identity = await GetCharacterIdentity(id, region, flavor);
        var changed = identity == null;
        if (identity == null)
        {
            identity = new CharacterIdentity { Id = id, Name = name, Realm = realm };
        }
        else if (CharacterIndex.Entry(identity.Name, identity.Realm, ns) != entry)
        {
            if (!confirmed && await db.HashGetAsync(RenamedCharacters.Key(flavor), entry) == id)
            {
                return;
            }
            changed = true;
            var oldName = identity.Name;
            var oldRealm = identity.Realm;
            //the name it has now can be one it had before
            identity.PreviousNames.RemoveAll(p =>
                p.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase) ||
                p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            identity.PreviousNames.Insert(0, new PreviousCharacterName { Name = oldName, Realm = oldRealm });
            identity.Name = name;
            identity.Realm = realm;
            await LeaveName(id, oldName, oldRealm, ns, flavor);
        }
        if (changed || confirmed)
        {
            await db.HashDeleteAsync(RenamedCharacters.Key(flavor), entry);
        }
        await SaveToRedis(IdentityKey(id, region, flavor), identity, null);
    }

    private async Task LeaveName(int id, string name, string realm, string ns, GameFlavor flavor)
    {
        var db = redis.GetDatabase();
        var profileKey = VersionedKey("GetCharacter" + realm.ToLowerInvariant() + name.ToLowerInvariant() + ns);
        var profile = await GetRedisData<CharacterProfileSummary>(profileKey);
        //someone else already has the name
        if (profile != null && profile.Id > 0 && profile.Id != id)
        {
            return;
        }
        var entry = CharacterIndex.Entry(name, realm, ns);
        await db.HashSetAsync(RenamedCharacters.Key(flavor), entry, id);
        await db.ListRemoveAsync(flavor.KeyPrefix() + "CachedCharacters", entry);
        await db.KeyDeleteAsync(profileKey);
    }

    //The name a character has now, asked for by one it had before. Only for a name Blizzard has no profile for. Null when
    //the name isn't a known old one, or when Blizzard has no profile under the new name either, as for a hidden character.
    public async Task<RenamedCharacter?> FindRenamed(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region.ToLowerInvariant(), flavor);
        var asked = CharacterIndex.Entry(characterName, server, ns);
        var id = await redis.GetDatabase().HashGetAsync(RenamedCharacters.Key(flavor), asked);
        if (!id.HasValue)
        {
            return null;
        }
        var identity = await GetCharacterIdentity((int)id, region, flavor);
        if (identity == null)
        {
            return null;
        }
        //a rename can be undone, so the names before are tried after the current one
        var names = identity.PreviousNames.Select(p => (p.Name, p.Realm)).Prepend((identity.Name, identity.Realm))
            .Where(n => CharacterIndex.Entry(n.Name, n.Realm, ns) != asked)
            .Take(3).ToList();
        foreach (var (name, realm) in names)
        {
            var (profile, _) = await FindCharSummary(realm.ToLowerInvariant(), name.ToLowerInvariant(), region, flavor);
            if (profile != null && profile.Id == identity.Id)
            {
                return new RenamedCharacter(profile.Name, profile.Realm.Slug);
            }
        }
        return null;
    }
}
