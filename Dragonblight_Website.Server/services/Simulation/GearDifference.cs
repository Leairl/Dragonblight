namespace Dragonblight_Website.Server.Simulation;

//The left character's gear turned into the right one's, one change at a time.
//
//What a piece adds depends on what is worn with it, so every change is measured twice: swapping the pieces in one after
//another, and in the opposite order. A change is worth the average of the two, and because each order goes all the way
//from the left's gear to the right's, the averages add up to the whole difference exactly.
public class GearDifference
{
    //an item, its enchant or its gems in one step; the smallest thing that is swapped on its own
    public record Change(int Step, string Part);
    public record Step(string Kind, string[] Slots);

    private const string SetKind = "set";
    private static readonly string[] Weapons = ["main_hand", "off_hand"];

    private readonly IReadOnlyDictionary<string, SimItem> _left;
    private readonly IReadOnlyDictionary<string, SimItem> _right;
    private readonly SetBonuses _sets;

    public List<Step> Steps { get; } = [];
    public List<Change> Changes { get; } = [];

    //sameItem decides whether two items in a slot are worth the same, leaving enchants and gems out
    public GearDifference(IReadOnlyDictionary<string, SimItem> left, IReadOnlyDictionary<string, SimItem> right, SetBonuses sets,
        Func<SimItem, SimItem, bool> sameItem)
    {
        _left = left;
        _right = right;
        _sets = sets;
        foreach (var (_, slot) in SimCharacter.Slots)
        {
            if (!Weapons.Contains(slot))
            {
                AddStep("item", [slot], sameItem);
            }
        }
        AddStep("weapons", Weapons, sameItem);
        if (sets.Differ)
        {
            Changes.Add(new Change(Steps.Count, SetKind));
            Steps.Add(new Step(SetKind, []));
        }
    }

    //The right's rings and trinkets in the slots that line them up with the left's, like the compare page does: the same
    //two rings worn the other way round are not a difference
    public static Dictionary<string, SimItem> Pair(IReadOnlyDictionary<string, SimItem> left, IReadOnlyDictionary<string, SimItem> right)
    {
        var paired = new Dictionary<string, SimItem>(right);
        foreach (var (a, b) in new[] { ("finger1", "finger2"), ("trinket1", "trinket2") })
        {
            var (leftA, leftB) = (IdOf(left, a), IdOf(left, b));
            var (rightA, rightB) = (IdOf(right, a), IdOf(right, b));
            if (Matches(leftA, rightB) + Matches(leftB, rightA) > Matches(leftA, rightA) + Matches(leftB, rightB))
            {
                Move(right, b, paired, a);
                Move(right, a, paired, b);
            }
        }
        return paired;
    }

    private static int IdOf(IReadOnlyDictionary<string, SimItem> items, string slot)
    {
        return items.GetValueOrDefault(slot)?.Id ?? 0;
    }

    private static int Matches(int left, int right)
    {
        if (left == right)
        {
            return 1;
        }
        return 0;
    }

    private static void Move(IReadOnlyDictionary<string, SimItem> from, string slot, Dictionary<string, SimItem> to, string newSlot)
    {
        to.Remove(newSlot);
        if (from.TryGetValue(slot, out var item))
        {
            to[newSlot] = item with { Slot = newSlot };
        }
    }

    private void AddStep(string kind, string[] slots, Func<SimItem, SimItem, bool> sameItem)
    {
        var item = false;
        var enchant = false;
        var gems = false;
        foreach (var slot in slots)
        {
            var left = _left.GetValueOrDefault(slot);
            var right = _right.GetValueOrDefault(slot);
            if (left == null && right == null)
            {
                continue;
            }
            if (left == null || right == null)
            {
                item = true;
            }
            else
            {
                item |= !sameItem(left, right);
                enchant |= left.EnchantId != right.EnchantId;
                gems |= !left.Gems.Order().SequenceEqual(right.Gems.Order());
            }
        }
        if (!item && !enchant && !gems)
        {
            return;
        }
        if (item)
        {
            Changes.Add(new Change(Steps.Count, "item"));
        }
        if (enchant)
        {
            Changes.Add(new Change(Steps.Count, "enchant"));
        }
        if (gems)
        {
            Changes.Add(new Change(Steps.Count, "gems"));
        }
        Steps.Add(new Step(kind, slots.Where(s => _left.ContainsKey(s) || _right.ContainsKey(s)).ToArray()));
    }

