using System.Diagnostics;

namespace Dragonblight_Website.Server.Simulation;

//One comparison from start to finish: what the right character's gear is worth on the left character, piece by piece
public class GearSimulation(SimcRunner runner, PvpItemLevels pvpLevels, ILogger<GearSimulation> logger)
{
    public async Task<SimulationResponse> Run(SimCharacter left, SimCharacter right, bool pvp, Action<double> progress, CancellationToken stop)
    {
        try
        {
            return new SimulationResponse { Status = "done", Result = await Compare(left, right, pvp, progress, stop) };
        }
        catch (SimcException ex) when (ex.Output.Contains("Hash '"))
        {
            //a loadout from before a patch changed the talent tree
            logger.LogWarning("SimulationCraft can't read a {Spec} {Class} loadout: {Output}", left.SpecToken, left.ClassToken, End(ex.Output));
            return SimulationResponse.Unsupported("talents");
        }
        catch (SimcException ex)
        {
            logger.LogError(ex, "Damage sim of a {Spec} {Class} failed: {Output}", left.SpecToken, left.ClassToken, End(ex.Output));
            return new SimulationResponse { Status = "failed" };
        }
    }

    public static string End(string output)
    {
        return output[Math.Max(0, output.Length - 1000)..];
    }

    private async Task<SimulationResult> Compare(SimCharacter left, SimCharacter right, bool pvp, Action<double> progress, CancellationToken stop)
    {
        var timer = Stopwatch.StartNew();
        var leftItems = left.Items;
        var rightItems = right.Items;
        if (pvp)
        {
            leftItems = await pvpLevels.AtPvpLevel(leftItems, stop);
            rightItems = await pvpLevels.AtPvpLevel(rightItems, stop);
        }
        rightItems = GearDifference.Pair(leftItems, rightItems);

        var leftGear = await Prepare(left, leftItems, pvp, stop);
        var rightGear = await Prepare(left, rightItems, pvp, stop);
        var mixedSets = await MixedSets(left, leftGear.Items, rightGear.Items, pvp, stop);
        var sets = new SetBonuses(leftGear.Report.SetBonuses, rightGear.Report.SetBonuses, mixedSets);
        var difference = new GearDifference(leftGear.Items, rightGear.Items, sets,
            (a, b) => SameItem(a, b, leftGear.Report.Gear, rightGear.Report.Gear));
        var actor = SimcInput.Actor(left, leftGear.Items, pvp, sets.Text(right: false));
        //every state of the gear is a sim, and the right character is one more
        var states = difference.States().Count();
        double sims = states + 1;
        var gear = await runner.Simulate([.. SimcInput.Fight(pvp), .. SimcInput.States(actor, difference)], done => progress(Math.Min(done, states) / sims), stop);
        var themselves = await runner.Simulate([.. SimcInput.Fight(pvp), .. SimcInput.Actor(right, rightGear.Items, pvp, "")], done => progress((states + Math.Min(done, 1)) / sims), stop);

        var dps = new Dictionary<ulong, double>();
        var error = gear.Error;
        foreach (var state in difference.States())
        {
            if (state == 0)
            {
                dps[state] = gear.Dps;
                continue;
            }
            if (!gear.ProfileSets.TryGetValue(SimcInput.StateName(state), out var found) || found.Dps <= 0)
            {
                throw new SimcException("A state is missing from SimulationCraft's result", SimcInput.StateName(state));
            }
            dps[state] = found.Dps;
            error = Math.Max(error, found.Error);
        }
        if (gear.Dps <= 0 || themselves.Dps <= 0)
        {
            throw new SimcException("A character did no damage", "");
        }
        var gearDps = dps[difference.All];
        var gearPercent = (gearDps - gear.Dps) / gear.Dps * 100;
        var overallPercent = (themselves.Dps - gear.Dps) / gear.Dps * 100;
        logger.LogInformation("Damage sim of a {Spec} {Class}: {Sims} sims in {Seconds:0.0}s", left.SpecToken, left.ClassToken, dps.Count + 1, timer.Elapsed.TotalSeconds);
        return new SimulationResult
        {
            SpecName = left.SpecName,
            ClassName = left.ClassName,
            Pvp = pvp,
            LeftDps = gear.Dps,
            GearDps = gearDps,
            RightDps = themselves.Dps,
            GearPercent = gearPercent,
            TalentsPercent = overallPercent - gearPercent,
            OverallPercent = overallPercent,
            ErrorPercent = error / gear.Dps * 100,
            Steps = difference.Attribute(dps),
            LeftStats = leftGear.Report.Stats,
            RightStats = rightGear.Report.Stats,
            SimulatedAt = DateTimeOffset.UtcNow
        };
    }

