using System.Text.Json;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;

var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
try
{
    if (args.Contains("--help"))
    {
        Console.WriteLine("ProjectSim [--preset <name> | --config <file.json>] [--ticks <n>] [--output <result.json>]");
        foreach (var group in ExperimentPresets.All.GroupBy(p => p.Config.Experiment))
            Console.WriteLine($"{group.Key}: {string.Join(", ", group.Select(p => p.Name))}");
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
    var presetName = Option("--preset") ?? ExperimentPresets.Default.Name;
    var config = Option("--config") is string file
        ? JsonSerializer.Deserialize<EcosystemConfig>(File.ReadAllText(file), json) ?? throw new ArgumentException("Empty configuration.")
        : ExperimentPresets.All.FirstOrDefault(p => p.Name.Equals(presetName, StringComparison.OrdinalIgnoreCase))?.Config ?? throw new ArgumentException("Unknown preset; use --help.");
    using var world = new EcosystemSimulation(config);
    for (var i = 0; i < ticks; i++) await world.StepAsync();
    var observation = world.Observe();
    var statistics = world.Statistics;
    var result = new { config, tick = world.Clock.Tick, simulatedSeconds = world.Clock.SimulatedSeconds,
        statistics, world.PopulationLimitBlocks, observation.Sources, observation.WaterSources, observation.Animals, world.History, world.Events };
    if (Option("--output") is string destination) File.WriteAllText(destination, JsonSerializer.Serialize(result, json));
    Console.WriteLine(FormattableString.Invariant($"{statistics.SimulatedSeconds:F1} simulated seconds ({statistics.Tick} ticks)"));
    foreach (var species in statistics.Species)
        Console.WriteLine(FormattableString.Invariant($"{species.Name}: {species.Living} living, {species.Births} births, {species.Deaths} deaths, mean satiety {species.AverageSatiety:F1}, mean hydration {species.AverageHydration:F1}, {species.Thirsty} thirsty"));
    Console.WriteLine($"Deaths: {statistics.StarvationDeaths} starvation, {statistics.OldAgeDeaths} old age, {statistics.PredationDeaths} predation, {statistics.DehydrationDeaths} dehydration");
    Console.WriteLine($"Water sources: {observation.WaterSources.Count}; completed drinks: {statistics.CompletedDrinks}");
    if (config.Carcass is not null)
        Console.WriteLine($"Carcasses: {statistics.CarcassCount}; attacks: {statistics.SuccessfulAttacks} successful, {statistics.FailedAttacks} failed");
    Console.WriteLine($"Available food: {string.Join(", ", statistics.Food.Select(food => $"{food.Available} {food.FoodType}"))}");
    if (statistics.PopulationLimitReached) Console.WriteLine($"Population safety limit {config.PopulationLimit} reached. Blocked reproduction attempts: {world.PopulationLimitBlocks}.");
    return 0;
}
catch (Exception ex) when (ex is ArgumentException or IOException or JsonException or FormatException or OverflowException)
{
    Console.Error.WriteLine(ex.Message); return 1;
}
