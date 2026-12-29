namespace Dragonblight_Website.Server.Helpers;

//One answer from another site, shared by every visitor: kept for a while, asked for by one request at a time, and
//still given when asking again fails
public class SharedAnswer<T>(TimeSpan keepFor, TimeSpan retryAfter, TimeSpan lastGoodFor, TimeProvider? clock = null)
{
    private record Answer(T Value, DateTimeOffset At);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);
    private volatile Answer? _good;
    private volatile Exception? _failure;
    private long _askAgainAt;

    //throws when asking failed and there is no answer recent enough to give instead
    public async Task<T> Get(Func<Task<T>> ask)
    {
        if (!Due())
        {
            return Current();
        }
        if (!_oneAtATime.Wait(0))
        {
            //someone else is asking: the last answer does until they are done
            var last = LastGood();
            if (last != null)
            {
                return last.Value;
            }
            await _oneAtATime.WaitAsync();
        }
        try
        {
            if (Due())
            {
                try
                {
                    _good = new Answer(await ask(), _clock.GetUtcNow());
                    _failure = null;
                    AskAgainIn(keepFor);
                }
                catch (Exception ex)
                {
                    _failure = ex;
                    AskAgainIn(retryAfter);
                }
            }
            return Current();
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private bool Due() => _clock.GetUtcNow().Ticks >= Interlocked.Read(ref _askAgainAt);

    private void AskAgainIn(TimeSpan wait) => Interlocked.Exchange(ref _askAgainAt, (_clock.GetUtcNow() + wait).Ticks);

    private Answer? LastGood()
    {
        var good = _good;
        if (good == null || _clock.GetUtcNow() - good.At > lastGoodFor)
        {
            return null;
        }
        return good;
    }

    private T Current()
    {
        var last = LastGood();
        if (last == null)
        {
            throw new InvalidOperationException("There is no answer to give.", _failure);
        }
        return last.Value;
    }
}
