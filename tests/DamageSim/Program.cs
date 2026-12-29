using System.Diagnostics;
using ArgentPonyWarcraftClient;
using Dragonblight_Website.Server.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

var checks = 0;
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }

SimItem Item(string slot, int id, int enchant = 0, params int[] gems) => new() { Slot = slot, Id = id, OwnLevel = 292, Level = 344, EnchantId = enchant, Gems = gems };
Dictionary<string, SimItem> Gear(params SimItem[] items) => items.ToDictionary(i => i.Slot);
bool Same(SimItem a, SimItem b) => a.Id == b.Id;
var noSets = new SetBonuses([], [], []);

//the steps and their parts add up to the whole difference, whatever each state is worth
var random = new Random(3);
var slots = SimCharacter.Slots.Select(s => s.Slot).ToArray();
for (var round = 0; round < 500; round++)
{
    Dictionary<string, SimItem> Wear()
    {
        return slots.Where(_ => random.Next(8) > 0)
            .Select(s => Item(s, random.Next(1, 4), random.Next(3), Enumerable.Range(0, random.Next(3)).Select(_ => random.Next(1, 3)).ToArray())).ToDictionary(i => i.Slot);
    }
    string[] sets = ["a_2pc", "a_4pc"];
    var difference = new GearDifference(Wear(), Wear(), new SetBonuses(sets.Take(random.Next(3)), sets.Take(random.Next(3)), []), Same);
    var dps = difference.States().ToDictionary(s => s, _ => 100000 + random.NextDouble() * 20000);
    Check(dps.Count <= Math.Max(1, 2 * difference.Changes.Count), "Two sims per change at most");
    var steps = difference.Attribute(dps);
    var total = (dps[difference.All] - dps[0]) / dps[0] * 100;
    Check(Math.Abs(steps.Sum(s => s.Percent) - total) < 1e-9, "The steps must add up to the total");
    Check(steps.Where(s => s.Kind != "set").All(s => Math.Abs(s.Parts.Sum(p => p.Percent) - s.Percent) < 1e-9), "The parts must add up to their step");
}

//a change that is always worth the same gets exactly that, in either order
var twoSteps = new GearDifference(Gear(Item("head", 1), Item("neck", 1)), Gear(Item("head", 2, 5), Item("neck", 2)), noSets, Same);
Check(string.Join(" ", twoSteps.Changes.Select(c => c.Part)) == "item enchant item", "The head's enchant is a change of its own");
double[] worth = [500, 100, -300];
var additive = twoSteps.Attribute(twoSteps.States().ToDictionary(s => s, s => 10000 + worth.Where((_, i) => (s & (1UL << i)) != 0).Sum()));
Check(Math.Abs(additive[0].Percent - 6) < 1e-9 && Math.Abs(additive[0].Parts[1].Percent - 1) < 1e-9 && Math.Abs(additive[1].Percent + 3) < 1e-9, "Each change is worth what it adds");
Check(additive[0].Slots.Single() == "HEAD", "Steps name Blizzard's slots");

//lines of a state
Check(string.Join("|", twoSteps.Lines(0b010)) == "head=,id=1,ilevel=344,enchant_id=5", "The right's enchant on the left's item");
Check(string.Join("|", twoSteps.Lines(0b111)) == "head=,id=2,ilevel=344,enchant_id=5|neck=,id=2,ilevel=344", "All of the right's gear");
var weapons = new GearDifference(Gear(Item("main_hand", 1), Item("off_hand", 2)), Gear(Item("main_hand", 3)), noSets, Same);
Check(weapons.Steps.Count == 1 && weapons.Steps[0].Kind == "weapons" && string.Join("|", weapons.Lines(1)) == "main_hand=,id=3,ilevel=344|off_hand=empty", "Weapons are swapped together");
var setsOnly = new GearDifference(Gear(Item("head", 1)), Gear(Item("head", 2)), new SetBonuses(["a_2pc", "a_4pc"], ["a_2pc"], ["b_2pc"]), Same);
Check(setsOnly.Steps[1].Kind == "set" && string.Join("|", setsOnly.Lines(0b10)) == "set_bonus=a_2pc=1/a_4pc=0/b_2pc=0", "A lost set bonus is its own step");
Check(new SetBonuses(["a_2pc"], ["a_2pc"], []).Differ == false, "Equal set bonuses are not a step");

