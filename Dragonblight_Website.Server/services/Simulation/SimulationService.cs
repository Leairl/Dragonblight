namespace Dragonblight_Website.Server.Simulation;

//Answers the compare page: a finished comparison from Redis, or how far along it is
public class SimulationService(IWarcraftRedisProxy characters, SimcRunner runner, SimulationQueue queue, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan KeptFor = TimeSpan.FromHours(24);

    public bool Available
    {
        get { return runner.Available; }
    }

    public async Task<SimCharacter?> Load(string region, string server, string characterName)
    {
        var profile = await characters.GetCharSummary(server, characterName, region, GameFlavor.Retail);
        if (profile == null)
        {
            return null;
        }
        var equipment = await characters.GetCharEquipment(server, characterName, region, GameFlavor.Retail);
        var talents = await characters.GetPlayerTalents(server, characterName, region, GameFlavor.Retail);
        return SimCharacter.From(profile, equipment, talents);
    }

    //Null when the visitor has to wait before asking for another. Without start it only looks: the answer is "ready" for
    //a comparison that would have to be simulated.
    public async Task<SimulationResponse?> Compare(SimCharacter left, SimCharacter right, bool pvp, string? visitor, bool start)
    {
        var unsupported = SimulationRequest.Unsupported(left, right);
        if (unsupported != null)
        {
            return unsupported;
        }
        var key = SimulationRequest.Key(left, right, pvp, runner.Version());
        var cacheKey = characters.ExternalVersionedKey(key);
        var cached = await characters.GetRedisData<SimulationResponse>(cacheKey);
        if (cached != null)
        {
            return cached;
        }
        if (!start)
        {
            var known = queue.Find(key);
            if (known == null || known.Status == "failed")
            {
                return new SimulationResponse { Status = "ready" };
            }
            return known;
        }
        return queue.Join(key, visitor, async (progress, stop) =>
        {
            //runs after the request that asked for it has ended
            await using var scope = scopes.CreateAsyncScope();
            var response = await scope.ServiceProvider.GetRequiredService<GearSimulation>().Run(left, right, pvp, progress, stop);
            if (response.Status != "failed")
            {
                await scope.ServiceProvider.GetRequiredService<IWarcraftRedisProxy>().SaveToRedis(cacheKey, response, KeptFor);
            }
            return response;
        });
    }
}

public class SimulationWorker(SimulationQueue queue) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await queue.RunNext(stoppingToken);
        }
    }
}

public static class SimulationRegistration
{
    public static IServiceCollection AddSimulation(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(SimulationSettings.From(configuration));
        services.AddSingleton<SimcRunner>();
        services.AddSingleton(p => new SimulationQueue(p.GetRequiredService<SimulationSettings>(), TimeProvider.System, p.GetRequiredService<ILogger<SimulationQueue>>()));
        services.AddScoped<PvpItemLevels>();
        services.AddScoped<GearSimulation>();
        services.AddScoped<SimulationService>();
        services.AddHostedService<SimulationWorker>();
        services.AddHttpClient(PvpItemLevels.ClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(20);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Dragonblight/1.0");
        });
        return services;
    }
}
