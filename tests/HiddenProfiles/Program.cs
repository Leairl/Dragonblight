using System.Net;
using System.Text;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Helpers;

//Telling a hidden character from one that doesn't exist, and what is shown of them.
//No credentials, Blizzard requests or running Redis required.
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception(message);
    }
    checks++;
}

PvpLeaderboardEntry Entry(int id, string name, string realm = "ravencrest", string faction = "ALLIANCE") => new()
{
    Character = new Profile { Id = id, Name = name, Realm = new RealmReferenceWithoutName { Slug = realm } },
    Faction = new EnumTypeWithoutName { Type = faction },
};
PvpLeaderboard Ladder(params PvpLeaderboardEntry[] entries) => new() { Entries = entries };

//---- who is on the ladders ----
var players = HiddenProfiles.ByName(new Dictionary<string, PvpLeaderboard>
{
    ["3v3"] = Ladder(Entry(1, "Wonderchìld"), Entry(2, "Old"), Entry(3, "Shared"), Entry(5, "Plain", "twisting-nether", "HORDE")),
    ["shuffle-priest-shadow"] = Ladder(Entry(1, "Wonderchìld"), Entry(2, "New"), Entry(4, "Shared")),
    ["shuffle-overall"] = Ladder(Entry(1, "Wonderchìld"), Entry(1, "Wonderchìld")),
});
var found = players.GetValueOrDefault(HiddenProfiles.Key("Ravencrest", "wonderchìld"))!;
Check(found.Id == 1 && found.Name == "Wonderchìld", "Found by the name as it is typed in the address");
Check(found.Ladders.Count == 3, "Each of their ladders is listed once");
Check(players.ContainsKey(HiddenProfiles.Key("ravencrest", "wonderchi\u0300ld")), "An accent typed as two characters is the same name");
Check(!players.ContainsKey(HiddenProfiles.Key("ravencrest", "wonderchild")), "Without the accent it is another character");
Check(!players.ContainsKey(HiddenProfiles.Key("silvermoon", "wonderchìld")), "Another realm is another character");
Check(!players.ContainsKey(HiddenProfiles.Key("ravencrest", "old")) && !players.ContainsKey(HiddenProfiles.Key("ravencrest", "new")), "A character with two names is left out");
Check(!players.ContainsKey(HiddenProfiles.Key("ravencrest", "shared")), "A name with two characters is left out");
Check(players[HiddenProfiles.Key("twisting-nether", "plain")].Faction == "Horde", "The faction is the ladder's");
Check(HiddenProfiles.ByName(new Dictionary<string, PvpLeaderboard> { ["3v3"] = new() }).Count == 0, "An empty ladder has nobody");

//---- the recorded name ----
Check(HiddenProfiles.StillNamed(found, null), "Nothing recorded doesn't speak against them");
Check(HiddenProfiles.StillNamed(found, new CharacterIdentity { Id = 1, Name = "Wonderchìld", Realm = "ravencrest" }), "The same name");
Check(!HiddenProfiles.StillNamed(found, new CharacterIdentity { Id = 1, Name = "Renamed", Realm = "ravencrest" }), "Renamed since");
Check(!HiddenProfiles.StillNamed(found, new CharacterIdentity { Id = 1, Name = "Wonderchìld", Realm = "silvermoon" }), "Moved since");

//---- what is shown ----
var login = new DateTimeOffset(2026, 12, 25, 23, 43, 45, TimeSpan.Zero);
List<LadderBracket> brackets =
[
    new() { Slug = "3v3", Ladder = "3v3" },
    new() { Slug = "shuffle-priest-shadow", Ladder = "shuffle", ClassName = "Priest", SpecName = "Shadow" },
    new() { Slug = "shuffle-priest-holy", Ladder = "shuffle", ClassName = "Priest", SpecName = "Holy" },
];
var stored = new PvpCharacterSummary
{
    PvpEntry = Entry(1, "Wonderchìld"),
    spec = "shadow",
    charSummary = new CharacterProfileSummary
    {
        Id = 1,
        Level = 90,
        CharacterClass = new PlayableClassReference { Name = "Priest" },
        ActiveSpec = new PlayableSpecializationReference { Name = "Shadow" },
        Race = new PlayableRaceReference { Name = "Night Elf" },
        Gender = new EnumType { Name = "Female" },
        Realm = new RealmReference { Name = "Ravencrest", Slug = "ravencrest" },
        LastLoginTimestamp = login,
    },
};
var full = HiddenProfiles.Describe(found, stored, null, brackets, login.AddDays(-1));
Check(full.Level == 90 && full.ClassName == "Priest" && full.SpecName == "Shadow" && full.Race == "Night Elf" && full.Gender == "Female"
    && full.Faction == "Alliance" && full.Realm == "Ravencrest" && full.LastSeen == login, "Everything stored is shown");
var bare = HiddenProfiles.Describe(found, null, null, brackets, null);
Check(bare.Name == "Wonderchìld" && bare.ClassName == "Priest" && bare.SpecName == "Shadow", "The spec's own ladder gives the class and spec");
Check(bare.Level == null && bare.Race == null && bare.Gender == null && bare.LastSeen == null, "What isn't known is left out");
var team = HiddenProfiles.Describe(new LadderPlayer(9, "Team", "ravencrest", null) { Ladders = { "3v3" } }, null, null, brackets, null);
Check(team.ClassName == null && team.SpecName == null && team.Faction == null, "A team ladder says nothing about the class");
var two = HiddenProfiles.Describe(new LadderPlayer(9, "Two", "ravencrest", null) { Ladders = { "shuffle-priest-shadow", "shuffle-priest-holy" } }, null, null, brackets, null);
Check(two.ClassName == "Priest" && two.SpecName == null, "Two rated specs don't say which one they are in");
Check(HiddenProfiles.LastSeen(login, login.AddHours(1)) == login.AddHours(1), "The later time counts");
Check(HiddenProfiles.LastSeen(default(DateTimeOffset), null) == null && HiddenProfiles.LastSeen(DateTimeOffset.UnixEpoch, null) == null, "A missing login is no time");

//---- Blizzard's answers: only a 404 is "not found" ----
async Task<int?> Code(HttpStatusCode status, string body)
{
    using var limited = new RateLimitedHttpClient(new HttpClient(new Answer(status, body)));
    var client = new WarcraftClient("id-" + status + body.Length, "secret", limited);
    var result = await client.GetCharacterProfileSummaryAsync("ravencrest", "wonderchìld", "profile-eu", Region.Europe, Locale.en_GB);
    return result?.Error?.Code;
}
Check(await Code(HttpStatusCode.NotFound, """{"code":404,"type":"BLZWEBAPI00000404","detail":"Not Found"}""") == 404, "A missing profile");
Check(await Code(HttpStatusCode.InternalServerError, "Downstream Error") != 404, "An error from Blizzard");
Check(await Code(HttpStatusCode.ServiceUnavailable, "") != 404, "Blizzard is down");
Check(await Code(HttpStatusCode.TooManyRequests, """{"code":429,"type":"x","detail":"y"}""") != 404, "Too many requests");

Console.WriteLine($"{checks} checks passed");

public class Answer(HttpStatusCode status, string body) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.AbsolutePath == "/oauth/token")
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"access_token":"t","token_type":"bearer","expires_in":86399}""") });
        }
        return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) });
    }
}