//rings and trinkets are lined up like the compare page does
var left = Gear(Item("finger1", 10), Item("finger2", 20), Item("trinket1", 30), Item("trinket2", 40));
var paired = GearDifference.Pair(left, Gear(Item("finger1", 20, 7), Item("finger2", 11), Item("trinket1", 30), Item("trinket2", 41)));
Check(paired["finger1"].Id == 11 && paired["finger2"].Id == 20 && paired["finger2"].Slot == "finger2" && paired["finger2"].EnchantId == 7, "The same ring on the other finger is lined up");
Check(paired["trinket1"].Id == 30 && paired["trinket2"].Id == 41, "Trinkets that already line up stay");
Check(new GearDifference(left, GearDifference.Pair(left, Gear(Item("finger1", 20), Item("finger2", 10), Item("trinket1", 40), Item("trinket2", 30))), noSets, Same).Steps.Count == 0, "Worn the other way round is no difference");
Check(!GearDifference.Pair(Gear(Item("finger1", 10)), Gear(Item("finger2", 10))).ContainsKey("finger2"), "A single ring moves over");
Check(new GearDifference(Gear(Item("head", 1, 0, 5, 6)), Gear(Item("head", 1, 0, 6, 5)), noSets, Same).Steps.Count == 0, "Gems in another order are no difference");

//nothing from outside gets into the input as text
Check(SimCharacter.ValidTalents("CIQAR03Gt7x+/A"), "A loadout code is allowed");
foreach (var bad in new[] { null, "", "abc\n", "abc\noutput=/etc/passwd", "abc def", "abc=", "\"abc\"", new string('A', 600) })
{
    Check(!SimCharacter.ValidTalents(bad), "Not a loadout code: " + bad);
}
Check(SimCharacter.Token("Mag'har Orc") == "maghar_orc" && SimCharacter.Token("Night Elf\nhtml=/tmp/x") == "night_elfhtmltmpx", "Names keep only letters");
var profile = new CharacterProfileSummary
{
    Name = "Evil\noutput=x", Level = 90,
    CharacterClass = new PlayableClassReference { Name = "Death Knight" }, Race = new PlayableRaceReference { Name = "Orc" },
    ActiveSpec = new PlayableSpecializationReference { Id = 252, Name = "Unholy" }
};
CharacterSpecializationsSummary Talents(string code) => new()
{
    Specializations =
    [
        new CharacterSpecialization { Specialization = new PlayableSpecializationReference { Id = 250 }, Loadouts = [new SpecializationLoadout { IsActive = true, TalentLoadoutCode = "WRONG" }] },
        new CharacterSpecialization { Specialization = new PlayableSpecializationReference { Id = 252 }, Loadouts = [new SpecializationLoadout { TalentLoadoutCode = "OLD" }, new SpecializationLoadout { IsActive = true, TalentLoadoutCode = code }] }
    ]
};
EquippedItem Equipped(string slot, int id, params (string Type, int Value, bool? Negated)[] stats) => new()
{
    Slot = new EnumType { Type = slot }, Item = new ItemReferenceWithoutName { Id = id }, Name = "x\noutput=y", Level = new DescribedValue { Value = 292 }, BonusList = [1, 2],
    Enchantments = [new Enchantment { EnchantmentId = 9, EnchantmentSlot = new EnchantmentSlot { Type = "TEMPORARY" } }, new Enchantment { EnchantmentId = 8, EnchantmentSlot = new EnchantmentSlot { Type = "PERMANENT" } }],
    Stats = stats.Select(s => new Stat { Type = new EnumType { Type = s.Type }, Value = s.Value, IsNegated = s.Negated }).ToArray()
};
var equipment = new CharacterEquipmentSummary { EquippedItems = [Equipped("HEAD", 5, ("STAMINA", 9, null), ("VERSATILITY", 105, null), ("MASTERY_RATING", 62, null), ("HASTE_RATING", 7, true)), Equipped("TABARD", 6)] };
var knight = SimCharacter.From(profile, equipment, Talents("ABC/+1"));
Check(string.Join("|", SimcInput.Actor(knight, knight.Items, false, "")) == "deathknight=Player|level=90|race=orc|spec=unholy|talents=ABC/+1|head=,id=5,bonus_id=1/2,ilevel=292,enchant_id=8", "The input of a character");
Check(knight.Items["head"].Secondaries.Count == 2, "Stats that don't count for the character are left out");
Check(SimCharacter.From(profile, equipment, Talents("ABC\nx=1")).Talents == null, "A loadout code that isn't one is dropped");
foreach (var unread in new[] { null, new CharacterEquipmentSummary() })
{
    var refused = false;
    try { SimCharacter.From(profile, unread, Talents("ABC")); } catch (InvalidOperationException) { refused = true; }
    Check(refused, "A character whose equipment couldn't be read isn't simulated");
}
Check(SimCharacter.From(profile, new CharacterEquipmentSummary { EquippedItems = [] }, Talents("ABC")).Items.Count == 0, "One who wears nothing is");

