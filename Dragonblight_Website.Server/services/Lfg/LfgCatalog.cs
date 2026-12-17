public record LfgSpec(string Name, LfgRole Role);
public record LfgClass(string Name, string Color, IReadOnlyList<LfgSpec> Specs);

//the classes and specs players can post, per game, and the rules for the compositions they ask for.
//Every group has exactly one healer: 2v2 is a healer and a DPS, 3v3 a healer and two DPS. Tank specs aren't offered.
public static class LfgCatalog
{
    private static LfgSpec H(string n) => new(n, LfgRole.Healer);
    private static LfgSpec M(string n) => new(n, LfgRole.Melee);
    private static LfgSpec R(string n) => new(n, LfgRole.Ranged);
    private static LfgSpec T(string n) => new(n, LfgRole.Tank);

    public static readonly IReadOnlyList<LfgClass> RetailClasses =
    [
        new("Death Knight", "#C41E3A", [T("Blood"), M("Frost"), M("Unholy")]),
        new("Demon Hunter", "#A330C9", [M("Havoc"), T("Vengeance"), R("Devourer")]),
        new("Druid", "#FF7C0A", [R("Balance"), M("Feral"), T("Guardian"), H("Restoration")]),
        new("Evoker", "#33937F", [R("Devastation"), H("Preservation"), R("Augmentation")]),
        new("Hunter", "#AAD372", [R("Beast Mastery"), R("Marksmanship"), M("Survival")]),
        new("Mage", "#3FC7EB", [R("Arcane"), R("Fire"), R("Frost")]),
        new("Monk", "#00FF98", [T("Brewmaster"), H("Mistweaver"), M("Windwalker")]),
        new("Paladin", "#F48CBA", [H("Holy"), T("Protection"), M("Retribution")]),
        new("Priest", "#FFFFFF", [H("Discipline"), H("Holy"), R("Shadow")]),
        new("Rogue", "#FFF468", [M("Assassination"), M("Outlaw"), M("Subtlety")]),
        new("Shaman", "#0070DD", [R("Elemental"), M("Enhancement"), H("Restoration")]),
        new("Warlock", "#8788EE", [R("Affliction"), R("Demonology"), R("Destruction")]),
        new("Warrior", "#C69B6D", [M("Arms"), M("Fury"), T("Protection")]),
    ];

    //Mists of Pandaria: no Demon Hunter or Evoker, Combat instead of Outlaw, and Survival is a ranged spec
    public static readonly IReadOnlyList<LfgClass> MistsClasses =
    [
        new("Death Knight", "#C41E3A", [T("Blood"), M("Frost"), M("Unholy")]),
        new("Druid", "#FF7C0A", [R("Balance"), M("Feral"), T("Guardian"), H("Restoration")]),
        new("Hunter", "#AAD372", [R("Beast Mastery"), R("Marksmanship"), R("Survival")]),
        new("Mage", "#3FC7EB", [R("Arcane"), R("Fire"), R("Frost")]),
        new("Monk", "#00FF98", [T("Brewmaster"), H("Mistweaver"), M("Windwalker")]),
        new("Paladin", "#F48CBA", [H("Holy"), T("Protection"), M("Retribution")]),
        new("Priest", "#FFFFFF", [H("Discipline"), H("Holy"), R("Shadow")]),
        new("Rogue", "#FFF468", [M("Assassination"), M("Combat"), M("Subtlety")]),
        new("Shaman", "#0070DD", [R("Elemental"), M("Enhancement"), H("Restoration")]),
        new("Warlock", "#8788EE", [R("Affliction"), R("Demonology"), R("Destruction")]),
        new("Warrior", "#C69B6D", [M("Arms"), M("Fury"), T("Protection")]),
    ];

    public static readonly IReadOnlyList<string> Regions = ["us", "eu", "kr", "tw"];

    //a composition slot can name a spec ("Priest:Discipline") or take anyone of a kind
    public const string AnyHealer = "any-healer";
    public const string AnyDps = "any-dps";
    public const int MaxComps = 50;

    //LFG runs on retail and MoP Classic; WoW: Forever has no arena
    public static bool HasLfg(GameFlavor game)
    {
        return game == GameFlavor.Retail || game == GameFlavor.MistsClassic;
    }

    //the flavor as the site's paths spell it: /retail/lfg, /classic/lfg, /forever/account
    public static string FlavorSegment(GameFlavor game)
    {
        if (game == GameFlavor.MistsClassic)
        {
            return "classic";
        }
        if (game == GameFlavor.Forever)
        {
            return "forever";
        }
        return "retail";
    }

    //the specs LFG offers: every spec but the tanks
    public static IEnumerable<LfgSpec> Playable(LfgClass c)
    {
        return c.Specs.Where(s => s.Role != LfgRole.Tank);
    }

