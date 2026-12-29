using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Controllers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Options;
using Npgsql;

//LFG's sign-in, emails, queue and chat, against a real Postgres. LFG_TEST_POSTGRES names a throwaway server (never the
//site's own); databases are made in it and dropped at the end. Battle.net, Patreon and Blizzard are stand-ins.
//  docker run -d --rm --name lfg_test_pg -e POSTGRES_PASSWORD=test -p 127.0.0.1:5497:5432 postgres:17
//  LFG_TEST_POSTGRES="Host=127.0.0.1;Port=5497;Username=postgres;Password=test" dotnet run
var server = Environment.GetEnvironmentVariable("LFG_TEST_POSTGRES");
if (string.IsNullOrWhiteSpace(server))
{
    throw new Exception("Set LFG_TEST_POSTGRES to a throwaway Postgres server.");
}
if (new NpgsqlConnectionStringBuilder(server).Port == 5432)
{
    throw new Exception("Port 5432 is the site's own Postgres.");
}
var checks = 0;
void Check(bool condition, string message)
{
    if (!condition)
    {
        throw new Exception(message);
    }
    checks++;
}

async Task Sql(string connection, string sql)
{
    await using var c = new NpgsqlConnection(connection);
    await c.OpenAsync();
    await using var command = new NpgsqlCommand(sql, c);
    await command.ExecuteNonQueryAsync();
}
async Task<string> NewDatabase(string name)
{
    await Sql(server, $"DROP DATABASE IF EXISTS {name} WITH (FORCE)");
    await Sql(server, $"CREATE DATABASE {name}");
    return new NpgsqlConnectionStringBuilder(server) { Database = name, IncludeErrorDetail = true }.ConnectionString;
}
LfgDbContext Open(string connection) => new(new DbContextOptionsBuilder<LfgDbContext>()
    .UseNpgsql(connection, o => o.MigrationsHistoryTable(LfgDbContext.MigrationsTable)).Options);

//---- migrations ----
const string insertUser = """INSERT INTO "LfgUsers" ("BattleNetId","BattleTag","CreatedAt","LastSignInAt","LastActiveAt") VALUES ({0},'Old#1',now(),now(),now())""";
var older = await NewDatabase("lfg_older");
using (var db = Open(older))
{
    var migrator = db.GetService<IMigrator>();
    await migrator.MigrateAsync("20261229144313_SupporterNextCharge");
    await Sql(older, string.Format(insertUser, 1));
    await db.Database.MigrateAsync();
    Check((await db.Users.SingleAsync()).SessionVersion == 0, "An existing player gets version 0");
    //the previous release's INSERT doesn't know the column
    await Sql(older, string.Format(insertUser, 2));
    Check(await db.Users.CountAsync(u => u.SessionVersion == 0) == 2, "The previous release can still add players");
    Check(!db.Database.HasPendingModelChanges(), "The snapshot matches the model");
}
var connection = await NewDatabase("lfg_fresh");
using (var db = Open(connection))
{
    await db.Database.MigrateAsync();
    Check(!(await db.Database.GetPendingMigrationsAsync()).Any(), "Every migration applies to an empty database");
}

//---- the site, with stand-ins for everyone else ----
var clock = new TestClock();
var log = new ConcurrentQueue<string>();
var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Lfg:ClientId"] = "id", ["Lfg:ClientSecret"] = "secret",
    ["TwitchApi:clientId"] = "tw", ["TwitchApi:clientSecret"] = "tws",
    ["Patreon:ClientId"] = "p", ["Patreon:ClientSecret"] = "p", ["Patreon:CampaignId"] = "9",
});
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Logging.ClearProviders();
builder.Logging.AddProvider(new ListLogs(log));
//as Program.cs has it
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
var services = builder.Services;
services.AddControllers().AddApplicationPart(typeof(LfgController).Assembly);
services.AddMemoryCache();
services.AddDataProtection().UseEphemeralDataProtectionProvider();
services.AddDbContext<LfgDbContext>(o => o.UseNpgsql(connection, n => n.MigrationsHistoryTable(LfgDbContext.MigrationsTable)));
services.AddScoped<LfgAccountService>();
services.AddScoped<LfgSession>();
services.AddSingleton(new LfgLimits(clock));
services.AddScoped<LfgBlizzardService>();
services.AddScoped<LfgQueueService>();
services.AddScoped<LfgEmailService>();
services.AddScoped<LfgCharacterService>();
services.AddScoped<LfgPostingService>();
services.AddSingleton<EmailQueue>();
services.AddScoped<SupporterService>();
services.AddScoped<PatreonService>();
services.AddScoped<TwitchService>();
services.AddSingleton(_ => new WarcraftClient("id-lfg-test", "secret", new RateLimitedHttpClient(new HttpClient(new Outside()))));
services.AddSingleton(DispatchProxy.Create<IWarcraftRedisProxy, Nothing>());
services.AddHttpClient("BattleNetLogin").ConfigurePrimaryHttpMessageHandler(() => new Outside());
services.AddHttpClient("Twitch").ConfigurePrimaryHttpMessageHandler(() => new Outside());
services.AddHttpClient("Patreon").ConfigurePrimaryHttpMessageHandler(() => new Outside());
services.AddAuthentication(LfgAccountService.Scheme).AddCookie(LfgAccountService.Scheme, LfgSession.Configure);
services.AddAuthorization();
await using var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
await app.StartAsync();
var address = app.Urls.Single();
var mail = app.Services.GetRequiredService<EmailQueue>();

