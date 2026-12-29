using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Dragonblight_Website.Server.Simulation;

public class SimcException(string message, string output) : Exception(message)
{
    public string Output { get; } = output;
}

//What one run of SimulationCraft found
public record SimcReport
{
    public double Dps { get; init; }
    //95% error of Dps
    public double Error { get; init; }
    //by slot: every stat of the item, without its enchant and gems
    public required Dictionary<string, Dictionary<string, int>> Gear { get; init; }
    public required SimulationStats Stats { get; init; }
    //damage and error of each profile set
    public required Dictionary<string, (double Dps, double Error)> ProfileSets { get; init; }
    //names of the active set bonuses, only from an inspection
    public List<string> SetBonuses { get; init; } = [];
}

//Runs the SimulationCraft program. Each run has its own folder, which is removed however it ends.
public partial class SimcRunner(SimulationSettings settings)
{
    private readonly Lock _versionLock = new();
    private (DateTime Written, long Length, string Hash)? _version;

    public bool Available
    {
        get { return File.Exists(settings.Path); }
    }

    //Tells one build of the program from another, so that a new one doesn't answer with an old one's results
    public string Version()
    {
        var file = new FileInfo(settings.Path);
        lock (_versionLock)
        {
            if (_version == null || _version.Value.Written != file.LastWriteTimeUtc || _version.Value.Length != file.Length)
            {
                using var stream = file.OpenRead();
                _version = (file.LastWriteTimeUtc, file.Length, Convert.ToHexString(SHA256.HashData(stream)));
            }
            return _version.Value.Hash;
        }
    }

    //One second of one fight: enough to see the stats the items got and which set bonuses are on
    public Task<SimcReport> Inspect(List<string> input, CancellationToken stop)
    {
        return Run(input, ["iterations=1", "threads=1", "max_time=1", "vary_combat_length=0", "debug=1"], true, null, stop);
    }

    //progress is told how many sims are done: the character is one, and each profile set is another
    public Task<SimcReport> Simulate(List<string> input, Action<double>? progress, CancellationToken stop)
    {
        return Run(input,
        [
            string.Create(CultureInfo.InvariantCulture, $"iterations={settings.Iterations}"),
            string.Create(CultureInfo.InvariantCulture, $"target_error={SimulationSettings.TargetError}"),
            string.Create(CultureInfo.InvariantCulture, $"threads={settings.Threads}"),
            //one profile set at a time, so that they finish evenly instead of a few at once
            string.Create(CultureInfo.InvariantCulture, $"profileset_work_threads={settings.Threads}")
        ], false, progress, stop);
    }

