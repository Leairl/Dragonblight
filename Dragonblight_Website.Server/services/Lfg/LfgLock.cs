//one change to the postings, the queue and the groups at a time, so what a change checked first is still true when it
//is saved, and two matching runs can't put the same player in two groups (the site runs one server).
//Not reentrant: whoever holds it can't enter again.
public static class LfgLock
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<IDisposable> Enter()
    {
        await Gate.WaitAsync();
        return new Held();
    }

    private sealed class Held : IDisposable
    {
        private int released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref released, 1) == 0)
            {
                Gate.Release();
            }
        }
    }
}