//what waits in the email queue right now
async Task<List<EmailMessage>> Emails()
{
    var list = new List<EmailMessage>();
    using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
    try
    {
        await foreach (var m in mail.ReadAll(stop.Token))
        {
            list.Add(m);
        }
    }
    catch (OperationCanceledException)
    {
        //nothing more is waiting
    }
    return list;
}
async Task<T> With<T>(Func<IServiceProvider, Task<T>> run)
{
    using var scope = app.Services.CreateScope();
    return await run(scope.ServiceProvider);
}
Task Do(Func<IServiceProvider, Task> run) => With(async s => { await run(s); return 0; });
//the message a player gets, or null when it went through
Task<string?> Try(Func<IServiceProvider, Task> run) => With(async s =>
{
    try
    {
        await run(s);
        return null;
    }
    catch (LfgException ex)
    {
        return (string?)ex.Message;
    }
});
async Task<Browser> SignIn(long battleNetId, string problem = "")
{
    var browser = new Browser(address);
    var start = await browser.Get("/api/Lfg/BattleNetSignIn?flavor=classic&return=account");
    var state = Regex.Match(start.Location, "state=([0-9A-F]+)").Groups[1].Value;
    var back = await browser.Get($"/api/Lfg/BattleNetCallback?code={battleNetId}&state={state}");
    Check(back.Location == "/classic/account" + problem, "Signed in and back on the page it started from: " + back.Location);
    return browser;
}
async Task<bool> SignedIn(Browser browser) => (await browser.Get("/api/Lfg/Me")).Json.GetProperty("signedIn").GetBoolean();

//---- sessions ----
var laptop = await SignIn(501);
Check(await SignedIn(laptop), "Signed in with Battle.net");
var set = laptop.LastSet[LfgSession.CookieName];
Check(set.Contains("; secure") && set.Contains("; httponly") && set.Contains("; samesite=lax") && set.Contains("; path=/;") && !set.Contains("domain="), "The cookie is what its __Host- name promises: " + Regex.Replace(set, "=[^;]+", "=..", RegexOptions.None));
Check(laptop.Cookies[LfgAccountService.StateCookie] == "", "The sign-in's own cookie is gone");
var userId = await With(s => s.GetRequiredService<LfgDbContext>().Users.Where(u => u.BattleNetId == 501).Select(u => u.Id).SingleAsync());

//a cookie as the previous release made it: valid, for the same player, with the same keys, but without a version
string Issue(params Claim[] extra)
{
    var options = app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(LfgAccountService.Scheme);
    var identity = new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, userId.ToString()), .. extra], LfgAccountService.Scheme);
    var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity),
        new AuthenticationProperties { IssuedUtc = DateTimeOffset.UtcNow, ExpiresUtc = DateTimeOffset.UtcNow.AddDays(30) }, LfgAccountService.Scheme);
    return options.TicketDataFormat.Protect(ticket);
}
foreach (var name in new[] { LfgSession.OldCookieName, LfgSession.CookieName })
{
    var stolen = new Browser(address);
    stolen.Cookies[name] = Issue();
    Check(!await SignedIn(stolen), $"A leaked cookie no longer signs in, as {name}");
    Check((await stolen.Post("/api/Lfg/RemoveEmail")).Status == HttpStatusCode.Unauthorized, "Nor can it change anything");
}
var made = new Browser(address);
made.Cookies[LfgSession.CookieName] = Issue(new Claim(LfgSession.VersionClaim, "0"));
Check(await SignedIn(made), "The same cookie with the version works, so only the version was missing");
var ahead = new Browser(address);
ahead.Cookies[LfgSession.CookieName] = Issue(new Claim(LfgSession.VersionClaim, "7"));
Check(!await SignedIn(ahead), "A version that isn't theirs yet doesn't work");

var phone = await SignIn(501);
var friend = await SignIn(502);
Check((await new Browser(address).Post("/api/Lfg/SignOutEverywhere")).Status == HttpStatusCode.Unauthorized, "Signed out, there is nothing to sign out");
var copied = new Browser(address);
copied.Cookies[LfgSession.CookieName] = laptop.Cookies[LfgSession.CookieName];
Check((await phone.Post("/api/Lfg/SignOut")).Status == HttpStatusCode.OK && !await SignedIn(phone) && await SignedIn(laptop), "Signing out is for one browser");
phone = await SignIn(501);
Check(!(await phone.Post("/api/Lfg/SignOutEverywhere")).Json.GetProperty("signedIn").GetBoolean(), "Signs out everywhere");
Check(phone.Cookies[LfgSession.CookieName] == "" && !await SignedIn(phone) && !await SignedIn(laptop) && !await SignedIn(copied), "Every browser is signed out, at once");
Check(await SignedIn(friend), "Other players aren't");
laptop = await SignIn(501);
Check(await SignedIn(laptop) && !await SignedIn(copied), "Signing in again works, and the old cookie stays dead");

