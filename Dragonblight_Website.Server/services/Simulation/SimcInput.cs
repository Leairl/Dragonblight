using System.Globalization;

namespace Dragonblight_Website.Server.Simulation;

//The text SimulationCraft reads
public static class SimcInput
{
    public const string ActorName = "Player";

    public static List<string> Actor(SimCharacter character, IReadOnlyDictionary<string, SimItem> items, bool pvp, string setBonuses)
    {
        if (!SimCharacter.ValidTalents(character.Talents))
        {
            throw new ArgumentException("The character has no valid talents");
        }
        var lines = new List<string>
        {
            character.ClassToken + "=" + ActorName,
            string.Create(CultureInfo.InvariantCulture, $"level={character.Level}"),
            "race=" + character.RaceToken,
            "spec=" + character.SpecToken,
            "talents=" + character.Talents
        };
        if (pvp)
        {
            lines.AddRange(["potion=disabled", "food=disabled", "flask=disabled", "augmentation=disabled", "temporary_enchant=disabled"]);
        }
        foreach (var (_, slot) in SimCharacter.Slots)
        {
            if (items.TryGetValue(slot, out var item))
            {
                lines.Add(GearDifference.Text(slot, item, item, item));
            }
        }
        if (setBonuses != "")
        {
            lines.Add("set_bonus=" + setBonuses);
        }
        return lines;
    }

    //goes before the character: SimulationCraft refuses pvp=1 after one
    public static List<string> Fight(bool pvp)
    {
        if (pvp)
        {
            return ["pvp=1", "optimal_raid=0", "max_time=60", "vary_combat_length=0.2"];
        }
        return ["max_time=300", "vary_combat_length=0.2"];
    }

    public static string StateName(ulong state)
    {
        return "s" + state.ToString("x", CultureInfo.InvariantCulture);
    }

    //the left character, and a profile set for each other state of the gear
    public static List<string> States(List<string> actor, GearDifference difference)
    {
        var lines = new List<string>(actor);
        foreach (var state in difference.States().Where(s => s != 0))
        {
            lines.AddRange(difference.Lines(state).Select(l => $"profileset.\"{StateName(state)}\"+={l}"));
        }
        return lines;
    }
}