    //A state is the set of changes already made, one bit each: 0 is the left's gear, All the right's
    public ulong All
    {
        get { return First(Changes.Count); }
    }

    private static ulong First(int changes)
    {
        return (1UL << changes) - 1;
    }

    private ulong Last(int changes)
    {
        return All ^ First(Changes.Count - changes);
    }

    //every state that has to be simulated
    public List<ulong> States()
    {
        var states = new List<ulong>();
        for (var i = 0; i <= Changes.Count; i++)
        {
            states.Add(First(i));
            states.Add(Last(i));
        }
        return states.Distinct().ToList();
    }

    //the profile lines that turn the left character into a state; none for the left as they are
    public List<string> Lines(ulong state)
    {
        var lines = new List<string>();
        for (var step = 0; step < Steps.Count; step++)
        {
            var made = Changes.Where((c, i) => c.Step == step && (state & (1UL << i)) != 0).Select(c => c.Part).ToHashSet();
            if (made.Count == 0)
            {
                continue;
            }
            if (Steps[step].Kind == SetKind)
            {
                lines.Add("set_bonus=" + _sets.Text(right: true));
                continue;
            }
            foreach (var slot in Steps[step].Slots)
            {
                lines.Add(Line(slot, made));
            }
        }
        return lines;
    }

    private string Line(string slot, HashSet<string> made)
    {
        var left = _left.GetValueOrDefault(slot);
        var right = _right.GetValueOrDefault(slot);
        if (left == null || right == null)
        {
            //nothing to split: the whole piece comes or goes
            var whole = left;
            if (made.Contains("item"))
            {
                whole = right;
            }
            return Text(slot, whole, whole, whole);
        }
        return Text(slot, Pick("item"), Pick("enchant"), Pick("gems"));

        SimItem Pick(string part)
        {
            if (made.Contains(part))
            {
                return right;
            }
            return left;
        }
    }

    public static string Text(string slot, SimItem? item, SimItem? enchant, SimItem? gems)
    {
        if (item == null)
        {
            return slot + "=empty";
        }
        var text = slot + "=" + item.ItemOptions();
        if (enchant != null && enchant.EnchantId > 0)
        {
            text += ",enchant_id=" + enchant.EnchantId;
        }
        if (gems != null && gems.Gems.Length > 0)
        {
            text += ",gem_id=" + string.Join("/", gems.Gems);
        }
        return text;
    }

    //what each step is worth, in percent of the left's damage
    public List<SimulationStep> Attribute(IReadOnlyDictionary<ulong, double> dps)
    {
        var count = Changes.Count;
        var start = dps[0];
        var steps = Steps.Select(s => new SimulationStep
        {
            Slots = s.Slots.Select(TypeOf).ToList(),
            Kind = s.Kind,
            Parts = []
        }).ToList();
        for (var i = 0; i < count; i++)
        {
            var inOrder = dps[First(i + 1)] - dps[First(i)];
            var reversed = dps[Last(count - i)] - dps[Last(count - i - 1)];
            var percent = (inOrder + reversed) / 2 / start * 100;
            var (step, part) = Changes[i];
            steps[step] = steps[step] with { Percent = steps[step].Percent + percent };
            if (part != SetKind)
            {
                steps[step].Parts.Add(new SimulationPart { Kind = part, Percent = percent });
            }
        }
        return steps;
    }

    private static string TypeOf(string slot)
    {
        return SimCharacter.Slots.First(s => s.Slot == slot).Type;
    }
}

//Which set bonuses each side has, by SimulationCraft's names ("midnight_season_2_4pc"). Every sim says for each of them
//whether it is on, so that swapping one piece never turns one on or off: a set bonus is its own step.
public class SetBonuses
{
    private readonly List<string> _names;
    private readonly HashSet<string> _left;
    private readonly HashSet<string> _right;

    //mixed are the ones a mix of both sides' gear could reach
    public SetBonuses(IEnumerable<string> left, IEnumerable<string> right, IEnumerable<string> mixed)
    {
        _left = left.ToHashSet();
        _right = right.ToHashSet();
        _names = _left.Union(_right).Union(mixed).Order(StringComparer.Ordinal).ToList();
    }

    public bool Differ
    {
        get { return !_left.SetEquals(_right); }
    }

    public string Text(bool right)
    {
        var active = _left;
        if (right)
        {
            active = _right;
        }
        return string.Join("/", _names.Select(n =>
        {
            if (active.Contains(n))
            {
                return n + "=1";
            }
            return n + "=0";
        }));
    }
}
