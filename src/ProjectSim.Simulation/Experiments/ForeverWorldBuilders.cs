using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public sealed record BuilderIntroductionReport(int PlacementSeed, int SettlementId, int MaterialStorageId,
    StorageConfig MaterialStorage, MaterialSourceConfig[] Sources, int[] SourceIds,
    IReadOnlyList<NamedHuman> NamedHumans, int InitialTools = 0, int InitialProjects = 0, int InitialShelters = 0);
public sealed record NamedHuman(int Id, string DisplayName);
public sealed record BuilderIntroductionResult(EcosystemCheckpoint Checkpoint, BuilderIntroductionReport Report);

public static class ForeverWorldBuilders
{
    private static StorageConfig MaterialStorage(SettlementConfig home) => new()
    {
        Position = new(home.Position.X + home.Radius / 2, home.Position.Y - home.Radius / 6),
        Capacity = 100,
        InteractionRange = 1.5,
        AcceptedTypes = [FoodType.Wood, FoodType.Stone]
    };

    public static EcosystemConfig LabConfig => AddBuilderConfig(ForeverWorldHumans.LabConfig, 0);

    public static BuilderIntroductionResult Introduce(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var original = checkpoint.Config;
        if (original.Settlements is not [var settlement] || settlement.Name != "First Settlement" ||
            checkpoint.Settlements is not [var state] || original.MaterialSources.Length != 0 ||
            checkpoint.Builders is not null || checkpoint.Storages is null ||
            original.Storages.Any(storage => storage.AcceptedTypes.Any(type => type.IsMaterial())) ||
            checkpoint.Observability is null)
            throw new InvalidDataException("Builder introduction requires the original First Settlement with individual observability.");

        var config = AddBuilderConfig(original, 0);
        config.Validate();
        var lastId = checkpoint.LastAllocatedEntityId;
        var storageId = checked(++lastId);
        var sourceStates = config.MaterialSources.Select(source => new MaterialSourceCheckpoint(checked(++lastId),
            source.Capacity, source.ReplenishmentSeconds is double interval ? checkpoint.SimulatedSeconds + interval : null)).ToArray();
        var humanSpecies = original.Species.Where(species => species.Human is not null)
            .Select(species => species.Name).ToHashSet(StringComparer.Ordinal);
        var namedHumans = new List<NamedHuman>();
        var animals = checkpoint.Animals.Select(animal =>
        {
            if (!humanSpecies.Contains(animal.Species)) return animal;
            if (animal.Individual is not { } individual)
                throw new InvalidDataException($"Missing life history for human {animal.Id}.");
            var name = HumanNames.Select(original.Seed, animal.Id);
            namedHumans.Add(new(animal.Id, name));
            return animal with { DisplayName = name, Individual = individual with { DisplayName = name } };
        }).ToArray();

        var migrated = checkpoint with
        {
            Config = config,
            LastAllocatedEntityId = lastId,
            Storages = checkpoint.Storages.Take(original.Storages.Length)
                .Append(new(storageId, new(new())))
                .Concat(checkpoint.Storages.Skip(original.Storages.Length)).ToArray(),
            Settlements = [state with { AssociatedEntityIds = state.AssociatedEntityIds.Append(storageId).ToArray() }],
            Animals = animals,
            Builders = new(sourceStates, [], [])
        };
        return new(migrated, new(PlacementSeed(original.Seed), state.Id, storageId, config.Storages[^1],
            config.MaterialSources, sourceStates.Select(source => source.Id).ToArray(), namedHumans.AsReadOnly()));
    }

    private static EcosystemConfig AddBuilderConfig(EcosystemConfig config, int homeIndex)
    {
        var home = config.Settlements[homeIndex];
        var storage = MaterialStorage(home);
        var random = new DeterministicRandom(PlacementSeed(config.Seed));
        var existingPositions = config.Sources.Select(source => source.Position)
            .Concat(config.WaterSources.Select(source => source.Position))
            .Concat(config.Storages.Select(container => container.Position)).Append(storage.Position).ToArray();
        var sources = new List<MaterialSourceConfig>(30);
        AddSources(FoodType.Wood, 18, 5, 8, 30, 3600);
        AddSources(FoodType.Stone, 12, 4, 12, 45, null);
        return config with
        {
            MaterialSources = sources.ToArray(),
            Storages = config.Storages.Append(storage).ToArray(),
            Settlements = config.Settlements.Select((settlement, index) => index == homeIndex
                ? settlement with { AssociatedStorageIndexes = settlement.AssociatedStorageIndexes.Append(config.Storages.Length).ToArray() }
                : settlement).ToArray()
        };

        void AddSources(FoodType resource, int count, int nearHome, int capacity, double gatherSeconds, double? replenishSeconds)
        {
            for (var index = 0; index < count; index++)
            {
                var added = false;
                for (var attempt = 0; attempt < 1000; attempt++)
                {
                    var position = new Position(1 + random.NextDouble() * (config.Width - 2),
                        1 + random.NextDouble() * (config.Height - 2));
                    var homeDistance = position.DistanceTo(home.Position);
                    if (index < nearHome && (homeDistance <= home.Radius || homeDistance > home.Radius + 10) ||
                        existingPositions.Any(existing => existing.DistanceTo(position) < 2) ||
                        sources.Any(source => source.Position.DistanceTo(position) < 2))
                        continue;
                    sources.Add(new() { Resource = resource, Position = position, Capacity = capacity,
                        GatherDurationSeconds = gatherSeconds, ReplenishmentSeconds = replenishSeconds });
                    added = true;
                    break;
                }
                if (!added) throw new InvalidDataException("Could not place the new resource sources within the existing world.");
            }
        }
    }

    private static int PlacementSeed(int worldSeed) => unchecked(worldSeed ^ 0x6B1D2509);
}
