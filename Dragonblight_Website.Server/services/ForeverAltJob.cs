using System.Collections.Concurrent;
using System.Threading.Channels;

//Files the Forever stats sample's characters for alt tracking, one pets call each. Kept out of ForeverStatsJob so
//the crawl never waits on it, and slow on purpose: four calls a second at most, out of Blizzard's hundred. Every
//character is read again once a week. Characters whose alt list was just viewed don't wait for that: they come
//through ForeverAltQueue and are read again right away.
public class ForeverAltJob(IServiceProvider serviceProvider, ILogger<ForeverAltJob> logger) : BackgroundService
{
    private static readonly TimeSpan BetweenCalls = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan FileAgainAfter = TimeSpan.FromDays(7);
    //about twenty minutes of calls, then the sample is read again for characters it gained
    private const int MaxPerRun = 2500;
    //Blizzard is down or limiting us: leave the rest for the next run
    private const int MaxFailuresInARow = 10;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.WhenAll(RunHourly(stoppingToken), RefreshViewed(stoppingToken));
    }

    private async Task RefreshViewed(CancellationToken stoppingToken)
    {
        await foreach (var (characterSlug, region) in ForeverAltQueue.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                using var scope = serviceProvider.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IWarcraftRedisProxy>().RefreshForeverAlt(characterSlug, region);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not refresh the Forever alts of {Slug} in {Region}.", characterSlug, region);
            }
            await Task.Delay(BetweenCalls, stoppingToken);
        }
    }

    private async Task RunHourly(CancellationToken stoppingToken)
    {
        //the stats crawl's first run fills the sample first
        await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                //the first pass has thousands to file, so it goes on until none are left
                while (await Run(stoppingToken))
                {
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Error filing Forever characters for alt tracking.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    //true when it stopped at MaxPerRun with more left to file
    private async Task<bool> Run(CancellationToken stoppingToken)
    {
        using var scope = serviceProvider.CreateScope();
        var warcraftCachedData = scope.ServiceProvider.GetRequiredService<IWarcraftRedisProxy>();
        var sample = await warcraftCachedData.GetForeverStatsCharacters();
        var due = await warcraftCachedData.ForeverCharactersToFile(sample, DateTimeOffset.UtcNow - FileAgainAfter);
        var filed = 0;
        var failuresInARow = 0;
        foreach (var character in due.Take(MaxPerRun))
        {
            var filing = await warcraftCachedData.CrawlForeverPets(character);
            if (filing == ForeverAltFiling.Failed)
            {
                failuresInARow++;
                if (failuresInARow == MaxFailuresInARow)
                {
                    logger.LogWarning("Forever alts: Blizzard keeps failing, leaving the rest for the next run.");
                    return false;
                }
            }
            else
            {
                failuresInARow = 0;
                filed++;
            }
            await Task.Delay(BetweenCalls, stoppingToken);
        }
        if (filed > 0)
        {
            logger.LogInformation("Forever alts: filed {Filed} of {Due} characters.", filed, due.Count);
        }
        return due.Count > MaxPerRun && filed > 0;
    }
}

//Characters whose alt list was answered from an old record, for ForeverAltJob to read again. A character queued in
//the last hour isn't queued again.
public static class ForeverAltQueue
{
    private static readonly Channel<(string CharacterSlug, string Region)> characters = Channel.CreateBounded<(string, string)>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropWrite });
    private static readonly ConcurrentDictionary<string, DateTimeOffset> queuedAt = new();

    public static ChannelReader<(string CharacterSlug, string Region)> Reader => characters.Reader;

    public static void Add(string characterSlug, string region)
    {
        var key = region + ":" + characterSlug;
        var now = DateTimeOffset.UtcNow;
        if (queuedAt.TryGetValue(key, out var last) && now - last < TimeSpan.FromHours(1))
        {
            return;
        }
        queuedAt[key] = now;
        characters.Writer.TryWrite((characterSlug, region));
    }
}
