namespace Dragonblight_Website.Server.Simulation;

//Sims wait here and run one at a time. Everyone asking for the same comparison shares one run.
public class SimulationQueue(SimulationSettings settings, TimeProvider time, ILogger<SimulationQueue> logger)
{
    public const int MaxWaitingPerVisitor = 2;
    //everyone whose address isn't known counts as one visitor
    private const string UnknownVisitor = "unknown";
    //the page asks every two seconds: nobody is waiting for one that hasn't been asked for in this long
    private static readonly TimeSpan AbandonedAfter = TimeSpan.FromSeconds(60);
    //finished results are in Redis
    private static readonly TimeSpan KeptFor = TimeSpan.FromSeconds(60);
    //long enough for everyone waiting to hear of it, after which it can be tried again
    private static readonly TimeSpan FailureKeptFor = TimeSpan.FromSeconds(10);

    private class Job
    {
        public required string Key { get; init; }
        public string? Visitor { get; init; }
        public required Func<Action<double>, CancellationToken, Task<SimulationResponse>> Work { get; init; }
        //0 to 1
        public double Progress { get; set; }
        public DateTimeOffset LastAsked { get; set; }
        public DateTimeOffset? Finished { get; set; }
        public SimulationResponse? Response { get; set; }

        public bool IsOld(DateTimeOffset now)
        {
            if (Response?.Status == "failed")
            {
                return now - Finished > FailureKeptFor;
            }
            return now - Finished > KeptFor;
        }
    }

    private readonly Lock _lock = new();
    private readonly List<Job> _waiting = [];
    private readonly Dictionary<string, Job> _finished = [];
    private readonly SemaphoreSlim _added = new(0);
    private Job? _running;

    //how a comparison is doing, null when nobody has asked for it lately
    public SimulationResponse? Find(string key)
    {
        lock (_lock)
        {
            return FindUnlocked(key);
        }
    }

    private SimulationResponse? FindUnlocked(string key)
    {
        Forget();
        if (_finished.TryGetValue(key, out var finished))
        {
            return finished.Response;
        }
        if (_running?.Key == key)
        {
            return new SimulationResponse { Status = "running", Progress = (int)(_running.Progress * 100) };
        }
        var index = _waiting.FindIndex(j => j.Key == key);
        if (index < 0)
        {
            return null;
        }
        _waiting[index].LastAsked = time.GetUtcNow();
        if (_running != null)
        {
            index++;
        }
        return new SimulationResponse { Status = "queued", Position = index };
    }

    //Starts a comparison, or joins the one there is. Null when the queue is full, or the visitor has enough waiting.
    //A null visitor is one whose address isn't known. The work says how far along it is, from 0 to 1.
    public SimulationResponse? Join(string key, string? visitor, Func<Action<double>, CancellationToken, Task<SimulationResponse>> work)
    {
        visitor ??= UnknownVisitor;
        lock (_lock)
        {
            var known = FindUnlocked(key);
            if (known != null)
            {
                return known;
            }
            if (_waiting.Count >= settings.MaxQueue)
            {
                return null;
            }
            if (_waiting.Count(j => j.Visitor == visitor) >= MaxWaitingPerVisitor)
            {
                return null;
            }
            _waiting.Add(new Job { Key = key, Visitor = visitor, Work = work, LastAsked = time.GetUtcNow() });
            _added.Release();
            return FindUnlocked(key);
        }
    }

    private void Forget()
    {
        var now = time.GetUtcNow();
        _waiting.RemoveAll(j => now - j.LastAsked > AbandonedAfter);
        foreach (var old in _finished.Values.Where(j => j.IsOld(now)).ToList())
        {
            _finished.Remove(old.Key);
        }
    }

    //progress never goes back
    private void Report(Job job, double done)
    {
        lock (_lock)
        {
            job.Progress = Math.Clamp(done, job.Progress, 1);
        }
    }

    //waits for a comparison and runs it
    public async Task RunNext(CancellationToken stop)
    {
        await _added.WaitAsync(stop);
        Job job;
        lock (_lock)
        {
            Forget();
            if (_waiting.Count == 0)
            {
                //the one that was added has been abandoned
                return;
            }
            job = _waiting[0];
            _waiting.RemoveAt(0);
            _running = job;
        }
        var response = new SimulationResponse { Status = "failed" };
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
            limit.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
            response = await job.Work(done => Report(job, done), limit.Token);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            logger.LogError(ex, "A damage sim took longer than {Seconds} seconds", settings.TimeoutSeconds);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "A damage sim failed");
        }
        finally
        {
            lock (_lock)
            {
                job.Response = response;
                job.Finished = time.GetUtcNow();
                _finished[job.Key] = job;
                _running = null;
            }
        }
    }
}
