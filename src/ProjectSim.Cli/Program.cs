using System.Text.Json;
using ProjectSim.AppleWorld;
using ProjectSim.Experiments;

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
try
{
    if (args.Contains("--help"))
    {
        Console.WriteLine("Apple World: --preset <name> | --config <file.json> [--ticks <n>] [--output <result.json>]\nPresets: " + string.Join(", ", AppleWorldPresets.All.Select(p => p.Name)));
        return 0;
    }
    string? Option(string name)
    {
        var i = Array.IndexOf(args, name);
        if (i < 0) return null;
        if (i + 1 == args.Length) throw new ArgumentException($"Missing value for {name}.");
        return args[i + 1];
    }
    var known = new[] { "--preset", "--config", "--ticks", "--output" };
    for (var i = 0; i < args.Length; i += 2)
        if (!known.Contains(args[i]) || i + 1 >= args.Length) throw new ArgumentException("Expected option/value pairs; use --help.");
    if (Option("--config") is not null && Option("--preset") is not null) throw new ArgumentException("Choose either --config or --preset.");
    var ticks = int.Parse(Option("--ticks") ?? "2000");
    if (ticks < 0 || ticks > 10000000) throw new ArgumentException("Ticks must be 0..10000000.");
    var presetName = Option("--preset") ?? "Abundant";
    var config = Option("--config") is string file
        ? JsonSerializer.Deserialize<AppleWorldConfig>(File.ReadAllText(file), json) ?? throw new ArgumentException("Empty configuration.")
        : AppleWorldPresets.All.FirstOrDefault(p => p.Name.Equals(presetName, StringComparison.OrdinalIgnoreCase))?.Config ?? throw new ArgumentException("Unknown preset; use --help.");
    using var world = new AppleWorldSimulation(config);
    for (var i = 0; i < ticks; i++) await world.StepAsync();
    var observation = world.Observe();
    var result = new { config, tick = world.Clock.Tick, simulatedSeconds = world.Clock.SimulatedSeconds,
        world.LivingAnimals, world.DeadAnimals, world.TotalApples, observation.Trees, observation.Animals, world.History, world.Events };
    var output = JsonSerializer.Serialize(result, json);
    if (Option("--output") is string destination) File.WriteAllText(destination, output);
    Console.WriteLine($"Ticks: {world.Clock.Tick}; living: {world.LivingAnimals}; dead: {world.DeadAnimals}; apples: {world.TotalApples}; satiety: {string.Join(", ", world.Animals.Select(a => a.Satiety.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}");
    return 0;
}
catch (Exception ex) when (ex is ArgumentException or IOException or JsonException or FormatException or OverflowException)
{
    Console.Error.WriteLine(ex.Message); return 1;
}
