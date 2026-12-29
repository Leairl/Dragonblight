using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

//what the LFG pages send and receive

public class LfgCatalogDto
{
    //false on WoW: Forever, which has no arena
    public bool Available { get; set; }
    public List<LfgClassDto> Classes { get; set; } = [];
    public List<string> Regions { get; set; } = [];
    //the rating ranges a queued player can pick, and the one they start with
    public List<int> RatingRanges { get; set; } = [];
    public int DefaultRatingRange { get; set; }
    //the level a character needs to post
    public int PostingLevel { get; set; }
}

public class LfgClassDto
{
    public string Name { get; set; } = "";
    public string Color { get; set; } = "";
    public List<LfgSpecDto> Specs { get; set; } = [];
}

public class LfgSpecDto
{
    //"Class:Spec", as compositions name it
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public LfgRole Role { get; set; }
}

//a character from the player's Battle.net account, with its verified ratings
public class LfgCharacterDto
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public int Level { get; set; }
    public string RealmName { get; set; } = "";
    //the realm as profile links spell it
    public string RealmSlug { get; set; } = "";
    public string Region { get; set; } = "";
    public string ClassName { get; set; } = "";
    //current rating this season (CR), from Blizzard
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    //experience (XP): the highest personal rating among the account's characters of this class, from their statistics
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
    //MoP Classic only; retail has no 5v5
    public int Best5v5 { get; set; }
    //when Blizzard last answered for this character's ratings
    public DateTimeOffset RatingsUpdatedAt { get; set; }
    //hidden from the alt lists on character profiles
    public bool HiddenFromAlts { get; set; }
}

public class LfgAltVisibilityRequest
{
    public long Id { get; set; }
    public bool Hidden { get; set; }
}

