using ProjectSim.Domain;
using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public sealed record SettlementIntroductionReport(int SettlementId, SettlementConfig Settlement,
    int StorageId, int[] AssignedHumanIds, int[] AssignedSpawnerIds, WorldClockConfig DayNight);
public sealed record SettlementIntroductionResult(EcosystemCheckpoint Checkpoint, SettlementIntroductionReport Report);

public static class ForeverWorldSettlements
{
    public static SettlementConfig FirstSettlement => new()
    {
        Name = "First Settlement", Position = new(82, 55), Radius = 6, AssociatedStorageIndexes = [0]
    };

    public static SettlementIntroductionResult Introduce(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var original = checkpoint.Config;
        if (original.Settlements.Length != 0 || (checkpoint.Settlements?.Length ?? 0) != 0 ||
            original.Storages.Length != 1 || checkpoint.Storages is not { Length: >= 1 } ||
            original.Storages[0].Position.DistanceTo(FirstSettlement.Position) > .01 ||
            !original.Species.Any(species => species.Name == "Human" && species.Human is not null) ||
            !original.Spawners.Any(spawner => spawner.Species == "Human"))
            throw new InvalidDataException("Settlement introduction requires the existing human world and its shared storage at (82, 55).");

        var settlement = FirstSettlement;
        var settlementId = checked(checkpoint.LastAllocatedEntityId + 1);
        var humanSpecies = original.Species.Where(species => species.Human is not null)
            .Select(species => species.Name).ToHashSet(StringComparer.Ordinal);
        var assignedHumans = checkpoint.Animals.Where(animal => humanSpecies.Contains(animal.Species)).ToArray();
        var assignedSpawnerIds = checkpoint.Spawners.Zip(original.Spawners)
            .Where(pair => humanSpecies.Contains(pair.Second.Species)).Select(pair => pair.First.Id).ToArray();
        var dayNight = new WorldClockConfig();
        var migrated = checkpoint with
        {
            Config = original with
            {
                Settlements = [settlement], DayNight = dayNight,
                Spawners = original.Spawners.Select(spawner => humanSpecies.Contains(spawner.Species)
                    ? spawner with { HomeSettlementIndex = 0 } : spawner).ToArray()
            },
            LastAllocatedEntityId = settlementId,
            Settlements = [new(settlementId, [checkpoint.Storages[0].Id])],
            Animals = checkpoint.Animals.Select(animal => humanSpecies.Contains(animal.Species)
                ? animal with
                {
                    HomeSettlementId = settlementId,
                    AwayFromHomeSince = animal.Position.DistanceTo(settlement.Position) > settlement.Radius
                        ? checkpoint.SimulatedSeconds : null
                } : animal).ToArray()
        };
        migrated.Config.Validate();
        return new(migrated, new(settlementId, settlement, checkpoint.Storages[0].Id,
            assignedHumans.Select(animal => animal.Id).ToArray(), assignedSpawnerIds, dayNight));
    }
}
