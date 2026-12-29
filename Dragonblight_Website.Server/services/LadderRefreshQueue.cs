using System.Collections.Concurrent;
using System.Threading.Channels;

//Brings refreshed characters up to date on the ladders, one at a time: each one reads and rewrites whole ladders
public class LadderRefreshQueue(IServiceScopeFactory scopes, ILogger<LadderRefreshQueue> logger) : BackgroundService
{
    private const int MaxWaiting = 200;

    private record Refresh(string Server, string CharacterName, string Region, GameFlavor Flavor);

    private readonly Channel<Refresh> _queue = Channel.CreateBounded<Refresh>(MaxWaiting);
    private readonly ConcurrentDictionary<Refresh, bool> _waiting = new();

    //false when the character is waiting already or the queue is full. The next sync brings that ladder up to date
    public bool Add(string server, string characterName, string region, GameFlavor flavor)
    {
        var refresh = new Refresh(server, characterName, region, flavor);
        if (!_waiting.TryAdd(refresh, true))
        {
            return false;
        }
        if (_queue.Writer.TryWrite(refresh))
        {
            return true;
        }
        _waiting.TryRemove(refresh, out _);
        return false;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var refresh in _queue.Reader.ReadAllAsync(stoppingToken))
        {
            _waiting.TryRemove(refresh, out _);
            try
            {
                using var scope = scopes.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IWarcraftRedisProxy>()
                    .UpdateCharacterOnLadders(refresh.Server, refresh.CharacterName, refresh.Region, refresh.Flavor);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error updating ladder entries after refreshing {CharacterName}", refresh.CharacterName);
            }
        }
    }
}