    private async Task<SimcReport> Run(List<string> input, string[] options, bool inspect, Action<double>? progress, CancellationToken stop)
    {
        var folder = Directory.CreateTempSubdirectory("dragonblight-sim-").FullName;
        try
        {
            await File.WriteAllLinesAsync(Path.Combine(folder, "input.simc"), input, stop);
            var output = await Execute(folder, ["input.simc", .. options, "report_details=0", "json2=result.json", "output=report.txt"], progress, stop);
            var result = Path.Combine(folder, "result.json");
            if (!File.Exists(result))
            {
                throw new SimcException("SimulationCraft wrote no result", output);
            }
            var report = Read(await File.ReadAllTextAsync(result, stop));
            if (inspect)
            {
                report = report with { SetBonuses = SetBonusesIn(File.ReadLines(Path.Combine(folder, "report.txt"))) };
            }
            return report;
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    private async Task<string> Execute(string folder, IEnumerable<string> arguments, Action<double>? progress, CancellationToken stop)
    {
        var start = new ProcessStartInfo
        {
            FileName = settings.Path,
            WorkingDirectory = folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true
        };
        if (OperatingSystem.IsLinux())
        {
            //the website goes first
            start.FileName = "nice";
            start.ArgumentList.Add("-n");
            start.ArgumentList.Add("19");
            start.ArgumentList.Add(settings.Path);
        }
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        using var process = Process.Start(start) ?? throw new InvalidOperationException("SimulationCraft did not start");
        process.StandardInput.Close();
        var output = ReadOutput(process.StandardOutput, progress);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(stop);
        }
        catch (OperationCanceledException)
        {
            process.Kill(true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        var text = await output + await errors;
        if (process.ExitCode != 0)
        {
            throw new SimcException("SimulationCraft ended with code " + process.ExitCode, text);
        }
        return text;
    }

    //The program writes its progress over itself on one line, so that a line ends with a return. Those are left out.
    private static async Task<string> ReadOutput(StreamReader reader, Action<double>? progress)
    {
        var output = new StringBuilder();
        var line = new StringBuilder();
        var buffer = new char[4096];
        int read;
        while ((read = await reader.ReadAsync(buffer.AsMemory(), CancellationToken.None)) > 0)
        {
            foreach (var character in buffer.AsSpan(0, read))
            {
                if (character is not ('\r' or '\n'))
                {
                    line.Append(character);
                    continue;
                }
                var done = SimsDone(line.ToString());
                if (done != null)
                {
                    progress?.Invoke(done.Value);
                }
                else
                {
                    output.Append(line).Append('\n');
                }
                line.Clear();
            }
        }
        return output.Append(line).ToString();
    }

    //Generating Baseline: 1/4 [==>.................] 6011/40000 4364.863 3sec
    [GeneratedRegex(@"^Generating \w+: \d+/\d+ \[[^\]]*\] (\d+)/(\d+)")]
    private static partial Regex CharacterProgress();

    //Profilesets (4*1): 1/3 [======>.............] avg=0s done=4.765ms left=0s
    [GeneratedRegex(@"^Profilesets[^:]*: (\d+)/\d+ ")]
    private static partial Regex ProfileSetProgress();

    //How many sims are done, null for a line that isn't about progress. The number of a profile set is the one being
    //worked on, and the character comes before the first.
    public static double? SimsDone(string line)
    {
        var character = CharacterProgress().Match(line);
        if (character.Success)
        {
            var fights = double.Parse(character.Groups[2].Value, CultureInfo.InvariantCulture);
            if (fights == 0)
            {
                return 0;
            }
            return Math.Min(1, double.Parse(character.Groups[1].Value, CultureInfo.InvariantCulture) / fights);
        }
        var profileSet = ProfileSetProgress().Match(line);
        if (profileSet.Success)
        {
            return double.Parse(profileSet.Groups[1].Value, CultureInfo.InvariantCulture);
        }
        return null;
    }

    public static SimcReport Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var sim = document.RootElement.GetProperty("sim");
        var player = sim.GetProperty("players")[0];
        var collected = player.GetProperty("collected_data");
        //left out when nothing was hit, like in the one second of some inspections
        collected.TryGetProperty("dps", out var dps);
        var gear = new Dictionary<string, Dictionary<string, int>>();
        if (player.TryGetProperty("gear", out var slots) && slots.ValueKind == JsonValueKind.Object)
        {
            foreach (var slot in slots.EnumerateObject())
            {
                gear[slot.Name] = slot.Value.EnumerateObject()
                    .Where(s => s.Value.ValueKind == JsonValueKind.Number && s.Name != "ilevel")
                    .ToDictionary(s => s.Name, s => s.Value.GetInt32());
            }
        }
        var sets = new Dictionary<string, (double, double)>();
        if (sim.TryGetProperty("profilesets", out var profileSets) && profileSets.TryGetProperty("results", out var results))
        {
            foreach (var result in results.EnumerateArray())
            {
                sets[result.GetProperty("name").GetString()!] = (Value(result, "mean"), Value(result, "mean_error"));
            }
        }
        return new SimcReport
        {
            Dps = Value(dps, "mean"),
            Error = Value(dps, "mean_std_dev") * 1.96,
            Gear = gear,
            Stats = StatsIn(collected.GetProperty("buffed_stats")),
            ProfileSets = sets
        };
    }

    private static SimulationStats StatsIn(JsonElement buffed)
    {
        var attributes = buffed.GetProperty("attribute");
        var stats = buffed.GetProperty("stats");
        return new SimulationStats
        {
            Primary = (int)Math.Round(new[] { "strength", "agility", "intellect" }.Max(a => Value(attributes, a))),
            Crit = (int)Math.Round(Value(stats, "crit_rating")),
            Haste = (int)Math.Round(Value(stats, "haste_rating")),
            Mastery = (int)Math.Round(Value(stats, "mastery_rating")),
            Versatility = (int)Math.Round(Value(stats, "versatility_rating"))
        };
    }

    //SimulationCraft leaves out what is zero
    private static double Value(JsonElement parent, string name)
    {
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number)
        {
            return value.GetDouble();
        }
        return 0;
    }

    //{ Chosen Bloodslayer's Hexweave, midnight_season_2, Subtlety Rogue, 2 piece bonus  }
    [GeneratedRegex(@", ([a-z0-9_]+), [^,{}]*, (\d+) piece bonus")]
    private static partial Regex SetBonus();

    public static List<string> SetBonusesIn(IEnumerable<string> debugLines)
    {
        var line = debugLines.FirstOrDefault(l => l.Contains("Initialized set bonus:")) ?? "";
        return SetBonus().Matches(line).Select(m => m.Groups[1].Value + "_" + m.Groups[2].Value + "pc").Distinct().ToList();
    }
}
