using StackExchange.Redis;
using ArgentPonyWarcraftClient.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;
using AspNetCore.Proxy;
using Serilog;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Dragonblight_Website.Server.Controllers;
using Dragonblight_Website.Server.Helpers;
using Dragonblight_Website.Server.Simulation;
var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddJsonFile("appsettings.json", optional: false, reloadOnChange: true);
builder.Configuration.AddJsonFile("appsettings.development", optional: true, reloadOnChange: true);
//the two lines above are added after the defaults, so they outrank them - environment variables and
//command line arguments have to be re-added here to win again, which is what lets a launch profile
//point the app at a redis running somewhere else (localhost rather than the container name)
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);

// Add services to the container.
var configuration = builder.Configuration;
var redisConnectionString = configuration.GetSection("Redis")["ConnectionString"] ?? "localhost:6379";
var battlenetClient = configuration.GetSection("BattlenetApi")["clientId"];
var battlenetSecret = configuration.GetSection("BattlenetApi")["clientSecret"];

builder.Services.AddSerilog((services, lc) => lc
    //ASP.NET Core logs about 7 lines per request at Information, most of the journal on the server.
    //Set before the configuration so Serilog:MinimumLevel:Override in appsettings can still change it
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .ReadFrom.Configuration(configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext()
);

builder.Services.AddProxies();
//the model viewer's files, passed on from Wowhead under /data
builder.Services.AddHttpClient(ModelViewerProxy.ClientName, client => { client.Timeout = TimeSpan.FromSeconds(30); })
    .ConfigurePrimaryHttpMessageHandler(ModelViewerProxy.CreateHandler);
builder.Services.AddSingleton(ModelViewerProxy.Options());
CharacterPictures.AddTo(builder.Services);
builder.Services.AddControllers(options => options.Filters.Add<RequestInputFilter>());
builder.Services.AddVisitorRateLimits();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient("BlizzardForums", client => { client.Timeout = TimeSpan.FromSeconds(20); client.DefaultRequestHeaders.UserAgent.ParseAdd("Dragonblight/1.0"); });
builder.Services.AddHttpClient("WowheadNews", client => { client.Timeout = TimeSpan.FromSeconds(20); client.MaxResponseContentBufferSize = 5 * 1024 * 1024; client.DefaultRequestHeaders.UserAgent.ParseAdd("Dragonblight/1.0"); });
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddWarcraftClients(battlenetClient, battlenetSecret);
builder.Services.AddScoped<IWarcraftRedisProxy, WarcraftRedisProxy>();
//allows other services to create a new dbcontext for the rating history table, which is only written to when a character's games played changes
builder.Services.AddDbContextFactory<HistoryDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("Postgres")));
builder.Services.AddScoped<RatingHistoryService>();
builder.Services.AddScoped<ActivityHistoryService>();
builder.Services.AddScoped<ProfileViewService>();
//damage sims for the compare page: SimulationCraft runs next to the app, one comparison at a time
builder.Services.AddSimulation(configuration);
//LFG: its own tables in the same database, with their own migrations history
builder.Services.AddDbContext<LfgDbContext>(o => o.UseNpgsql(configuration.GetConnectionString("Postgres"),
    npgsql => npgsql.MigrationsHistoryTable(LfgDbContext.MigrationsTable)));
