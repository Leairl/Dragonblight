using System.Globalization;

namespace Dragonblight_Website.Server.Simulation;

//The "Simulation" section, all optional. Path is the SimulationCraft program; a deploy puts it in simc/ next to the app.
public record SimulationSettings
{
    public string Path { get; init; } = "";
    public int Threads { get; init; }
    //most fights per sim; one stops earlier once its error is down to TargetError percent
    public int Iterations { get; init; }
    //for a whole comparison
    public int TimeoutSeconds { get; init; }
    public int MaxQueue { get; init; }

    public const double TargetError = 0.3;

    public static SimulationSettings From(IConfiguration configuration)
    {
        var section = configuration.GetSection("Simulation");
        var path = section["Path"];
        if (string.IsNullOrWhiteSpace(path))
        {
            path = System.IO.Path.Combine(AppContext.BaseDirectory, "simc", "simc");
        }
        return new SimulationSettings
        {
            Path = path,
            Threads = Number(section["Threads"], Math.Clamp(Environment.ProcessorCount / 2, 1, 4)),
            Iterations = Number(section["Iterations"], 10000),
            TimeoutSeconds = Number(section["TimeoutSeconds"], 600),
            MaxQueue = Number(section["MaxQueue"], 20)
        };
    }

    private static int Number(string? value, int otherwise)
    {
        if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0)
        {
            return number;
        }
        return otherwise;
    }
}