//---- a database that hangs ----
var sessions = app.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>();
await using (var blocker = new NpgsqlConnection(connection))
{
    await blocker.OpenAsync();
    await using var locked = await blocker.BeginTransactionAsync();
    await new NpgsqlCommand("LOCK TABLE \"LfgUsers\" IN ACCESS EXCLUSIVE MODE", blocker, locked).ExecuteNonQueryAsync();
    sessions.Remove($"lfg-session:{userId}");
    var watch = System.Diagnostics.Stopwatch.StartNew();
    Check(!await SignedIn(laptop) && watch.Elapsed < TimeSpan.FromSeconds(4), $"A page waits 2 seconds for it at most: {watch.Elapsed}");
    watch.Restart();
    Check(!await SignedIn(laptop) && watch.Elapsed < TimeSpan.FromSeconds(1), $"and the next ones don't: {watch.Elapsed}");
    await locked.RollbackAsync();
}
sessions.Remove("lfg-session-unavailable");
Check(await SignedIn(laptop), "The cookie works again once the database does");

//---- signing in ----
Check(await SignedIn(await SignIn(599, "?error=characters-missing")), "Signed in all the same when Blizzard can't list the characters");
var other = new Browser(address);
var theirs = Regex.Match((await laptop.Get("/api/Lfg/BattleNetSignIn")).Location, "state=([0-9A-F]+)").Groups[1].Value;
Check((await other.Get($"/api/Lfg/BattleNetCallback?code=503&state={theirs}")).Location == "/retail/lfg?error=sign-in-expired", "Another browser can't finish someone's sign-in");
await other.Get("/api/Lfg/BattleNetSignIn");
Check((await other.Get($"/api/Lfg/BattleNetCallback?code=503&state={theirs}")).Location.EndsWith("error=sign-in-expired"), "Nor with a sign-in of its own");
other.Cookies[LfgAccountService.StateCookie] = theirs;
Check((await other.Get($"/api/Lfg/BattleNetCallback?code=503&state={theirs}")).Location.EndsWith("error=sign-in-expired"), "Nor with a cookie it made up");
Check((await other.Get("/api/Lfg/BattleNetCallback?error=<b>Call+this+number</b>")).Location == "/retail/lfg?error=sign-in-cancelled", "Only codes go back to the page");
var memory = app.Services.GetRequiredService<Microsoft.Extensions.Caching.Memory.IMemoryCache>() as Microsoft.Extensions.Caching.Memory.MemoryCache;
var held = memory!.Count;
for (var i = 0; i < 500; i++)
{
    await new Browser(address).Get("/api/Lfg/BattleNetSignIn");
}
Check(memory.Count <= held, "Starting sign-ins keeps nothing in memory");

//---- Patreon still connects ----
var toPatreon = await laptop.Get("/api/Supporter/ConnectPatreon?flavor=forever");
var patreonState = Regex.Match(toPatreon.Location, "state=([^&]+)").Groups[1].Value;
Check((await laptop.Get($"/api/Supporter/PatreonCallback?code=x&state={patreonState}")).Location == "/forever/account", "Patreon connects");
var supporter = (await laptop.Get("/api/Supporter/Me")).Json;
Check(supporter.GetProperty("patreonLinked").GetBoolean() && supporter.GetProperty("isSupporter").GetBoolean(), "And the player is a supporter");
Check((await copied.Get("/api/Supporter/ConnectPatreon?flavor=forever")).Location == "/forever/account?error=patreon", "Not with a dead cookie");

//---- Twitch: only the channel they sign in with ----
Check((await friend.Get("/api/Supporter/ConnectTwitch")).Location == "/retail/account?error=twitch", "Only supporters connect Twitch");
var toTwitch = await laptop.Get("/api/Supporter/ConnectTwitch?flavor=classic");
Check(toTwitch.Location.StartsWith("https://id.twitch.tv/oauth2/authorize?") && toTwitch.Location.Contains(Uri.EscapeDataString("https://dragonblight.io/api/Supporter/TwitchCallback")) && toTwitch.Location.Contains("&scope=&"), "Twitch is asked who they are, and for nothing else");
string TwitchState(Answer a) => Regex.Match(a.Location, "state=([^&]+)").Groups[1].Value;
//someone else had typed the channel's name before there was a sign-in
var friendId = await With(s => s.GetRequiredService<LfgDbContext>().Users.Where(u => u.BattleNetId == 502).Select(u => u.Id).SingleAsync());
await Do(async s =>
{
    var db = s.GetRequiredService<LfgDbContext>();
    db.Supporters.Add(new SupporterLink { UserId = friendId, TwitchUserId = "4711", TwitchLogin = "streamer", TwitchTyped = true });
    await db.SaveChangesAsync();
});
Check((await friend.Get($"/api/Supporter/TwitchCallback?code=t&state={TwitchState(toTwitch)}")).Location == "/classic/account?error=twitch", "Another player can't use the answer");
Check((await laptop.Get("/api/Supporter/TwitchCallback?code=t&state=classic-MADEUP")).Location == "/classic/account?error=twitch", "Nor does a made-up state work");
toTwitch = await laptop.Get("/api/Supporter/ConnectTwitch?flavor=classic");
Check((await laptop.Get($"/api/Supporter/PatreonCallback?code=x&state={TwitchState(toTwitch)}")).Location == "/classic/account?error=patreon", "Twitch's state isn't Patreon's");
Check((await laptop.Get($"/api/Supporter/TwitchCallback?code=t&state={TwitchState(toTwitch)}")).Location == "/classic/account", "Twitch connects");
Check((await laptop.Get("/api/Supporter/Me")).Json.GetProperty("twitchLogin").GetString() == "streamer", "with the channel Twitch named");
Check((await friend.Get("/api/Supporter/Me")).Json.GetProperty("twitchLogin").ValueKind == JsonValueKind.Null, "and it is taken back from who typed it");
Check(Outside.Revoked.SequenceEqual(["usertoken"]), "The token isn't kept");
Check((await laptop.Get($"/api/Supporter/TwitchCallback?code=t&state={TwitchState(toTwitch)}")).Location.EndsWith("error=twitch"), "Once");
Check((await laptop.Post("/api/Supporter/SetTwitch", new { login = "xaryu" })).Status == HttpStatusCode.NotFound, "A name can't be typed any more");
Check((await laptop.Post("/api/Supporter/RemoveTwitch")).Json.GetProperty("twitchLogin").ValueKind == JsonValueKind.Null, "They can remove it");
Check((await new Browser(address).Post("/api/Supporter/RemoveTwitch")).Status == HttpStatusCode.Unauthorized, "Only signed in");