Check(SimcInput.Fight(true)[0] == "pvp=1" && !SimcInput.Fight(false).Contains("pvp=1"), "PvP rules only in PvP");
if (OperatingSystem.IsLinux())
{
    //a program that keeps what it is given, to see the whole input in order
    var folder = Directory.CreateTempSubdirectory("damage-sim-input-").FullName;
    var script = Path.Combine(folder, "keep.sh");
    File.WriteAllText(script, "#!/bin/sh\ncp input.simc " + folder + "/\nexit 1\n");
    File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    try { await new SimcRunner(new SimulationSettings { Path = script }).Simulate([.. SimcInput.Fight(true), .. SimcInput.Actor(knight, knight.Items, true, "")], null, CancellationToken.None); } catch (SimcException) { }
    var written = File.ReadAllLines(Path.Combine(folder, "input.simc"));
    Check(Array.IndexOf(written, "pvp=1") == 0 && Array.IndexOf(written, "deathknight=Player") > 0, "pvp=1 comes before the character");
    Directory.Delete(folder, true);
}

//what can't be compared
var other = knight with { ClassToken = "rogue" };
Check(SimulationRequest.Unsupported(knight, other)?.Reason == "class", "Other class");
Check(SimulationRequest.Unsupported(knight, knight with { SpecToken = "frost" })?.Reason == "spec", "Other spec");
Check(SimulationRequest.Unsupported(knight with { SpecToken = "holy" }, knight with { SpecToken = "holy" })?.Reason == "healer", "Healers");
Check(SimulationRequest.Unsupported(knight, knight with { Talents = null })?.Reason == "talents", "No talents");
Check(SimulationRequest.Unsupported(knight, knight) == null, "The same spec can be compared");

//a comparison is a new one when anything it depends on changes
var head = knight.Items["head"];
SimCharacter With(SimItem item) => knight with { Items = Gear(item) };
string[] keys =
[
    SimulationRequest.Key(knight, knight, true, "v"), SimulationRequest.Key(knight, knight, false, "v"), SimulationRequest.Key(knight, knight, true, "v2"),
    SimulationRequest.Key(knight, With(head with { Id = 6 }), true, "v"), SimulationRequest.Key(With(head with { Id = 6 }), knight, true, "v"),
    SimulationRequest.Key(knight, With(head with { BonusIds = [1, 3] }), true, "v"), SimulationRequest.Key(knight, With(head with { EnchantId = 7 }), true, "v"),
    SimulationRequest.Key(knight, With(head with { Gems = [4] }), true, "v"), SimulationRequest.Key(knight, With(head with { Level = 300 }), true, "v"),
    SimulationRequest.Key(knight, With(head with { Secondaries = new Dictionary<string, int> { ["crit_rating"] = 167 } }), true, "v"),
    SimulationRequest.Key(knight, knight with { Talents = "OTHER" }, true, "v"), SimulationRequest.Key(knight, knight with { RaceToken = "troll" }, true, "v")
];
Check(keys.Distinct().Count() == keys.Length, "Every change gives another key");
Check(SimulationRequest.Key(SimCharacter.From(profile, equipment, Talents("ABC/+1")), knight, true, "v") == keys[0], "The same characters give the same key");

