namespace Dragonblight_Website.Server.Helpers;

//A guild member whose spec is wanted. The roster is where the id, name, realm and level come from
public record GuildSpecMember(int Id, string Name, string RealmSlug, int Level);

//A member's spec as it is stored. "" when Blizzard has none for them, as for a hidden character
public record StoredSpec(string Name, DateTimeOffset CheckedAt);

//Which members of a guild to ask Blizzard about, and when to ask again
public static class GuildSpecs
{
    //as many members as a guild can have
    public const int MaxCalls = 1000;
    //an older spec is still shown while it is asked for again
    public static readonly TimeSpan FreshFor = TimeSpan.FromDays(2);
    //shorter, since Blizzard also says "not found" when its profiles are down
    public static readonly TimeSpan NoneFor = TimeSpan.FromDays(1);
    public static readonly TimeSpan Kept = TimeSpan.FromDays(30);

    public static bool IsDue(StoredSpec? stored, DateTimeOffset now)
    {
        if (stored == null)
        {
            return true;
        }
        if (stored.Name == "")
        {
            return now - stored.CheckedAt >= NoneFor;
        }
        return now - stored.CheckedAt >= FreshFor;
    }

    //members at the guild's highest level without a fresh spec: those with nothing to show first, then the oldest
    public static List<GuildSpecMember> Due(IEnumerable<GuildSpecMember> members, IReadOnlyDictionary<int, StoredSpec> stored, int highestLevel, DateTimeOffset now)
        => members
            .Where(m => m.Level == highestLevel && IsDue(stored.GetValueOrDefault(m.Id), now))
            .DistinctBy(m => m.Id)
            .OrderBy(m => !string.IsNullOrEmpty(stored.GetValueOrDefault(m.Id)?.Name))
            .ThenBy(m => stored.GetValueOrDefault(m.Id)?.CheckedAt ?? DateTimeOffset.MinValue)
            .ToList();
}

//Spaces out the calls of every guild together, and stops them when an hour's share is used up
public class CallPace(TimeSpan between, int perHour)
{
    private readonly Queue<DateTimeOffset> _calls = new();
    private DateTimeOffset _next = DateTimeOffset.MinValue;

    //how long to wait before making the call, or null when there are none left this hour
    public TimeSpan? Take(DateTimeOffset now)
    {
        lock (_calls)
        {
            while (_calls.TryPeek(out var oldest) && now - oldest >= TimeSpan.FromHours(1))
            {
                _calls.Dequeue();
            }
            if (_calls.Count >= perHour)
            {
                return null;
            }
            var at = now;
            if (_next > now)
            {
                at = _next;
            }
            _next = at + between;
            _calls.Enqueue(at);
            return at - now;
        }
    }
}
