//Supporters: an active patron of the site's Patreon campaign, or an account that owns one of the characters in
//SupporterCharacters. They get the badge on every character and their Twitch channel on the home page.
//Kept in LFG's database context, since a supporter is a player who signed in with Battle.net (LfgUser).
public class SupporterLink
{
    //the LfgUser this belongs to; deleting the user deletes this too
    public long UserId { get; set; }
    //the connected Patreon account; null when none is, and one Patreon account belongs to one player at most
    public string? PatreonUserId { get; set; }
    //Patreon's refresh token, encrypted (see PatreonService.Protect); only used to ask Patreon again now and then,
    //in case a webhook was missed. Null once Patreon no longer accepts it.
    public string? PatreonToken { get; set; }
    //an active patron of our campaign, as Patreon last said
    public bool IsPatron { get; set; }
    //when Patreon last said so, and when to ask it again
    public DateTimeOffset? PatreonCheckedAt { get; set; }
    public DateTimeOffset? PatreonNextCheckAt { get; set; }
    //when Patreon charges them next, so what they paid for lasts at least until then; null when Patreon didn't say
    public DateTimeOffset? PatreonNextChargeAt { get; set; }
    //their Twitch channel; the id stays when the channel is renamed. One channel belongs to one player at most.
    public string? TwitchUserId { get; set; }
    public string? TwitchLogin { get; set; }
    //they typed (or cleared) the channel themselves, so the one on their Patreon account no longer fills it in
    public bool TwitchTyped { get; set; }
}

//the characters named as supporters by hand, retail only. Their whole account counts.
public static class SupporterCharacters
{
    public static readonly (string Server, string Name, string Region)[] All =
    [
        ("sargeras", "skide", "us"),
    ];
}

//the characters named as developers by hand, retail only. Their whole account has the developer badge in place of the
//supporter one, and everything else a supporter has.
public static class DeveloperCharacters
{
    public static readonly (string Server, string Name, string Region)[] All =
    [
        ("tichondrius", "jax", "us"),
    ];
}

//the badge of the account a character is on; there is only ever one
public enum AccountBadge
{
    None,
    Supporter,
    Developer,
}

//the signed-in player's supporter settings, for the Account page
public class SupporterStatus
{
    public bool SignedIn { get; set; }
    //the site has a Patreon client set up
    public bool PatreonAvailable { get; set; }
    public bool PatreonLinked { get; set; }
    //linked, but the site can't ask Patreon about them anymore until they connect it again
    public bool PatreonReconnect { get; set; }
    public bool IsSupporter { get; set; }
    public string? TwitchLogin { get; set; }
}

public class SetTwitchRequest
{
    //a channel name, @name or twitch.tv link; null or empty removes the channel
    public string? Login { get; set; }
}

//a request that can't be done, with the message and HTTP status to answer with
public class SupporterException(string message, int status) : Exception(message)
{
    public int Status => status;
}