//stats of tier pieces made from another item: Blizzard's split at SimulationCraft's total
var simulated = new Dictionary<string, int> { ["agiint"] = 200, ["stamina"] = 4000, ["crit_rating"] = 90, ["mastery_rating"] = 177 };
Check(ItemStats.Correction(head, simulated) == ",stats=200agiint_4000stamina_168vers_99mastery", "Corrected stats: " + ItemStats.Correction(head, simulated));
Check(ItemStats.Correction(head, new Dictionary<string, int> { ["versatility_rating"] = 168, ["mastery_rating"] = 99 }) == "", "Right stats are left alone");
Check(ItemStats.Correction(head, new Dictionary<string, int> { ["agiint"] = 200 }) == ",crafted_stats=40/49", "Stats that weren't chosen");
Check(ItemStats.Remaining(head, simulated, new Dictionary<string, int> { ["agiint"] = 322, ["stamina"] = 6440, ["versatility_rating"] = 271, ["mastery_rating"] = 160 }) > 100, "Stats scaled twice are noticed");
Check((head with { Level = 344, StatOptions = ",stats=1vers" }).ItemOptions() == ",id=5,bonus_id=1/2,ilevel=292,stats=1vers", "Written out stats aren't scaled again");
Check(string.Join(" ", SimcRunner.SetBonusesIn(["x", "0.000 Initialized set bonus: { Bloodslayer's Hexweave, midnight_season_2, Subtlety Rogue, 2 piece bonus  }, { Bloodslayer's Hexweave, midnight_season_2, Subtlety Rogue, 4 piece bonus  }"])) == "midnight_season_2_2pc midnight_season_2_4pc", "Active set bonuses");

//progress, from the lines SimulationCraft writes over each other
Check(SimcRunner.SimsDone("Generating Baseline: 1/4 [==>.................] 10000/40000 4364.863 3sec") == 0.25, "A quarter of the character");
Check(SimcRunner.SimsDone("Generating Baseline: 1/3 [===================>] 405/405 3811.853 Mean=5438 Error=0.091% 26msec") == 1, "The whole character");
Check(SimcRunner.SimsDone("Profilesets (4*1): 3/12 [====>...............] avg=27.74ms done=126.54ms left=0s     ") == 3, "The third profile set is being worked on");
Check(SimcRunner.SimsDone("Generating reports...") == null && SimcRunner.SimsDone("") == null, "Other lines say nothing about progress");