//---- the board ----
var seen = new DateTimeOffset(2026, 12, 29, 10, 47, 13, 555, TimeSpan.Zero);
await Do(async s =>
{
    var db = s.GetRequiredService<LfgDbContext>();
    var mine = new LfgCharacter { UserId = userId, BlizzardId = 4242, Name = "Poster", RealmSlug = "dalaran", RealmName = "Dalaran", ClassName = "Mage", Game = GameFlavor.Retail };
    db.Characters.Add(mine);
    await db.SaveChangesAsync();
    db.Postings.Add(new LfgPosting { UserId = userId, CharacterId = mine.Id, Game = GameFlavor.Retail, Spec = "Frost", Status = LfgPostingStatus.Active, CreatedAt = seen });
    await db.SaveChangesAsync();
    await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(x => x.SetProperty(u => u.LastActiveAt, seen));
});
async Task<DateTimeOffset?> SeenBy(long? viewer) => await With(async s => (await s.GetRequiredService<LfgPostingService>()
    .Board(GameFlavor.Retail, null, null, false, null, null, null, null, false, default, 1, 50, viewer)).Items.Single().LastActiveAt);
Check(await SeenBy(null) == new DateTimeOffset(2026, 12, 29, 10, 0, 0, TimeSpan.Zero), "Signed-out visitors only get the hour a player was last seen");
Check(await SeenBy(userId) == seen, "Signed in, the time");
await Do(s => s.GetRequiredService<LfgDbContext>().Postings.ExecuteDeleteAsync());
await Do(s => s.GetRequiredService<LfgDbContext>().Characters.Where(c => c.BlizzardId == 4242).ExecuteDeleteAsync());

//---- email addresses ----
async Task<Answer> SetEmail(Browser browser, string text) => await browser.Post("/api/Lfg/SetEmail", new { email = text });
foreach (var bad in new[] { "Any text <victim@x.com>", "\"Any text\" victim@x.com", "victim@x.com,other@x.com", "victim@x.com;other@x.com", "a b@x.com",
    "victim@x.com\r\nBcc: other@x.com", "\"quoted\"@x.com", "victim", "victim@", new string('a', 250) + "@x.com" })
{
    Check((await SetEmail(laptop, bad)).Status == HttpStatusCode.BadRequest, "Not an address by itself: " + bad);
}
Check((await Emails()).Count == 0, "Nothing was sent to them");
Check((await SetEmail(laptop, " Real.Name+wow@Example.co.uk ")).Status == HttpStatusCode.OK, "A normal address, with the spaces a phone adds");
var sent = await Emails();
Check(sent.Count == 1 && sent[0].To == "Real.Name+wow@Example.co.uk", "Gets its link");