builder.Services.AddScoped<LfgAccountService>();
builder.Services.AddScoped<LfgSession>();
builder.Services.AddSingleton<LfgLimits>();
builder.Services.AddScoped<LfgBlizzardService>();
builder.Services.AddScoped<LfgQueueService>();
builder.Services.AddScoped<LfgEmailService>();
builder.Services.AddHostedService<LfgMaintenance>();
//emails go out in the background through the SMTP server in the Email section (Resend, Gmail, ...)
builder.Services.Configure<EmailOptions>(configuration.GetSection("Email"));
builder.Services.AddSingleton<EmailQueue>();
builder.Services.AddHostedService<EmailSender>();
builder.Services.AddScoped<LfgCharacterService>();
builder.Services.AddScoped<LfgPostingService>();
builder.Services.AddHttpClient("BattleNetLogin", client => { client.Timeout = TimeSpan.FromSeconds(15); });
//supporters: Patreon patrons, and the Twitch channels they add
builder.Services.AddScoped<SupporterService>();
builder.Services.AddScoped<PatreonService>();
builder.Services.AddScoped<TwitchService>();
//Patreon refuses calls without a User-Agent
builder.Services.AddHttpClient("Patreon", client => { client.Timeout = TimeSpan.FromSeconds(15); client.DefaultRequestHeaders.UserAgent.ParseAdd("Dragonblight-Website/1.0"); });
builder.Services.AddHttpClient("Twitch", client => { client.Timeout = TimeSpan.FromSeconds(10); });
//LFG players stay signed in with a cookie after signing in with Battle.net. Without a name of its own the site's keys
//belong to the folder it runs from, which every deploy changes
builder.Services.AddDataProtection().SetApplicationName("Dragonblight");
builder.Services.AddAuthentication(LfgAccountService.Scheme).AddCookie(LfgAccountService.Scheme, LfgSession.Configure);
builder.Services.AddSingleton<LadderRefreshQueue>();
builder.Services.AddScoped<CharacterCacheService>();
builder.Services.AddScoped<GuildRankingService>();
builder.Services.AddSingleton<GuildSpecService>();
builder.Services.AddSingleton<CharacterSearchService>();
builder.Services.AddScoped<AltListService>();
builder.Services.AddScoped<HiddenProfileService>();
builder.Services.AddScoped<ForeverStatsService>();
//guilds to crawl for the Forever stats as soon as one of their members is looked up
builder.Services.AddSingleton<ForeverStatsQueue>();
builder.Services.AddSingleton<ForeverStatsBudget>();
builder.Services.AddSingleton<TwitchStreams>();
builder.Services.AddSingleton<BlueTrackerCache>();
if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") != "NSWAG")
{
    var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
    redisOptions.AbortOnConnectFail = false;
    redisOptions.ConnectRetry = 10;
    redisOptions.ConnectTimeout = 5000;
    redisOptions.SyncTimeout = 5000;
    builder.Services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));
    builder.Services.AddHostedService<BgService>();
    builder.Services.AddHostedService(services => services.GetRequiredService<LadderRefreshQueue>());
    builder.Services.AddHostedService<ForeverStatsJob>();
    builder.Services.AddHostedService<ForeverAltJob>();
}

builder.Services.AddSwaggerDocument(d =>
{
    d.Title = "Dragonblight API";
});
builder.Services.Configure<HostOptions>(hostOptions =>
{
    hostOptions.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore;
});
var app = builder.Build();

//does migration on startup without nswag so the database is updated to latest.
if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") != "NSWAG")
{
    using var history = app.Services.GetRequiredService<IDbContextFactory<HistoryDbContext>>().CreateDbContext();
    //building an index on a big table takes longer than the 30 seconds a command normally gets
    history.Database.SetCommandTimeout(TimeSpan.FromMinutes(30));
    history.Database.Migrate();
    using var lfgScope = app.Services.CreateScope();
    var lfg = lfgScope.ServiceProvider.GetRequiredService<LfgDbContext>();
    lfg.Database.SetCommandTimeout(TimeSpan.FromMinutes(30));
    lfg.Database.Migrate();
}
app.UseSecurityHeaders(app.Environment);
app.UseDefaultFiles();
app.UseStaticFiles();


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseVisitorRateLimits();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapFallbackToFile("/index.html");
CSVLoader.LoadAll();
//in the background, so the first search doesn't wait for it. Without Redis, as for nswag, there is no service
if (Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") != "NSWAG")
{
    _ = app.Services.GetRequiredService<CharacterSearchService>().Warm();
}
//calling character cache service to cache all character data into redis
app.Run();
