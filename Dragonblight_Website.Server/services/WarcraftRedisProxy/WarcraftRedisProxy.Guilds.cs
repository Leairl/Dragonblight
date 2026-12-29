using ArgentPonyWarcraftClient;

//Retail and MoP Classic guilds: the guild, its roster, and the class and race names a roster's
//ids stand for. Forever guilds have their own calls, since they have no realm.
partial class WarcraftRedisProxy
{
    public async Task<Guild?> GetGuild(string realmSlug, string guildSlug, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        return await GetBlizzardDataCached<Guild?>("GetGuild" + realmSlug + guildSlug + ns, async () =>
        {
            var result = await warcraftClient.GetGuildAsync(realmSlug, guildSlug, ns, GetRegion(region), GetLocale(region));
            if (result != null && result.Success)
            {
                return result.Value;
            }
            return null;
        }, TimeSpan.FromHours(12));
    }

    public async Task<GuildRoster?> GetGuildRoster(string realmSlug, string guildSlug, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        return await GetBlizzardDataCached<GuildRoster?>("GetGuildRoster" + realmSlug + guildSlug + ns, async () =>
        {
            var result = await warcraftClient.GetGuildRosterAsync(realmSlug, guildSlug, ns, GetRegion(region), GetLocale(region));
            if (result != null && result.Success)
            {
                return result.Value;
            }
            return null;
        }, TimeSpan.FromHours(12));
    }

    //A guild member's spec straight from Blizzard, and none of the rest is cached: a whole guild's profiles would fill
    //Redis for one word each. 0 and "" when Blizzard has no such profile, null when it couldn't answer.
    public async Task<(int CharacterId, string SpecName)?> AskCharacterSpec(string server, string characterName, string region, GameFlavor flavor)
    {
        var ns = GetProfileRegion(region, flavor);
        if (flavor == GameFlavor.Retail)
        {
            var profile = await warcraftClient.GetCharacterProfileSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
            return SpecAnswer(profile, p => (p.Id, p.ActiveSpec?.Name ?? ""));
        }
        //a classic profile doesn't have the spec
        var talents = await warcraftClient.GetCharacterSpecializationsSummaryAsync(server, characterName, ns, GetRegion(region), GetLocale(region));
        return SpecAnswer(talents, t => (t.Character?.Id ?? 0, t.ActiveSpecialization?.Name ?? ""));
    }

    private static (int CharacterId, string SpecName)? SpecAnswer<T>(RequestResult<T>? response, Func<T, (int, string)> read)
    {
        if (response?.Error?.Code == 404)
        {
            return (0, "");
        }
        if (response == null || !response.Success || response.Value == null)
        {
            return null;
        }
        return read(response.Value);
    }

    //class and race names by id, from the flavor's game data
    public async Task<ForeverNameLists?> GetNameLists(string region, GameFlavor flavor)
    {
        var ns = GetStaticRegion(region, flavor);
        return await GetBlizzardDataCached<ForeverNameLists?>("GetNameLists" + ns, async () =>
        {
            var classes = await warcraftClient.GetPlayableClassesIndexAsync(ns, GetRegion(region), GetLocale(region));
            var races = await warcraftClient.GetPlayableRacesIndexAsync(ns, GetRegion(region), GetLocale(region));
            if (!classes.Success || !races.Success)
            {
                return null;
            }
            return new ForeverNameLists
            {
                Classes = classes.Value.Classes.ToDictionary(c => c.Id, c => c.Name),
                Races = races.Value.Races.ToDictionary(r => r.Id, r => r.Name),
            };
        }, TimeSpan.FromDays(7));
    }
}