//---- how often ----
await laptop.Post("/api/Lfg/RemoveEmail");
Check((await SetEmail(laptop, "victim@x.com")).Text.Contains("Wait a minute"), "Removing the email doesn't start the minute over");
var delivered = 0;
for (var i = 0; i < 30; i++)
{
    clock.Now += TimeSpan.FromMinutes(2);
    await laptop.Post("/api/Lfg/RemoveEmail");
    await SetEmail(laptop, $"victim{i}@x.com");
    delivered += (await Emails()).Count;
}
Check(delivered == 4, $"One player sends 5 links a day at most, 1 of them above: {delivered}");
clock.Now += TimeSpan.FromDays(2);
delivered = 0;
for (var i = 0; i < 12; i++)
{
    var id = await With(async s => (await s.GetRequiredService<LfgAccountService>().Upsert(9000 + i, $"Many#{i}")).Id);
    clock.Now += TimeSpan.FromMinutes(2);
    await Try(s => s.GetRequiredService<LfgEmailService>().SetEmail(id, $"Victim+{i}@x.com"));
    delivered += (await Emails()).Count;
}
Check(delivered == 5, $"One address gets 5 links a day at most, whoever asks: {delivered}");
clock.Now += TimeSpan.FromDays(2);
delivered = 0;
for (var i = 0; i < 5; i++)
{
    clock.Now += TimeSpan.FromMinutes(2);
    await laptop.Post("/api/Lfg/RemoveEmail");
    await SetEmail(laptop, $"owner+{i}@x.com");
    delivered += (await Emails()).Count;
}
Check(delivered == 2, $"One player sends an address 2 links a day at most: {delivered}");
Check((await SetEmail(friend, "owner@x.com")).Status == HttpStatusCode.OK && (await Emails()).Count == 1, "Its owner still gets theirs");
foreach (var same in new[] { "Real.Name@gmail.com", "realname+x@googlemail.com", "r.e.a.l.name@GMAIL.com.", "realname@\uFF47mail.com" })
{
    Check(LfgEmailService.Mailbox(same) == "realname@gmail.com", "One mailbox: " + same);
}
Check(LfgEmailService.Mailbox("a@b\u00FCcher.de") == LfgEmailService.Mailbox("a@xn--bcher-kva.de") && LfgEmailService.Mailbox("a.b@x.com") != LfgEmailService.Mailbox("ab@x.com"), "A domain in other letters is the same, dots elsewhere aren't");
clock.Now += TimeSpan.FromDays(2);
var atOnce = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => SetEmail(laptop, "me@example.com")));
Check(atOnce.Count(a => a.Status == HttpStatusCode.OK) == 1 && (await Emails()) is { Count: 1 } once && (sent = once) != null, "20 requests at once send one link");

//---- confirming ----
var link = Regex.Match(sent[0].Text, @"https://\S+").Value;
Check(Regex.IsMatch(link, @"^https://dragonblight\.io/retail/account#confirm-email=[0-9a-f]{48}$"), "The link opens the site's page, with the token after the #");
var token = link.Split('=')[1];
var scanner = new Browser(address);
var earlier = await scanner.Get($"/api/Lfg/ConfirmEmail?token={token}");
Check(earlier.Location == $"/retail/account#confirm-email={token}" && earlier.ReferrerPolicy == "no-referrer", "A link from the previous release leads to the same page");
Check((await scanner.Get("/api/Lfg/ConfirmEmail?token=" + Uri.EscapeDataString("x\r\n//evil.com"))).Location.StartsWith("/retail/account#confirm-email=x%0D"), "And nowhere else");
async Task<string?> EmailOf(Browser b) => (await b.Get("/api/Lfg/Me")).Json.GetProperty("email").GetString();
Check(await EmailOf(laptop) == null, "Opening it confirms nothing");
Check((await scanner.Post("/api/Lfg/ConfirmEmail", new { token = "nope" })).Status == HttpStatusCode.BadRequest, "A made-up token");
Check((await scanner.Post("/api/Lfg/ConfirmEmail", new { token })).Status == HttpStatusCode.OK && await EmailOf(laptop) == "me@example.com", "The button does, signed in or not");
Check((await scanner.Post("/api/Lfg/ConfirmEmail", new { token })).Status == HttpStatusCode.BadRequest, "Once");

//---- the email queue ----
var queue = new EmailQueue();
for (var i = 0; i < EmailQueue.Capacity * 2; i++)
{
    queue.Enqueue(new EmailMessage("flood@x.com", "s", "t"));
}
Check(queue.Enqueue(new EmailMessage("real@x.com", "s", "t")), "One address can't fill the queue");
var full = new EmailQueue();
full.Enqueue(new EmailMessage("first@x.com", "s", "t"));
for (var i = 0; i < EmailQueue.Capacity * 2; i++)
{
    full.Enqueue(new EmailMessage($"flood{i}@x.com", "s", "t"));
}
await foreach (var m in full.ReadAll(CancellationToken.None))
{
    Check(m.To == "first@x.com", "A full queue doesn't drop what waits");
    break;
}

//---- without a mail server ----
async Task<string> Logged(string environment)
{
    var lines = new ConcurrentQueue<string>();
    using var logs = LoggerFactory.Create(l => l.AddProvider(new ListLogs(lines)));
    var waiting = new EmailQueue();
    waiting.Enqueue(sent[0]);
    var sender = new EmailSender(waiting, Options.Create(new EmailOptions()), new Env { EnvironmentName = environment }, logs.CreateLogger<EmailSender>());
    await sender.StartAsync(CancellationToken.None);
    for (var i = 0; i < 100 && lines.IsEmpty; i++)
    {
        await Task.Delay(20);
    }
    await sender.StopAsync(CancellationToken.None);
    return string.Join("\n", lines);
}
var production = await Logged("Production");
Check(production.Contains("Email is off") && !production.Contains(token) && !production.Contains("example.com"), "The server's log has no link and no address");
Check((await Logged("Development")).Contains(token), "A development run's has the link");
Check(!log.Any(l => l.Contains(token) || l.Contains("me@example.com") || l.Contains("victim")), "Nor does anything else log them: " + log.FirstOrDefault(l => l.Contains(token) || l.Contains("example.com") || l.Contains("victim")));