//the queue
var clock = new Clock();
var settings = new SimulationSettings { Path = "", Threads = 1, Iterations = 100, TimeoutSeconds = 1, MaxQueue = 3 };
var queue = new SimulationQueue(settings, clock, NullLogger<SimulationQueue>.Instance);
var gate = new TaskCompletionSource<SimulationResponse>();
var runs = 0;
Task<SimulationResponse> Work(Action<double> progress, CancellationToken stop) { runs++; progress(0.425); progress(0.2); return gate.Task.WaitAsync(stop); }
Check(queue.Join("a", "visitor", Work) is { Status: "queued", Position: 0 }, "The first one is next");
Check(queue.Join("b", "visitor", Work) is { Status: "queued", Position: 1 }, "The second one waits for it");
Check(queue.Join("c", "visitor", Work) == null, "A visitor has at most two waiting");
Check(queue.Join("a", "visitor", Work) is { Position: 0 } && queue.Join("a", "someone else", Work) is { Position: 0 }, "The same comparison is joined");
Check(queue.Join("c", null, Work) is { Position: 2 }, "A visitor without an address has a place of their own");
Check(queue.Join("d", "someone else", Work) == null, "The queue is full");
var first = queue.RunNext(CancellationToken.None);
Check(queue.Find("a") is { Status: "running" } && queue.Find("b") is { Position: 1 } && queue.Join("a", "x", Work) is { Status: "running" }, "One runs, the next one is behind it");
Check(queue.Find("a") is { Progress: 42 } && queue.Find("b") is { Progress: 0 }, "The running one says how far along it is, and never goes back");
gate.SetResult(new SimulationResponse { Status = "done" });
await first;
Check(runs == 1 && queue.Find("a") is { Status: "done" }, "It ran once");
clock.Now += TimeSpan.FromSeconds(50);
queue.Find("c");
clock.Now += TimeSpan.FromSeconds(20);
Check(queue.Find("b") == null && queue.Find("c") is { Position: 0 } && queue.Find("a") == null, "Nobody asks for b any more");
await queue.RunNext(CancellationToken.None);
Check(queue.Find("c") is { Status: "done" }, "c ran");
queue.Join("bad", null, (_, _) => throw new InvalidOperationException());
await queue.RunNext(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
if (queue.Find("bad") == null) await queue.RunNext(CancellationToken.None);
Check(queue.Find("bad") is { Status: "failed" }, "An error is a failed comparison");
clock.Now += TimeSpan.FromSeconds(9);
Check(queue.Join("bad", null, Work) is { Status: "failed" }, "Everyone waiting hears of the failure");
clock.Now += TimeSpan.FromSeconds(2);
Check(queue.Join("bad", null, Work) is { Status: "queued" }, "A failed one can soon be tried again");
await queue.RunNext(CancellationToken.None);

//visitors without an address share one limit
var shared = new SimulationQueue(settings with { MaxQueue = 10 }, clock, NullLogger<SimulationQueue>.Instance);
Check(shared.Join("a", null, Work) != null && shared.Join("b", null, Work) != null && shared.Join("c", null, Work) == null, "Two waiting for all of them together");
Check(shared.Join("a", null, Work) != null && shared.Join("c", "visitor", Work) is { Position: 2 }, "They still join one that waits, and others aren't held up");

//a program that takes too long is killed and its files are removed; stands in for SimulationCraft
if (OperatingSystem.IsLinux())
{
    var folder = Directory.CreateTempSubdirectory("damage-sim-test-").FullName;
    try
    {
        var script = Path.Combine(folder, "slow.sh");
        File.WriteAllText(script, "#!/bin/sh\necho $$ > " + folder + "/pid\nexec sleep 60\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var temp = Directory.CreateDirectory(Path.Combine(folder, "tmp")).FullName;
        Environment.SetEnvironmentVariable("TMPDIR", temp);
        var runner = new SimcRunner(settings with { Path = script });
        Check(runner.Available && !new SimcRunner(settings with { Path = "/nowhere/simc" }).Available, "Available only when the program is there");
        var timer = Stopwatch.StartNew();
        queue.Join("slow", null, async (_, stop) => { await runner.Simulate(["x"], null, stop); return new SimulationResponse { Status = "done" }; });
        while (queue.Find("slow") is not { Status: "failed" or "done" }) await queue.RunNext(CancellationToken.None);
        Check(queue.Find("slow") is { Status: "failed" } && timer.Elapsed < TimeSpan.FromSeconds(10), "Too slow is failed");
        var pid = File.ReadAllText(Path.Combine(folder, "pid")).Trim();
        Check(!Directory.Exists("/proc/" + pid), "The program is killed");
        Check(!Directory.EnumerateFileSystemEntries(temp).Any(), "Its files are removed");

        File.Delete(script);
        File.WriteAllText(script, "#!/bin/sh\nprintf 'hello\\nGenerating Baseline: 1/2 [>] 1/2 5 1sec\\rGenerating Baseline: 1/2 [>] 2/2 5\\n\\nProfilesets (4*1): 1/1 [>] avg\\r'\nexit 1\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var told = new List<double>();
        var kept = "";
        try { await runner.Simulate(["x"], told.Add, CancellationToken.None); } catch (SimcException ex) { kept = ex.Output; }
        Check(told.SequenceEqual([0.5, 1, 1]) && kept == "hello\n\n", "Progress is told as it comes and kept out of the output");

        File.Delete(script);
        File.WriteAllText(script, "#!/bin/sh\necho broken talents\nexit 1\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var error = "";
        try { await runner.Simulate(["x"], null, CancellationToken.None); } catch (SimcException ex) { error = ex.Output; }
        Check(error.Contains("broken") && !Directory.EnumerateFileSystemEntries(temp).Any(), "A failed run reports what the program said and leaves nothing behind");
    }
    finally
    {
        Directory.Delete(folder, true);
    }
}
Console.WriteLine($"Passed {checks} damage sim checks.");

class Clock : TimeProvider
{
    public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow() => Now;
}
