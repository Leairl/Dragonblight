using System.Globalization;
using System.Text.RegularExpressions;
using ArgentPonyWarcraftClient;

namespace Dragonblight_Website.Server.Simulation;

//One equipped item, holding only numbers from Blizzard's API: nothing here can add a line to a SimulationCraft input
public record SimItem
{
    public required string Slot { get; init; }
    public int Id { get; init; }
    public int[] BonusIds { get; init; } = [];
    public int OwnLevel { get; init; }
    //what it is simulated at: its own item level, or its PvP one
    public int Level { get; init; }
    public int EnchantId { get; init; }
    public int[] Gems { get; init; } = [];
    //spells of its equip and use effects, which is where embellishments show
    public int[] Effects { get; init; } = [];
    public bool InSet { get; init; }
    public int Armor { get; init; }
    //secondary stats at its own item level, by SimulationCraft's name
    public IReadOnlyDictionary<string, int> Secondaries { get; init; } = new Dictionary<string, int>();
    //SimulationCraft's options for an item whose stats it gets wrong, see ItemStats
    public string StatOptions { get; init; } = "";

    public string ItemOptions()
    {
        var text = string.Create(CultureInfo.InvariantCulture, $",id={Id}");
        if (BonusIds.Length > 0)
        {
            text += ",bonus_id=" + string.Join("/", BonusIds);
        }
        var level = Level;
        if (StatOptions.StartsWith(",stats=", StringComparison.Ordinal))
        {
            //Stats that are written out are taken as the item's own level's and scaled from there. These are the ones it
            //should end up with, so it stays at its own level.
            level = OwnLevel;
        }
        return text + string.Create(CultureInfo.InvariantCulture, $",ilevel={level}") + StatOptions;
    }
}

//A character as SimulationCraft needs it. Names are never part of it: the input calls everyone by a fixed name.
public partial record SimCharacter
{
    public required string ClassName { get; init; }
    public required string SpecName { get; init; }
    public required string ClassToken { get; init; }
    public required string SpecToken { get; init; }
    public required string RaceToken { get; init; }
    public int Level { get; init; }
    public string? Talents { get; init; }
    public required IReadOnlyDictionary<string, SimItem> Items { get; init; }

    public bool IsHealer
    {
        get { return SpecToken is "restoration" or "holy" or "discipline" or "mistweaver" or "preservation"; }
    }

    //Blizzard's slot types and SimulationCraft's names for them, in character sheet order. Shirt and tabard are left out.
    public static readonly (string Type, string Slot)[] Slots =
    [
        ("HEAD", "head"), ("NECK", "neck"), ("SHOULDER", "shoulders"), ("BACK", "back"), ("CHEST", "chest"), ("WRIST", "wrists"),
        ("HANDS", "hands"), ("WAIST", "waist"), ("LEGS", "legs"), ("FEET", "feet"), ("FINGER_1", "finger1"), ("FINGER_2", "finger2"),
        ("TRINKET_1", "trinket1"), ("TRINKET_2", "trinket2"), ("MAIN_HAND", "main_hand"), ("OFF_HAND", "off_hand")
    ];

    private static readonly Dictionary<string, string> SecondaryNames = new()
    {
        ["CRIT_RATING"] = "crit_rating", ["HASTE_RATING"] = "haste_rating",
        ["MASTERY_RATING"] = "mastery_rating", ["VERSATILITY"] = "versatility_rating"
    };

    [GeneratedRegex(@"\A[A-Za-z0-9+/]+\z")]
    private static partial Regex LoadoutCode();

    public static bool ValidTalents(string? code)
    {
        return code != null && code.Length <= 512 && LoadoutCode().IsMatch(code);
    }

    //"Mag'har Orc" is maghar_orc
    public static string Token(string? name)
    {
        var lower = (name ?? "").ToLowerInvariant().Replace(' ', '_');
        return new string(lower.Where(c => c == '_' || (c >= 'a' && c <= 'z')).ToArray());
    }

    //Fails without equipment, which is Blizzard not answering: the character would be simulated with nothing on
    public static SimCharacter From(CharacterProfileSummary profile, CharacterEquipmentSummary? equipment, CharacterSpecializationsSummary? talents)
    {
        if (equipment?.EquippedItems == null)
        {
            throw new InvalidOperationException("The character's equipment could not be read");
        }
        var specId = profile.ActiveSpec?.Id;
        var spec = talents?.Specializations?.FirstOrDefault(s => s.Specialization?.Id == specId);
        var code = spec?.Loadouts?.FirstOrDefault(l => l.IsActive)?.TalentLoadoutCode;
        if (!ValidTalents(code))
        {
            code = null;
        }
        var items = new Dictionary<string, SimItem>();
        foreach (var equipped in equipment.EquippedItems)
        {
            var slot = Slots.FirstOrDefault(s => s.Type == equipped.Slot?.Type).Slot;
            if (slot != null && equipped.Item != null && equipped.Item.Id > 0)
            {
                items[slot] = ToItem(slot, equipped);
            }
        }
        return new SimCharacter
        {
            ClassName = profile.CharacterClass?.Name ?? "",
            SpecName = profile.ActiveSpec?.Name ?? "",
            ClassToken = Token(profile.CharacterClass?.Name).Replace("_", ""),
            SpecToken = Token(profile.ActiveSpec?.Name),
            RaceToken = Token(profile.Race?.Name),
            Level = profile.Level,
            Talents = code,
            Items = items
        };
    }

    private static SimItem ToItem(string slot, EquippedItem equipped)
    {
        var secondaries = new Dictionary<string, int>();
        foreach (var stat in equipped.Stats ?? [])
        {
            if (stat.IsNegated != true && stat.Type?.Type != null && SecondaryNames.TryGetValue(stat.Type.Type, out var name))
            {
                secondaries[name] = secondaries.GetValueOrDefault(name) + stat.Value;
            }
        }
        return new SimItem
        {
            Slot = slot,
            Id = equipped.Item.Id,
            BonusIds = equipped.BonusList ?? [],
            OwnLevel = (int)(equipped.Level?.Value ?? 0),
            Level = (int)(equipped.Level?.Value ?? 0),
            EnchantId = equipped.Enchantments?.FirstOrDefault(e => e.EnchantmentSlot?.Type == "PERMANENT")?.EnchantmentId ?? 0,
            Gems = (equipped.Sockets ?? []).Where(s => s.Item != null).Select(s => s.Item.Id).ToArray(),
            Effects = (equipped.Spells ?? []).Where(s => s.Spell != null).Select(s => s.Spell.Id).Order().ToArray(),
            InSet = equipped.Set != null,
            Armor = equipped.Armor?.Value ?? 0,
            Secondaries = secondaries
        };
    }
}