//---- the queue ----
var nextPlayer = 100;
//a player with one posting: a healer who takes any DPS, or a DPS who takes any healer (and any DPS in 3v3)
async Task<(long User, long Posting)> Player(bool healer, LfgBracket bracket = LfgBracket.TwoVsTwo, int postings = 1)
{
    var number = Interlocked.Increment(ref nextPlayer);
    return await With(async s =>
    {
        var db = s.GetRequiredService<LfgDbContext>();
        var user = await s.GetRequiredService<LfgAccountService>().Upsert(number, $"Player#{number}");
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.Email, $"player{number}@x.com"));
        var character = new LfgCharacter
        {
            UserId = user.Id, BlizzardId = number, Game = GameFlavor.Retail, Region = "us", Level = 90, Name = $"Player{number}", RealmName = "Area 52", RealmSlug = "area-52",
            ClassName = "Mage", Rating2v2 = 2000, Rating3v3 = 2000,
        };
        if (healer)
        {
            character.ClassName = "Priest";
        }
        db.Characters.Add(character);
        await db.SaveChangesAsync();
        return (user.Id, (await s.GetRequiredService<LfgPostingService>().Create(user.Id, GameFlavor.Retail, Posting(character.Id, healer, bracket))).Id);
    });
}
CreateLfgPostingRequest Posting(long characterId, bool healer, LfgBracket bracket)
{
    var request = new CreateLfgPostingRequest { CharacterId = characterId, Bracket = bracket, Spec = "Frost", Comps = [[LfgCatalog.AnyHealer]] };
    if (healer)
    {
        request.Spec = "Discipline";
        request.Comps = [[LfgCatalog.AnyDps]];
    }
    if (bracket == LfgBracket.ThreeVsThree)
    {
        request.Comps[0].Add(LfgCatalog.AnyDps);
    }
    return request;
}
Task<string?> Enqueue((long User, long Posting) p) => Try(s => s.GetRequiredService<LfgQueueService>().Enqueue(p.User, GameFlavor.Retail, p.Posting, null));
//the group they are in right now
Task<long?> GroupOf((long User, long Posting) p) => With(async s =>
    (await s.GetRequiredService<LfgQueueService>().Mine(p.User)).Select(e => e.GroupId).FirstOrDefault());
Task<string?> Respond((long User, long Posting) p, long group, bool accept) => Try(s => s.GetRequiredService<LfgQueueService>().Respond(p.User, group, accept));
//as if this much time went by since the groups ended
Task Later(TimeSpan time) => Do(async s => await s.GetRequiredService<LfgDbContext>().Groups.Where(g => g.ClosedAt != null)
    .ExecuteUpdateAsync(x => x.SetProperty(g => g.ClosedAt, g => g.ClosedAt - time)));
Task MatchAll() => Do(s => s.GetRequiredService<LfgQueueService>().MatchAll());
async Task EmptyQueue()
{
    await Do(async s => await s.GetRequiredService<LfgDbContext>().QueueEntries.ExecuteUpdateAsync(x => x.SetProperty(e => e.Status, LfgQueueStatus.Left)));
    await Emails();
}

var mage = await Player(false);
var priest = await Player(true);
Check(await Enqueue(mage) == null && await Enqueue(priest) == null, "Both queue");
var group = (await GroupOf(mage))!.Value;
Check(await GroupOf(priest) == group, "And are put together");
var found = await Emails();
Check(found.Count == 2 && found.All(m => m.Text.Contains("Turn off these emails: https://dragonblight.io/retail/account") && m.Html!.Contains("href=\"https://dragonblight.io/retail/account\"")), "Match emails say where to turn them off");
Check(await Respond(mage, group, false) == null, "The mage declines by accident");
var wait = await Enqueue(mage);
Check(wait != null && Regex.IsMatch(wait, "again in ([1-9]|10) seconds?\\.$"), "And waits seconds to queue again: " + wait);
await Later(TimeSpan.FromSeconds(11));
Check(await Enqueue(mage) == null, "Then can");
Check(await GroupOf(mage) == null && await GroupOf(priest) == null, "They aren't put together again right away");
var second = await Player(true);
Check(await Enqueue(second) == null && await GroupOf(mage) == await GroupOf(second) && await GroupOf(mage) != null, "The mage gets someone else at once");
await Respond(second, (await GroupOf(second))!.Value, false);
await Later(TimeSpan.FromMinutes(11));
await MatchAll();
Check(await GroupOf(mage) == await GroupOf(priest) && await GroupOf(mage) != null, "Ten minutes later the first two can meet again");
var shown = await With(async s => await s.GetRequiredService<LfgQueueService>().Group(group, priest.User));
Check(shown.Members.All(m => m.Accepted == null), "The others aren't told who declined");
Check(await Respond(mage, (await GroupOf(mage))!.Value, false) == null, "Declined a second time");
Check((await Enqueue(mage))!.Contains("2 minutes"), "The wait grows");
await Later(TimeSpan.FromMinutes(30));
Check(await Enqueue(mage) == null, "Queues again");
await MatchAll();
Check(await GroupOf(mage) == null && await GroupOf(priest) == null, "The same two aren't put together any more today");
await Later(TimeSpan.FromHours(25));
await MatchAll();
Check(await GroupOf(mage) == await GroupOf(priest) && await GroupOf(mage) != null, "Tomorrow they can be");

