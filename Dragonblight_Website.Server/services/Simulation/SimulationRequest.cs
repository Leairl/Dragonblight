using System.Security.Cryptography;
using System.Text;

namespace Dragonblight_Website.Server.Simulation;

public static class SimulationRequest
{
    //raised when the same input should give a different answer
    private const string Method = "1";

    public static SimulationResponse? Unsupported(SimCharacter left, SimCharacter right)
    {
        if (left.ClassToken != right.ClassToken)
        {
            return SimulationResponse.Unsupported("class");
        }
        if (left.SpecToken != right.SpecToken || left.SpecToken == "")
        {
            return SimulationResponse.Unsupported("spec");
        }
        if (left.IsHealer)
        {
            return SimulationResponse.Unsupported("healer");
        }
        if (left.Talents == null || right.Talents == null)
        {
            return SimulationResponse.Unsupported("talents");
        }
        return null;
    }

    //everything that decides the result, so that new gear or talents are a new comparison
    public static string Key(SimCharacter left, SimCharacter right, bool pvp, string version)
    {
        var text = new StringBuilder().Append(Method).Append('|').Append(version).Append('|').Append(pvp);
        foreach (var character in new[] { left, right })
        {
            text.Append('\n').AppendJoin('|', character.ClassToken, character.SpecToken, character.RaceToken, character.Level, character.Talents);
            foreach (var (_, slot) in SimCharacter.Slots)
            {
                if (character.Items.TryGetValue(slot, out var item))
                {
                    text.Append('\n').Append(GearDifference.Text(slot, item, item, item)).Append('|')
                        .AppendJoin(',', item.Secondaries.OrderBy(s => s.Key).Select(s => s.Key + s.Value));
                }
            }
        }
        return "DamageSim-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