    public static IReadOnlyList<LfgClass> Classes(GameFlavor game)
    {
        if (game == GameFlavor.MistsClassic)
        {
            return MistsClasses;
        }
        return RetailClasses;
    }

    public static bool ValidRegion(string region)
    {
        return Regions.Contains(region);
    }

    public static LfgClass? Class(GameFlavor game, string name)
    {
        return Classes(game).FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public static LfgSpec? Spec(GameFlavor game, string className, string spec)
    {
        var found = Class(game, className);
        if (found == null)
        {
            return null;
        }
        return found.Specs.FirstOrDefault(s => string.Equals(s.Name, spec, StringComparison.OrdinalIgnoreCase));
    }

    //a spec as players pick it for their partners: "Priest:Discipline"
    public static string SpecKey(string className, string spec)
    {
        return $"{className}:{spec}";
    }

    public static LfgRole? RoleOf(GameFlavor game, string specKey)
    {
        var parts = specKey.Split(':', 2);
        if (parts.Length != 2)
        {
            return null;
        }
        return Spec(game, parts[0], parts[1])?.Role;
    }

    public static bool IsHealerSlot(GameFlavor game, string slot)
    {
        if (slot == AnyHealer)
        {
            return true;
        }
        if (slot == AnyDps)
        {
            return false;
        }
        return RoleOf(game, slot) == LfgRole.Healer;
    }

    //how many of each the poster lists beside them, as every group has exactly one healer:
    //2v2: a healer lists one DPS, a DPS lists one healer; 3v3: a healer lists two DPS, a DPS one healer and one DPS
    public static (int Healers, int Dps) SlotsFor(LfgBracket bracket, LfgRole role)
    {
        var healer = role == LfgRole.Healer;
        if (bracket == LfgBracket.TwoVsTwo)
        {
            if (healer)
            {
                return (0, 1);
            }
            return (1, 0);
        }
        if (healer)
        {
            return (0, 2);
        }
        return (1, 1);
    }

    private static string ShapeText(int healers, int dps)
    {
        if (healers == 0 && dps == 1)
        {
            return "one DPS";
        }
        if (healers == 1 && dps == 0)
        {
            return "one healer";
        }
        if (healers == 0 && dps == 2)
        {
            return "two DPS";
        }
        return "one healer and one DPS";
    }

    //the compositions cleaned up (catalog spelling, healer first, no repeats), or why they can't be used
    public static (List<List<string>>? Comps, string? Error) CheckComps(GameFlavor game, LfgBracket bracket, LfgRole role, IEnumerable<IEnumerable<string>> comps)
    {
        var (healers, dps) = SlotsFor(bracket, role);
        var known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in Classes(game))
        {
            foreach (var s in Playable(c))
            {
                known[SpecKey(c.Name, s.Name)] = SpecKey(c.Name, s.Name);
            }
        }

        var result = new List<List<string>>();
        var seen = new HashSet<string>();
        foreach (var comp in comps)
        {
            var slots = new List<string>();
            foreach (var raw in comp.Select(x => x.Trim()))
            {
                if (raw.Equals(AnyHealer, StringComparison.OrdinalIgnoreCase))
                {
                    slots.Add(AnyHealer);
                }
                else if (raw.Equals(AnyDps, StringComparison.OrdinalIgnoreCase))
                {
                    slots.Add(AnyDps);
                }
                else if (known.TryGetValue(raw, out var key))
                {
                    slots.Add(key);
                }
                else
                {
                    return (null, $"{raw} isn't a class and spec in this game.");
                }
            }
            var healerSlots = slots.Where(x => IsHealerSlot(game, x)).ToList();
            var dpsSlots = slots.Where(x => !IsHealerSlot(game, x)).Order(StringComparer.Ordinal).ToList();
            if (healerSlots.Count != healers || dpsSlots.Count != dps)
            {
                return (null, $"Each composition is {ShapeText(healers, dps)} beside you: every group has exactly one healer.");
            }
            //healer first, then the DPS in a fixed order, so the same composition is never listed twice
            var ordered = healerSlots.Concat(dpsSlots).ToList();
            if (seen.Add(string.Join("+", ordered)))
            {
                result.Add(ordered);
            }
        }
        if (result.Count == 0)
        {
            return (null, "Add at least one composition.");
        }
        if (result.Count > MaxComps)
        {
            return (null, $"You can list up to {MaxComps} compositions.");
        }
        return (result, null);
    }

    //stored as "Priest:Discipline+Mage:Frost|any-healer+Rogue:Subtlety"
    public static string CompsText(IEnumerable<IEnumerable<string>> comps)
    {
        return string.Join("|", comps.Select(c => string.Join("+", c)));
    }

    public static List<List<string>> ParseComps(string text)
    {
        return text
            .Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(c => c.Split('+', StringSplitOptions.RemoveEmptyEntries).ToList())
            .ToList();
    }
}