//formed, played, closed
group = (await GroupOf(mage))!.Value;
Check(await Respond(mage, group, true) == null && await Respond(priest, group, true) == null, "Both accept");
await Do(s => s.GetRequiredService<LfgQueueService>().SetDiscord(mage.User, new LfgGroupDiscordRequest { GroupId = group, InviteUrl = "https://discord.gg/abc123" }));

//---- chat ----
Task<string?> Say((long User, long Posting) p, string body) => Try(s => s.GetRequiredService<LfgQueueService>().PostMessage(p.User, new LfgGroupMessageRequest { GroupId = group, Body = body }));
var said = await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Say(mage, $"spam {i}")));
Check(said.Count(x => x == null) == 20, "20 messages a minute");
Check(await Say(priest, "hello") == null, "The other player can still talk");
clock.Now += TimeSpan.FromMinutes(1.1);
Check(await Say(mage, "later") == null, "And a minute later so can the first");
Check(await Say(priest, new string('x', 2001)) != null && await Say(priest, new string('x', 2000)) == null, "Up to 2000 characters");
await Sql(connection, $"""INSERT INTO "LfgGroupMessages" ("GroupId","AuthorId","AuthorName","Body","CreatedAt") SELECT {group},{mage.User},'a','m' || i, now() + i * interval '1 second' FROM generate_series(1,300) i""");
var messages = await With(s => s.GetRequiredService<LfgQueueService>().Messages(priest.User, group));
Check(messages.Count == 200 && messages[^1].Body == "m300" && messages[0].Body == "m101", "The last 200, oldest first");

Check(await Try(s => s.GetRequiredService<LfgQueueService>().Close(mage.User, group)) == null, "The mage closes the group");
Check(await Enqueue(mage) == null && await Enqueue(priest) == null, "Closing a formed group isn't declining: both can queue right away");
Check(await GroupOf(mage) == null, "Though not with each other just yet");
await Later(TimeSpan.FromMinutes(11));
await MatchAll();
Check(await GroupOf(mage) != null, "Soon after they can play together again");
await EmptyQueue();

//3v3: the two who didn't decline stay possible partners
var a = await Player(false, LfgBracket.ThreeVsThree);
var b = await Player(false, LfgBracket.ThreeVsThree);
var c3 = await Player(true, LfgBracket.ThreeVsThree);
await Enqueue(a); await Enqueue(b); await Enqueue(c3);
group = (await GroupOf(a))!.Value;
await Respond(a, group, false);
var d = await Player(false, LfgBracket.ThreeVsThree);
await Enqueue(d);
Check(await GroupOf(b) == await GroupOf(c3) && await GroupOf(b) == await GroupOf(d) && await GroupOf(b) != null, "The others get a new third player");
await EmptyQueue();

//someone with many accounts keeps declining one player
var target = await Player(true);
var targetMail = await With(s => s.GetRequiredService<LfgDbContext>().Users.Where(u => u.Id == target.User).Select(u => u.Email!).SingleAsync());
await Enqueue(target);
var received = 0;
for (var i = 0; i < 15; i++)
{
    var account = await Player(false);
    await Enqueue(account);
    if (await GroupOf(account) is { } g)
    {
        await Respond(account, g, false);
    }
    received += (await Emails()).Count(m => m.To == targetMail);
}
Check(received == 6, $"6 match emails an hour at most: {received}");
await EmptyQueue();

//---- at the same time ----
var eager = await Player(false);
var results = await Task.WhenAll(Enumerable.Range(0, 25).Select(_ => Enqueue(eager)));
Check(results.Count(r => r == null) == 1, "Queueing 25 times at once queues once");
var collector = await Player(false);
await Do(async s =>
{
    var db = s.GetRequiredService<LfgDbContext>();
    for (var i = 0; i < 25; i++)
    {
        db.Characters.Add(new LfgCharacter { UserId = collector.User, BlizzardId = 5000 + i, Game = GameFlavor.Retail, Region = "us", Level = 90, Name = $"Alt{i}", RealmName = "Area 52", RealmSlug = "area-52", ClassName = "Mage" });
    }
    await db.SaveChangesAsync();
});
var alts = await With(s => s.GetRequiredService<LfgDbContext>().Characters.Where(x => x.UserId == collector.User && x.BlizzardId >= 5000).Select(x => x.Id).ToListAsync());
await Task.WhenAll(alts.Select(id => Try(s => s.GetRequiredService<LfgPostingService>().Create(collector.User, GameFlavor.Retail, Posting(id, false, LfgBracket.TwoVsTwo)))));
Check(await With(s => s.GetRequiredService<LfgDbContext>().Postings.CountAsync(p => p.UserId == collector.User && p.Status == LfgPostingStatus.Active)) == 10, "25 postings at once stop at 10");
await EmptyQueue();
for (var i = 0; i < 25; i++)
{
    var one = await Player(false);
    var two = await Player(true);
    await Enqueue(one); await Enqueue(two);
    group = (await GroupOf(one))!.Value;
    await Respond(one, group, true);
    await Task.WhenAll(Respond(two, group, true), Respond(one, group, false), Try(s => s.GetRequiredService<LfgQueueService>().LeaveForPosting(two.User, two.Posting)), MatchAll());
    var (status, formed, inGroup) = await With(async s =>
    {
        var db = s.GetRequiredService<LfgDbContext>();
        var g = await db.Groups.SingleAsync(x => x.Id == group);
        return (g.Status, g.FormedAt != null, await db.QueueEntries.CountAsync(e => e.GroupId == group && e.Status == LfgQueueStatus.Matched));
    });
    Check((status == LfgGroupStatus.Formed && formed && inGroup == 2) || (status == LfgGroupStatus.Disbanded && !formed && inGroup == 0),
        $"Accepted and declined at once is one or the other: {status}, formed {formed}, {inGroup} in it");
    await EmptyQueue();
}

