using System.Text.Json;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;

internal static class SettlementMigrationTests
{
    public static async Task PreservesExistingWorld()
    {
        var config = ForeverWorldHumans.LabConfig with
        {
            Settlements = [],
            Species = [ForeverWorldHumans.Human with { InitialPopulation = 2, DecisionIntervalSeconds = 100, ThreatSpecies = [] }]
        };
        using var original = new EcosystemSimulation(config, [new(82, 55), new(10, 10)]);
        var human = original.Animals[1];
        original.AssignPlan(human.Id, new MoveToRequest(new(30, 30), MovementMode.Wander));
        await original.StepAsync();
        var before = original.CaptureCheckpoint();
        var result = ForeverWorldSettlements.Introduce(before);
        var after = result.Checkpoint;
        Equal(before.LastAllocatedEntityId + 1, result.Report.SettlementId);
        Equal(before.Storages![0].Id, result.Report.StorageId);
        Equal(2, result.Report.AssignedHumanIds.Length);
        Equal(before.Spawners[0].Id, result.Report.AssignedSpawnerIds.Single());
        Equal(result.Report.SettlementId, after.Animals[0].HomeSettlementId);
        Equal(result.Report.SettlementId, after.Animals[1].HomeSettlementId);
        Equal<double?>(null, after.Animals[0].AwayFromHomeSince);
        Equal<double?>(before.SimulatedSeconds, after.Animals[1].AwayFromHomeSince);
        Equal<int?>(0, after.Config.Spawners[0].HomeSettlementIndex);
        SameJson(before, after with
        {
            Config = before.Config,
            LastAllocatedEntityId = before.LastAllocatedEntityId,
            Settlements = before.Settlements,
            Animals = after.Animals.Select((animal, index) => animal with
            {
                HomeSettlementId = before.Animals[index].HomeSettlementId,
                AwayFromHomeSince = before.Animals[index].AwayFromHomeSince
            }).ToArray()
        });
        SameJson(after, ForeverWorldSettlements.Introduce(before).Checkpoint);
        using var restored = EcosystemSimulation.RestoreCheckpoint(after);
        Equal(before.SimulatedSeconds, restored.Clock.SimulatedSeconds);
        var settlement = restored.ObserveSettlements().Single();
        Equal(result.Report.SettlementId, settlement.Id);
        Equal(before.Storages[0].Id, settlement.AssociatedEntityIds.Single());
        var inhabitants = restored.ObserveLiving().Animals;
        Equal(2, inhabitants.Count(animal => animal.HomeSettlementId == settlement.Id));
        Equal(1, inhabitants.Count(animal => animal.IsAtHome));
        Equal(before.Animals[1].Actor.Plan.Current!.ElapsedSeconds,
            restored.Actor(human.Id).Execution.Current!.ElapsedSeconds);
        try
        {
            _ = ForeverWorldSettlements.Introduce(after);
            throw new Exception("Repeated settlement introduction should fail.");
        }
        catch (InvalidDataException) { }
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, got {actual}.");
    }
    private static void SameJson<T>(T expected, T actual) => Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
}
