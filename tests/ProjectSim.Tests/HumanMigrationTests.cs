using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;
using ProjectSim.Mechanisms;

internal static class HumanMigrationTests
{
    public static async Task PreservesExistingWorld()
    {
        var config = new EcosystemConfig
        {
            Width = 64, Height = 48, DecisionPolicy = DecisionTimingPolicy.Asynchronous,
            RequireAsynchronousDecisions = true, Carcass = new(),
            Species = [new() { InitialPopulation = 1, DecisionIntervalSeconds = 100 },
                new() { Name = "Species B", InitialPopulation = 0 }, PredatorSettings.SpeciesC],
            Sources = Enumerable.Range(0, 28).Select(i => new FoodSourceConfig
            {
                Position = new(4 + i % 7 * 8, 5 + i / 7 * 10),
                FoodType = i < 16 ? FoodType.Apple : FoodType.Berry,
                Kind = i < 16 ? FoodSourceKind.AppleTree : FoodSourceKind.BerryBush,
                EnergyPerUnit = i < 16 ? 24 : 18, Capacity = 6, InitialFood = 4,
                ConsumptionDurationSeconds = 30, ProductionIntervalSeconds = 256, ProductionVariationSeconds = 43
            }).ToArray(),
            WaterSources = [new() { Position = new(10, 10) }, new() { Position = new(47, 7) },
                new() { Position = new(18, 36) }, new() { Position = new(52, 32) }]
        };
        using var original = new EcosystemSimulation(config, [new(4, 5)]);
        var animalId = original.Animals[0].Id;
        original.AssignPlan(animalId, new ConsumeFoodRequest(original.Sources[0].Id));
        await original.StepAsync();
        var before = original.CaptureCheckpoint();
        var result = ForeverWorldHumans.Introduce(before);
        var after = result.Checkpoint;
        Equal(96d, after.Config.Width);
        Equal(72d, after.Config.Height);
        Equal(28, after.Config.Sources.Count(s => s.FoodType == FoodType.Apple));
        Equal(20, after.Config.Sources.Count(s => s.FoodType == FoodType.Berry));
        Equal(7, after.Config.WaterSources.Length);
        Equal(before.Tick, after.Tick);
        Equal(before.SimulatedSeconds, after.SimulatedSeconds);
        Equal(before.WorldRandomState, after.WorldRandomState);
        Equal(before.ExecutionRandomState, after.ExecutionRandomState);
        Equal(before.Config.PopulationLimit, after.Config.PopulationLimit);
        SameJson(before.Animals, after.Animals);
        SameJson(before.Sources, after.Sources.Take(before.Sources.Length));
        SameJson(before.Config.Sources, after.Config.Sources.Take(before.Config.Sources.Length));
        SameJson(before.Config.Species, after.Config.Species.Take(before.Config.Species.Length));
        SameJson(before.Config.WaterSources, after.Config.WaterSources.Take(before.Config.WaterSources.Length));
        SameJson(before.Carcasses, after.Carcasses);
        SameJson(before.History, after.History);
        SameJson(before.Events, after.Events);
        SameJson(after, ForeverWorldHumans.Introduce(before).Checkpoint);
        using var restored = EcosystemSimulation.RestoreCheckpoint(after);
        Equal(0, restored.Animals.Count(a => a.Species.Human is not null));
        Equal(before.Sources[0].AvailableFood, restored.Sources[0].Food);
        Equal(before.Animals[0].Actor.Plan.Current!.ElapsedSeconds,
            restored.Actor(animalId).Execution.Current!.ElapsedSeconds);
        Equal(1, restored.ObserveContainers().Count);
        Equal(0, restored.ObserveContainers()[0].Inventory.Occupied);
        restored.AbortPlan(animalId);
        Equal(before.Sources[0].AvailableFood + 1, restored.Sources[0].Food);
        for (var i = 0; i < 100 && !restored.Animals.Any(a => a.Species.Human is not null); i++)
        {
            await restored.StepAsync();
            await Task.Yield();
        }
        if (!restored.Animals.Any(a => a.Species.Human is not null && a.Origin == AnimalOrigin.Spawned))
            throw new Exception("Human spawner did not introduce a human through asynchronous decisions.");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, got {actual}.");
    }

    private static void SameJson<T, U>(T expected, U actual) => Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
}