await app.StopAsync();
NpgsqlConnection.ClearAllPools();
await Sql(server, "DROP DATABASE lfg_older WITH (FORCE)");
await Sql(server, "DROP DATABASE lfg_fresh WITH (FORCE)");
Console.WriteLine($"{checks} checks passed");

public class TestClock : TimeProvider
{
    public DateTimeOffset Now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => Now;
}

public class Env : IHostEnvironment
{
    public string EnvironmentName { get; set; } = "";
    public string ApplicationName { get; set; } = "";
    public string ContentRootPath { get; set; } = "";
    public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
}

public class ListLogs(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
{
    public ILogger CreateLogger(string categoryName) => this;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => lines.Enqueue(formatter(state, exception) + exception);
    public void Dispose() { }
}

public record Answer(HttpStatusCode Status, string Location, string Text, string ReferrerPolicy)
{
    public JsonElement Json => JsonDocument.Parse(Text).RootElement;
}

//keeps cookies like a browser, though over http, where a real one wouldn't send secure ones
public class Browser(string address)
{
    private static readonly HttpClient Http = new(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false });
    public readonly Dictionary<string, string> Cookies = [];
    //the last Set-Cookie for each, in lower case
    public readonly Dictionary<string, string> LastSet = [];

    public Task<Answer> Get(string path) => Send(new HttpRequestMessage(HttpMethod.Get, address + path));
    public Task<Answer> Post(string path, object? body = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, address + path);
        if (body != null)
        {
            request.Content = JsonContent.Create(body);
        }
        return Send(request);
    }

    private async Task<Answer> Send(HttpRequestMessage request)
    {
        request.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", Cookies.Where(c => c.Value != "").Select(c => $"{c.Key}={c.Value}")));
        using var response = await Http.SendAsync(request);
        if (response.Headers.TryGetValues("Set-Cookie", out var set))
        {
            foreach (var line in set)
            {
                var pair = line.Split(';')[0].Split('=', 2);
                lock (Cookies)
                {
                    Cookies[pair[0]] = pair[1];
                    LastSet[pair[0]] = line.ToLowerInvariant();
                }
            }
        }
        var policy = "";
        if (response.Headers.TryGetValues("Referrer-Policy", out var values))
        {
            policy = values.Single();
        }
        return new Answer(response.StatusCode, response.Headers.Location?.OriginalString ?? "", await response.Content.ReadAsStringAsync(), policy);
    }
}

//Battle.net, Patreon and Blizzard. The sign-in's code is the player's Battle.net id.
public class Outside : HttpMessageHandler
{
    public static readonly ConcurrentQueue<string> Revoked = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.Host + request.RequestUri.AbsolutePath;
        var form = "";
        if (request.Content != null)
        {
            form = await request.Content.ReadAsStringAsync(cancellationToken);
        }
        if (path == "oauth.battle.net/userinfo")
        {
            return Json($$"""{"sub":"{{request.Headers.Authorization!.Parameter}}","battletag":"Someone#{{request.Headers.Authorization.Parameter}}"}""");
        }
        if (path == "id.twitch.tv/oauth2/revoke")
        {
            Revoked.Enqueue(Regex.Match(form, "token=([a-z]+)").Groups[1].Value);
            return Json("{}");
        }
        if (path == "id.twitch.tv/oauth2/token" && form.Contains("client_secret=tws") && form.Contains("grant_type=authorization_code"))
        {
            return Json("""{"access_token":"usertoken","expires_in":14000,"token_type":"bearer"}""");
        }
        if (path == "api.twitch.tv/helix/users" && request.RequestUri.Query == "" && request.Headers.Authorization?.Parameter == "usertoken")
        {
            return Json("""{"data":[{"id":"4711","login":"Streamer"}]}""");
        }
        if (path.EndsWith("/token"))
        {
            var code = Regex.Match(form, "code=([0-9a-z]+)").Groups[1].Value;
            return Json($$"""{"access_token":"{{code}}","refresh_token":"r","token_type":"bearer","expires_in":86399}""");
        }
        if (path == "www.patreon.com/api/oauth2/v2/identity")
        {
            return Json("""{"data":{"id":"77","type":"user","attributes":{}},"included":[{"type":"member","attributes":{"patron_status":"active_patron","currently_entitled_amount_cents":500},"relationships":{"campaign":{"data":{"id":"9","type":"campaign"}}}}]}""");
        }
        if (request.Headers.Authorization?.Parameter == "599" || path.Contains("599"))
        {
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
        return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"code":404,"type":"BLZWEBAPI00000404","detail":"Not Found"}""") };
    }

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

//LFG's tests need nothing from Redis
public class Nothing : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => throw new InvalidOperationException("Not in this test");
}
