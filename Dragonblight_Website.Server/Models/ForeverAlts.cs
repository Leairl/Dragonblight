//A WoW: Forever character as filed for alt tracking, with the pets that tell its account.
public class ForeverAltCharacter
{
    public int Id { get; set; }
    public required string Region { get; set; }
    //"name-surname"
    public required string Slug { get; set; }
    public string Name { get; set; } = "";
    public string RulesetName { get; set; } = "";
    public string ClassName { get; set; } = "";
    public int Level { get; set; }
    //the talent tree with the most points, empty when none are spent; null when it isn't known, as on records
    //saved before this was added
    public string? SpecName { get; set; }
    //lowest first, see ForeverPetMatch.Filed
    public int[] PetIds { get; set; } = [];
    public DateTimeOffset FiledAt { get; set; }
}

//A character and the other characters on its account.
public record ForeverAltList(ForeverAltCharacter Self, List<ForeverAltCharacter> Alts);

//How filing one character's pets went. Missing is a character Blizzard has no collections for.
public enum ForeverAltFiling
{
    Filed,
    Missing,
    Failed,
}
