using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public sealed record AgricultureIntroductionReport(int PlacementSeed, int SettlementId, MaterialSourceConfig[] Sources,
    int[] SourceIds, int FoodStorageId, int SeedStorageId, AgricultureConfig Settings);

public static class ForeverWorldAgriculture
{
    public static EcosystemConfig LabConfig => WithFarming(ForeverWorldBuilders.LabConfig).Config;

    public static (EcosystemCheckpoint Checkpoint, AgricultureIntroductionReport Report) Upgrade(EcosystemCheckpoint saved)
    {
        ArgumentNullException.ThrowIfNull(saved);
        if (saved.Config.Agriculture is not null || saved.Agriculture is not null || saved.Config.Settlements is not [{ Name: "First Settlement" }] ||
            saved.Settlements is not [var settlement] || saved.Builders is not { } builders || saved.Storages is null ||
            saved.Observability is null || saved.Config.MaterialSources.Any(source => source.Resource == FoodType.RootVegetableSeed))
            throw new InvalidDataException("Agriculture introduction requires the original First Settlement with Builders.");
        var (config, foodStore, seedStore) = WithFarming(saved.Config);
        config.Validate();
        var newSources = config.MaterialSources.Skip(saved.Config.MaterialSources.Length).ToArray();
        var lastId = saved.LastAllocatedEntityId;
        var sourceStates = newSources.Select(source => new MaterialSourceCheckpoint(checked(++lastId),
            source.Capacity, saved.SimulatedSeconds + source.ReplenishmentSeconds)).ToArray();
        return (saved with
        {
            Config = config,
            LastAllocatedEntityId = lastId,
            Builders = builders with { Sources = [..builders.Sources, ..sourceStates] },
            Agriculture = []
        }, new(PlacementSeed(config.Seed), settlement.Id, newSources, sourceStates.Select(source => source.Id).ToArray(),
            saved.Storages[foodStore].Id, saved.Storages[seedStore].Id, config.Agriculture!));
    }

    private static (EcosystemConfig Config, int FoodStore, int SeedStore) WithFarming(EcosystemConfig config)
    {
        var home = config.Settlements.Single();
        var foodStore = home.AssociatedStorageIndexes.Single(index => config.Storages[index].AcceptedTypes.Contains(FoodType.Apple));
        var seedStore = home.AssociatedStorageIndexes.Single(index => config.Storages[index].AcceptedTypes.Contains(FoodType.Wood));
        var storages = config.Storages.ToArray();
        storages[foodStore] = storages[foodStore] with { AcceptedTypes = [..storages[foodStore].AcceptedTypes, FoodType.RootVegetable] };
        storages[seedStore] = storages[seedStore] with { AcceptedTypes = [..storages[seedStore].AcceptedTypes, FoodType.RootVegetableSeed] };
        var placement = new DeterministicRandom(PlacementSeed(config.Seed));
        var occupied = config.Sources.Select(source => source.Position)
            .Concat(config.WaterSources.Select(source => source.Position))
            .Concat(config.Storages.Select(storage => storage.Position))
            .Concat(config.MaterialSources.Select(source => source.Position)).ToList();
        var seeds = new List<MaterialSourceConfig>(6);
        for (var index = 0; index < 6; index++)
        {
            var nearHome = index < 3;
            var radius = home.Radius + 9;
            for (var attempt = 0; ; attempt++)
            {
                if (attempt == 1000) throw new InvalidDataException("Could not place wild seed sources.");
                var position = nearHome
                    ? new Position(home.Position.X + (2 * placement.NextDouble() - 1) * radius,
                        home.Position.Y + (2 * placement.NextDouble() - 1) * radius)
                    : new Position(1 + placement.NextDouble() * (config.Width - 2), 1 + placement.NextDouble() * (config.Height - 2));
                var distance = position.DistanceTo(home.Position);
                if (position.X < 1 || position.Y < 1 || position.X > config.Width - 1 || position.Y > config.Height - 1 ||
                    distance < home.Radius + 1 || nearHome && distance > radius || occupied.Any(other => other.DistanceTo(position) < 2)) continue;
                occupied.Add(position);
                seeds.Add(new() { Resource = FoodType.RootVegetableSeed, Position = position, Capacity = 4,
                    GatherDurationSeconds = 20, ReplenishmentSeconds = 7200 });
                break;
            }
        }
        return (config with
        {
            Agriculture = new(),
            Storages = storages,
            Species = config.Species.Select(species => species.Human is null ? species :
                species with { CompatibleFoodTypes = [..species.CompatibleFoodTypes, FoodType.RootVegetable] }).ToArray(),
            MaterialSources = [..config.MaterialSources, ..seeds]
        }, foodStore, seedStore);
    }

    private static int PlacementSeed(int worldSeed) => unchecked(worldSeed ^ 0x31AE67B4);
}
