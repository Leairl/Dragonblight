//how often something may happen: at most Max times within Window
public readonly record struct LfgLimit(int Max, TimeSpan Window);

//counts what players do, in memory, so a restart starts over: confirmation links, match emails and chat messages
public class LfgLimits(TimeProvider? clock = null)
{
    private static readonly TimeSpan SweepEvery = TimeSpan.FromMinutes(10);
    private readonly TimeProvider time = clock ?? TimeProvider.System;
    private readonly Dictionary<string, Counted> counted = [];
    private DateTimeOffset nextSweep;

    private class Counted
    {
        public readonly List<DateTimeOffset> Times = [];
        public TimeSpan Longest;
    }

    //counts one more, unless one of the limits is reached; then nothing is counted and the answer is that limit
    public LfgLimit? Take(string key, params LfgLimit[] limits)
    {
        return TakeAll((key, limits));
    }

    //the same for several keys at once, each with its own limits: all of them are counted, or none
    public LfgLimit? TakeAll(params (string Key, LfgLimit[] Limits)[] asked)
    {
        lock (counted)
        {
            var now = time.GetUtcNow();
            Sweep(now);
            foreach (var (key, limits) in asked)
            {
                if (!counted.TryGetValue(key, out var found))
                {
                    continue;
                }
                foreach (var limit in limits)
                {
                    if (found.Times.Count(t => t > now - limit.Window) >= limit.Max)
                    {
                        return limit;
                    }
                }
            }
            foreach (var (key, limits) in asked)
            {
                var longest = limits.Max(l => l.Window);
                if (!counted.TryGetValue(key, out var entry))
                {
                    entry = new Counted();
                    counted[key] = entry;
                }
                entry.Longest = longest;
                entry.Times.RemoveAll(t => t <= now - longest);
                entry.Times.Add(now);
            }
            return null;
        }
    }

    //forgets the keys nothing happened to lately
    private void Sweep(DateTimeOffset now)
    {
        if (now < nextSweep)
        {
            return;
        }
        nextSweep = now + SweepEvery;
        var old = counted.Where(c => c.Value.Times.All(t => t <= now - c.Value.Longest)).Select(c => c.Key).ToList();
        foreach (var key in old)
        {
            counted.Remove(key);
        }
    }
}
