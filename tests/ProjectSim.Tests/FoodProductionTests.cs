using System.Text.Json;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;

internal static class FoodProductionTests
{
    public static async Task UpgradePreservesWorld()
    {
        using var original = new EcosystemSimulation(ForeverWorldPreset.Config);
        var expanded = ForeverWorldExpansion.Expand(original.CaptureCheckpoint()).Checkpoint;
        expanded = expanded with
        {
            Animals = expanded.Animals.Select((animal, index) => index == 0
                ? animal with { Position = expanded.Config.Sources[0].Position } : animal).ToArray()
        };
        using var world = EcosystemSimulation.RestoreCheckpoint(expanded);
        var eating = world.Animals[0];
        var moving = world.Animals[1];
        world.AssignPlan(eating.Id, new ConsumeFoodRequest(world.Sources[0].Id));
        world.AssignPlan(moving.Id, new MoveToRequest(new(40, 30), MovementMode.Wander), new WaitRequest(30));
        await world.StepAsync();
        var before = world.CaptureCheckpoint();
        Equal(true, before.Animals.Single(animal => animal.Id == eating.Id).Actor.Plan.Current!.HoldsFoodReservation);
        Equal(true, before.Animals.Single(animal => animal.Id == moving.Id).Actor.Plan.Current!.Request is MoveToCheckpoint);
        var result = ForeverWorldFoodProduction.Reduce(before);
        var after = result.Checkpoint;
        Equal(JsonSerializer.Serialize(before), JsonSerializer.Serialize(after with { Config = before.Config }));
        Equal(JsonSerializer.Serialize(before.Config), JsonSerializer.Serialize(after.Config with { Sources = before.Config.Sources }));
        for (var index = 0; index < before.Config.Sources.Length; index++)
        {
            var previous = before.Config.Sources[index];
            var current = after.Config.Sources[index];
            var apple = current.FoodType == FoodType.Apple;
            Equal(apple ? 256d : 245d, current.ProductionIntervalSeconds);
            Equal(apple ? 43d : 37d, current.ProductionVariationSeconds);
            Equal(previous, current with
            {
                ProductionIntervalSeconds = previous.ProductionIntervalSeconds,
                ProductionVariationSeconds = previous.ProductionVariationSeconds
            });
        }
        using var restored = EcosystemSimulation.RestoreCheckpoint(after);
        Equal(before.Tick, restored.Clock.Tick);
        Equal(before.SimulatedSeconds, restored.Clock.SimulatedSeconds);
        Equal(before.Sources.Sum(source => source.AvailableFood), restored.TotalFood);
        Equal(true, restored.Config.RequireAsynchronousDecisions);
        Equal(2, result.Food.Length);
        try
        {
            ForeverWorldFoodProduction.Reduce(after);
            throw new Exception("Repeated food adjustment was accepted.");
        }
        catch (InvalidDataException) { }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, got {actual}.");
    }
}
