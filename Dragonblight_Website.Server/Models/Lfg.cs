using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;

//LFG: players find arena partners. They sign in with Battle.net (wow.profile scope) and their characters are read from
//their account, so nobody can post a character that isn't theirs. Ratings come from Blizzard too: the current rating
//this season (CR) from the character's bracket, and experience (XP) from the in-game statistic "highest personal
//rating", taken from the best character of the same class on the account. Retail and MoP Classic each have their own
//characters and board.

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LfgBracket
{
    TwoVsTwo,
    ThreeVsThree,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LfgRole
{
    Healer,
    Melee,
    Ranged,
    Tank,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LfgPostingStatus
{
    Active,
    Closed,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LfgQueueStatus
{
    //searching for a group
    Queued,
    //in a group, proposed or formed
    Matched,
    //left, or declined a group
    Left,
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LfgGroupStatus
{
    //found by the queue, waiting (with no time limit) for everyone to accept
    Proposed,
    //everyone accepted
    Formed,
    //fell apart before forming, or a member closed it
    Disbanded,
}

//someone who signed in with Battle.net
public class LfgUser
{
    public long Id { get; set; }
    //Battle.net's account id (the OpenID "sub"); the same person always gets the same row
    public long BattleNetId { get; set; }
    public string BattleTag { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset LastSignInAt { get; set; }
    //where match emails go, once the player confirmed it from the link we sent; Battle.net doesn't share emails
    public string? Email { get; set; }
    //an address waiting for its confirmation link, the SHA-256 of that link's token, and when the link stops working
    public string? PendingEmail { get; set; }
    public string? EmailTokenHash { get; set; }
    public DateTimeOffset? EmailTokenExpiresAt { get; set; }
    //the profile icon: the Blizzard portrait of one of their characters, which they picked
    public string? AvatarUrl { get; set; }
    //the last time they used the site signed in (sign-in, or opening LFG or the Account page; updated every few minutes)
    public DateTimeOffset LastActiveAt { get; set; }
    //sign-in cookies carry this number and stop working once it is raised ("Sign out everywhere", see LfgSession)
    public int SessionVersion { get; set; }
}

//a character on the player's Battle.net account, with the ratings Blizzard reported for it
public class LfgCharacter
{
    public long Id { get; set; }
    public long UserId { get; set; }
    //Blizzard's character id, unique within a region; 0 only on rows from before characters were verified
    public long BlizzardId { get; set; }
    public int Level { get; set; }
    //Retail or MistsClassic
    public GameFlavor Game { get; set; }
    //us, eu, kr or tw
    public string Region { get; set; } = "us";
    public string Name { get; set; } = "";
    //the realm's name and slug ("Mal'Ganis" -> "malganis"), as Blizzard gives them
    public string RealmSlug { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string ClassName { get; set; } = "";
    //current rating this season (CR), from the character's bracket; 0 when unrated
    public int Rating2v2 { get; set; }
    public int Rating3v3 { get; set; }
    //this character's own highest personal rating, from its statistics; never below the current rating.
    //A posting's XP is the best of these among the account's characters of the same class.
    public int Best2v2 { get; set; }
    public int Best3v3 { get; set; }
    //MoP Classic only: there's no 5v5 to post in, but its XP is shown with the others
    public int Best5v5 { get; set; }
    //when Blizzard last answered for this character's ratings
    public DateTimeOffset RatingsUpdatedAt { get; set; }
    //the owner hid it from alt tracking: it isn't listed as anyone's alt, and its own profile lists no alts
    public bool HiddenFromAlts { get; set; }
    //false once the character left the player's account; the row stays for the postings it had
    public bool Active { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }
}

//"I play this spec on this character and want to play this bracket with these players beside me"
public class LfgPosting
{
    public long Id { get; set; }
    public long UserId { get; set; }
    public long CharacterId { get; set; }
    public GameFlavor Game { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    //the players wanted beside the poster, as "Class:Spec" keys or any-healer / any-dps, joined with + within a
    //composition and | between them (see LfgCatalog.CheckComps)
    public string Comps { get; set; } = "";
    public string? Note { get; set; }
    //how they talk in games: one of LfgPostingService.VoiceOptions; null when they didn't say
    public string? Voice { get; set; }
    //when they play, in their own words ("Mon-Thu 7-11 PM EST")
    public string? Schedule { get; set; }
    public LfgPostingStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

//a posting waiting in the queue; the rating and compositions are copied from the posting when it joins
public class LfgQueueEntry
{
    public long Id { get; set; }
    public long PostingId { get; set; }
    public long UserId { get; set; }
    public GameFlavor Game { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Region { get; set; } = "us";
    public LfgRole Role { get; set; }
    //"Class:Spec" of the posting, as other players' compositions name it
    public string SpecKey { get; set; } = "";
    public int Rating { get; set; }
    public string Comps { get; set; } = "";
    //how far apart the group's ratings may be, as this player allows
    public int RatingRange { get; set; }
    public LfgQueueStatus Status { get; set; }
    public long? GroupId { get; set; }
    //when it joined; kept when a group falls apart, so the player keeps their place
    public DateTimeOffset QueuedAt { get; set; }
}

//players the queue put together
public class LfgGroup
{
    public long Id { get; set; }
    public GameFlavor Game { get; set; }
    public LfgBracket Bracket { get; set; }
    public string Region { get; set; } = "us";
    public LfgGroupStatus Status { get; set; }
    //an invite a member shared, once the group formed
    public string? DiscordInviteUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? FormedAt { get; set; }
    public DateTimeOffset? ClosedAt { get; set; }
    //why it ended: "declined", or "closed by" the BattleTag of the member who closed it
    public string? ClosedReason { get; set; }
}

//one player in a group, with their character as it was when matched
public class LfgGroupMember
{
    public long Id { get; set; }
    public long GroupId { get; set; }
    public long EntryId { get; set; }
    public long UserId { get; set; }
    public long CharacterId { get; set; }
    public string CharacterName { get; set; } = "";
    public string RealmName { get; set; } = "";
    public string RealmSlug { get; set; } = "";
    public string ClassName { get; set; } = "";
    public string Spec { get; set; } = "";
    public LfgRole Role { get; set; }
    public int Rating { get; set; }
    //null until they answer; false for whoever declined the group, or closed it once formed
    public bool? Accepted { get; set; }
    public DateTimeOffset? RespondedAt { get; set; }
}

//the chat on a formed group's page
public class LfgGroupMessage
{
    public long Id { get; set; }
    public long GroupId { get; set; }
    public long AuthorId { get; set; }
    public string AuthorName { get; set; } = "";
    public string Body { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
}

//LFG's own tables, in the same Postgres database as the rating history but with their own migrations
public class LfgDbContext(DbContextOptions<LfgDbContext> options) : DbContext(options)
{
    public const string MigrationsTable = "__LfgMigrationsHistory";

    public DbSet<LfgUser> Users => Set<LfgUser>();
    public DbSet<LfgCharacter> Characters => Set<LfgCharacter>();
    public DbSet<LfgPosting> Postings => Set<LfgPosting>();
    public DbSet<LfgQueueEntry> QueueEntries => Set<LfgQueueEntry>();
    public DbSet<LfgGroup> Groups => Set<LfgGroup>();
    public DbSet<LfgGroupMember> GroupMembers => Set<LfgGroupMember>();
    public DbSet<LfgGroupMessage> GroupMessages => Set<LfgGroupMessage>();
    public DbSet<SupporterLink> Supporters => Set<SupporterLink>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LfgUser>(e =>
        {
            e.ToTable("LfgUsers");
            e.Property(x => x.BattleTag).HasMaxLength(64);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.PendingEmail).HasMaxLength(254);
            e.Property(x => x.EmailTokenHash).HasMaxLength(64);
            e.Property(x => x.AvatarUrl).HasMaxLength(300);
            e.HasIndex(x => x.EmailTokenHash);
            e.HasIndex(x => x.BattleNetId).IsUnique();
        });

        modelBuilder.Entity<LfgCharacter>(e =>
        {
            e.ToTable("LfgCharacters");
            e.Property(x => x.Game).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Region).HasMaxLength(4);
            e.Property(x => x.Name).HasMaxLength(40);
            e.Property(x => x.RealmSlug).HasMaxLength(80);
            e.Property(x => x.RealmName).HasMaxLength(80);
            e.Property(x => x.ClassName).HasMaxLength(40);
            e.HasOne<LfgUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.UserId, x.Game, x.Region, x.RealmSlug, x.Name });
            //one row per account character; rows from before verification have no Blizzard id
            e.HasIndex(x => new { x.UserId, x.Game, x.Region, x.BlizzardId }).IsUnique().HasFilter("\"BlizzardId\" > 0");
            e.HasIndex(x => new { x.Game, x.Region, x.BlizzardId });
        });

        modelBuilder.Entity<LfgPosting>(e =>
        {
            e.ToTable("LfgPostings");
            e.Property(x => x.Game).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bracket).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Spec).HasMaxLength(40);
            e.Property(x => x.Comps).HasMaxLength(8000);
            e.Property(x => x.Note).HasMaxLength(500);
            e.HasOne<LfgUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LfgCharacter>().WithMany().HasForeignKey(x => x.CharacterId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.Game, x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.Status });
        });

        modelBuilder.Entity<LfgQueueEntry>(e =>
        {
            e.ToTable("LfgQueueEntries");
            e.Property(x => x.Game).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bracket).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Region).HasMaxLength(4);
            e.Property(x => x.SpecKey).HasMaxLength(80);
            e.Property(x => x.Comps).HasMaxLength(8000);
            e.HasOne<LfgUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<LfgPosting>().WithMany().HasForeignKey(x => x.PostingId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.Status, x.Game, x.Bracket, x.Region, x.Rating });
            e.HasIndex(x => new { x.UserId, x.Status });
            e.HasIndex(x => x.GroupId);
        });

        modelBuilder.Entity<LfgGroup>(e =>
        {
            e.ToTable("LfgGroups");
            e.Property(x => x.Game).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bracket).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Region).HasMaxLength(4);
            e.Property(x => x.DiscordInviteUrl).HasMaxLength(200);
            e.Property(x => x.ClosedReason).HasMaxLength(100);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
        });

        modelBuilder.Entity<LfgGroupMember>(e =>
        {
            e.ToTable("LfgGroupMembers");
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.CharacterName).HasMaxLength(40);
            e.Property(x => x.RealmName).HasMaxLength(80);
            e.Property(x => x.RealmSlug).HasMaxLength(80);
            e.Property(x => x.ClassName).HasMaxLength(40);
            e.Property(x => x.Spec).HasMaxLength(40);
            e.HasOne<LfgGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<LfgUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.GroupId, x.UserId });
            e.HasIndex(x => x.UserId);
        });

        modelBuilder.Entity<LfgGroupMessage>(e =>
        {
            e.ToTable("LfgGroupMessages");
            e.Property(x => x.AuthorName).HasMaxLength(64);
            e.Property(x => x.Body).HasMaxLength(2000);
            e.HasOne<LfgGroup>().WithMany().HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.GroupId, x.CreatedAt });
        });

        modelBuilder.Entity<SupporterLink>(e =>
        {
            e.ToTable("SupporterLinks");
            e.HasKey(x => x.UserId);
            e.Property(x => x.UserId).ValueGeneratedNever();
            e.Property(x => x.PatreonUserId).HasMaxLength(40);
            e.Property(x => x.TwitchUserId).HasMaxLength(40);
            e.Property(x => x.TwitchLogin).HasMaxLength(25);
            e.HasOne<LfgUser>().WithOne().HasForeignKey<SupporterLink>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            //one Patreon account and one Twitch channel per player; players without one don't clash
            e.HasIndex(x => x.PatreonUserId).IsUnique();
            e.HasIndex(x => x.TwitchUserId).IsUnique();
        });
    }
}
