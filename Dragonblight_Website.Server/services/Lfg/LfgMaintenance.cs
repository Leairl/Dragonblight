//runs every minute: matches the queue again (players who changed their range, or were freed by a group falling
//apart, can make new groups possible), and asks Patreon about the supporters whose turn it is
public class LfgMaintenance(IServiceScopeFactory scopes, ILogger<LfgMaintenance> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var queue = scope.ServiceProvider.GetRequiredService<LfgQueueService>();
                await queue.MatchAll();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "LFG maintenance run failed");
            }
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<SupporterService>().CheckPatrons();
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(ex, "Checking the Patreon supporters failed");
            }
        }
    }
}