    //The gear on the character, with the items corrected whose stats SimulationCraft gets wrong
    private async Task<(IReadOnlyDictionary<string, SimItem> Items, SimcReport Report)> Prepare(SimCharacter character,
        IReadOnlyDictionary<string, SimItem> items, bool pvp, CancellationToken stop)
    {
        var report = await Inspect(character, items, pvp, stop);
        var corrected = items.ToDictionary(i => i.Key, i => i.Value with
        {
            StatOptions = ItemStats.Correction(i.Value, report.Gear.GetValueOrDefault(i.Key) ?? [])
        });
        if (corrected.Values.All(i => i.StatOptions == ""))
        {
            return (items, report);
        }
        var before = report.Gear;
        report = await Inspect(character, corrected, pvp, stop);
        foreach (var (slot, item) in corrected.Where(i => i.Value.StatOptions != ""))
        {
            var off = ItemStats.Remaining(item, before.GetValueOrDefault(slot) ?? [], report.Gear.GetValueOrDefault(slot) ?? []);
            if (off > 0)
            {
                logger.LogWarning("Item {Id} (bonus ids {Bonus}) is simulated with a stat that is {Off} too high or too low", item.Id, string.Join("/", item.BonusIds), off);
            }
        }
        return (corrected, report);
    }

    private Task<SimcReport> Inspect(SimCharacter character, IReadOnlyDictionary<string, SimItem> items, bool pvp, CancellationToken stop)
    {
        return runner.Inspect([.. SimcInput.Fight(pvp).Where(l => !l.Contains("time") && !l.Contains("length")), .. SimcInput.Actor(character, items, pvp, "")], stop);
    }

    //Set bonuses that only a mix of both characters' pieces would have, so that they can be kept off
    private async Task<List<string>> MixedSets(SimCharacter left, IReadOnlyDictionary<string, SimItem> leftItems,
        IReadOnlyDictionary<string, SimItem> rightItems, bool pvp, CancellationToken stop)
    {
        var mixed = new Dictionary<string, SimItem>(leftItems);
        foreach (var (slot, item) in rightItems)
        {
            if (item.InSet)
            {
                mixed[slot] = item;
            }
        }
        return (await Inspect(left, mixed, pvp, stop)).SetBonuses;
    }

    private static bool SameItem(SimItem left, SimItem right, Dictionary<string, Dictionary<string, int>> leftGear, Dictionary<string, Dictionary<string, int>> rightGear)
    {
        if (left.Id != right.Id || left.Level != right.Level || !left.Effects.SequenceEqual(right.Effects))
        {
            return false;
        }
        //bonus ids can differ without a difference: the same crafted ring made at two qualities is one item in PvP
        var leftStats = leftGear.GetValueOrDefault(left.Slot) ?? [];
        var rightStats = rightGear.GetValueOrDefault(right.Slot) ?? [];
        return leftStats.Keys.Union(rightStats.Keys).All(s => Math.Abs(leftStats.GetValueOrDefault(s) - rightStats.GetValueOrDefault(s)) <= 1);
    }
}
