namespace Dragonblight_Website.Server.Simulation;

//what the compare page's sim tab polls for
public record SimulationResponse
{
    //unavailable, unsupported, queued, running, done or failed; ready only for a request that starts nothing
    public required string Status { get; init; }
    //why it is unsupported: class, spec, healer or talents
    public string? Reason { get; init; }
    //how many sims are ahead of this one while it is queued
    public int Position { get; init; }
    //how much of it is done while it is running, 0 to 100
    public int Progress { get; init; }
    public SimulationResult? Result { get; init; }

    public static SimulationResponse Unsupported(string? reason)
    {
        return new SimulationResponse { Status = "unsupported", Reason = reason };
    }
}

//The page turns these round to how much more the left character does.
//Percentages are relative to LeftDps, and positive when the right character's side does more
public record SimulationResult
{
    public required string SpecName { get; init; }
    public required string ClassName { get; init; }
    public bool Pvp { get; init; }
    public double LeftDps { get; init; }
    //the left character in the right one's gear
    public double GearDps { get; init; }
    public double RightDps { get; init; }
    public double GearPercent { get; init; }
    public double TalentsPercent { get; init; }
    public double OverallPercent { get; init; }
    //95% error of one step
    public double ErrorPercent { get; init; }
    public required List<SimulationStep> Steps { get; init; }
    public required SimulationStats LeftStats { get; init; }
    public required SimulationStats RightStats { get; init; }
    public DateTimeOffset SimulatedAt { get; init; }
}

public record SimulationStep
{
    //Blizzard's slot types, where the left character wears it
    public required List<string> Slots { get; init; }
    //item, weapons or set
    public required string Kind { get; init; }
    public double Percent { get; init; }
    public required List<SimulationPart> Parts { get; init; }
}

public record SimulationPart
{
    //item, enchant or gems
    public required string Kind { get; init; }
    public double Percent { get; init; }
}

public record SimulationStats
{
    public int Primary { get; init; }
    public int Crit { get; init; }
    public int Haste { get; init; }
    public int Mastery { get; init; }
    public int Versatility { get; init; }
}