public class LfgPostingDto
{
    public long Id { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    //the players wanted beside the poster ("Class:Spec", any-healer, any-dps)
    public List<List<string>> Comps { get; set; } = [];
    public string? Note { get; set; }
    public string? Voice { get; set; }
    public string? Schedule { get; set; }
    public LfgPostingStatus Status { get; set; }
    //the character, with its CR and its class's XP on the poster's account
    public LfgCharacterDto Character { get; set; } = new();
    //the poster's BattleTag, so players can add each other
    public string BattleTag { get; set; } = "";
    //the rating the posting is shown and filtered by: the bracket's CR, else its XP
    public int MatchRating { get; set; }
    public bool Mine { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    //when the poster last used the site signed in; only on the board and the player card
    public DateTimeOffset? LastActiveAt { get; set; }
    //the board's example posting (see LfgBlizzardService.Example): a real character, but nobody to contact
    public bool Example { get; set; }
}

//the board's player card: the posting, and this season's record in each bracket as Blizzard reports it
public class LfgPlayerDto
{
    public LfgPostingDto Posting { get; set; } = new();
    public List<LfgBracketRecordDto> Records { get; set; } = [];
    //"ALLIANCE" or "HORDE", when Blizzard said
    public string? Faction { get; set; }
    //the character's gear from Blizzard: equipped item level and secondary stats in percent; null when unknown
    public LfgGearDto? Gear { get; set; }
    //retail only: Blizzard's rank icon for each title ("Duelist" -> image URL)
    public Dictionary<string, string> TierIcons { get; set; } = [];
}

public class LfgBracketRecordDto
{
    //"2v2", "3v3", on MoP Classic "5v5", and on retail the posted spec's "Shuffle" and "Blitz"
    public string Bracket { get; set; } = "";
    //Blizzard's bracket type, as rating history keys it: "ARENA_3v3", "SHUFFLE", "BLITZ"
    public string Type { get; set; } = "";
    //the spec of a Shuffle or Blitz rating; 0 for the team brackets
    public int SpecId { get; set; }
    //this season's rating; 0 when unplayed
    public int Rating { get; set; }
    //XP: the highest personal rating among the poster's characters of this class; 0 for Shuffle and Blitz,
    //which have no such statistic
    public int Best { get; set; }
    //this season's games in the bracket; 0 when unplayed or when Blizzard didn't answer
    public int Won { get; set; }
    public int Lost { get; set; }
}

public class CreateLfgPostingRequest
{
    public long CharacterId { get; set; }
    public LfgBracket Bracket { get; set; }

    [Required, StringLength(40)]
    public string Spec { get; set; } = "";

    //the players you want beside you ("Class:Spec", any-healer or any-dps).
    //2v2: a healer lists one DPS, a DPS one healer; 3v3: a healer lists two DPS, a DPS a healer and a DPS
    [MinLength(1, ErrorMessage = "Add at least one composition.")]
    public List<List<string>> Comps { get; set; } = [];

    [StringLength(500)]
    public string? Note { get; set; }

    //one of LfgPostingService.VoiceOptions, or nothing
    [StringLength(20)]
    public string? Voice { get; set; }

    [StringLength(80)]
    public string? Schedule { get; set; }
}

public class LfgIdRequest
{
    public long Id { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LfgBoardSort
{
    Newest,
    Rating,
}

public class LfgBoardDto
{
    public List<LfgPostingDto> Items { get; set; } = [];
    public int Total { get; set; }
}

//who is signed in, and their characters and postings in this game
public class LfgMeDto
{
    public bool SignedIn { get; set; }
    public string BattleTag { get; set; } = "";
    public List<LfgCharacterDto> Characters { get; set; } = [];
    public List<LfgPostingDto> Postings { get; set; } = [];
    //what the player is queued for or grouped in, in any game
    public List<LfgQueueEntryDto> Queue { get; set; } = [];
    //the confirmed address match emails go to, and one waiting for its confirmation link
    public string? Email { get; set; }
    public string? PendingEmail { get; set; }
    //false when the site has no mail server set up, so no emails go out
    public bool EmailAvailable { get; set; }
    //the profile icon they picked, if any
    public string? AvatarUrl { get; set; }
}

//one of the player's characters they can use as their profile icon
public class LfgAvatarChoiceDto
{
    //"retail", "classic" or "forever", as the site's paths spell them
    public string Game { get; set; } = "";
    public long CharacterId { get; set; }
    public string Name { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string AvatarUrl { get; set; } = "";
}

//only on a local development run: sign in without Battle.net. A character named here is looked up with the site's
//own API token and stands in for the account's characters (it isn't checked to be yours).
public class LfgDevSignInRequest
{
    [Required, StringLength(64)]
    public string BattleTag { get; set; } = "";

    [StringLength(12)]
    public string? CharacterName { get; set; }

    [StringLength(40)]
    public string? Realm { get; set; }

    [StringLength(4)]
    public string? Region { get; set; }
}

//a problem the player can fix; the message is shown to them
public class LfgException(string message) : Exception(message);

//joining the queue with one of the player's postings
public class LfgQueueRequest
{
    public long PostingId { get; set; }
    //how far apart the group's ratings may be; the default when left out
    public int? RatingRange { get; set; }
}

public class LfgQueueRangeRequest
{
    public long Id { get; set; }
    public int RatingRange { get; set; }
}

public class LfgQueueEntryDto
{
    public long Id { get; set; }
    public long PostingId { get; set; }
    //"retail" or "classic", as the site's paths spell it
    public string Flavor { get; set; } = "";
    public LfgBracket Bracket { get; set; }
    public string SpecKey { get; set; } = "";
    public int Rating { get; set; }
    public int RatingRange { get; set; }
    public LfgQueueStatus Status { get; set; }
    public long? GroupId { get; set; }
    public LfgGroupStatus? GroupStatus { get; set; }
    //whether the player already accepted the group still waiting on the others
    public bool? Accepted { get; set; }
    public DateTimeOffset QueuedAt { get; set; }
}

public class LfgGroupDto
{
    public long Id { get; set; }
    //"retail" or "classic", as the site's paths spell it
    public string Flavor { get; set; } = "";
    public LfgBracket Bracket { get; set; }
    public string Region { get; set; } = "";
    public LfgGroupStatus Status { get; set; }
    public List<LfgGroupMemberDto> Members { get; set; } = [];
    //only once the group formed
    public string? DiscordInviteUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FormedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    public string? ClosedReason { get; set; }
}

public class LfgGroupMemberDto
{
    public string CharacterName { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string RealmSlug { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    public int Rating { get; set; }
    public bool? Accepted { get; set; }
    public bool IsMe { get; set; }
    //only once the group formed
    public string? BattleTag { get; set; }
}

public class LfgGroupRespondRequest
{
    public long GroupId { get; set; }
    public bool Accept { get; set; }
}

public class LfgGroupDiscordRequest
{
    public long GroupId { get; set; }

    [StringLength(200)]
    public string? InviteUrl { get; set; }
}

public class LfgGroupMessageDto
{
    public long Id { get; set; }
    public string AuthorName { get; set; } = "";
    public string Body { get; set; } = "";
    public bool Mine { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class LfgGroupMessageRequest
{
    public long GroupId { get; set; }

    [Required, StringLength(2000, MinimumLength = 1)]
    public string Body { get; set; } = "";
}

public class LfgEmailRequest
{
    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";
}

public class LfgConfirmEmailRequest
{
    [Required, StringLength(100)]
    public string Token { get; set; } = "";
}

public class LfgGearDto
{
    public int ItemLevel { get; set; }
    public double Crit { get; set; }
    public double Haste { get; set; }
    public double Mastery { get; set; }
    public double Versatility { get; set; }
}
