using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

namespace ProjectSim.Experiments;

public sealed record HumanIntroductionReport(double PreviousWidth, double PreviousHeight, double Width, double Height,
    int PlacementSeed, int[] AddedFoodSourceIds, int[] AddedWaterSourceIds, int StorageId, StorageConfig Storage,
    int SpawnerId, SpawnerConfig Spawner, SpeciesDefinition Human, int InitialLivingHumans);
public sealed record HumanIntroductionResult(EcosystemCheckpoint Checkpoint, HumanIntroductionReport Report);

public static class ForeverWorldHumans
{
    public static SpeciesDefinition Human => new()
    {
        Name = "Human", InitialPopulation = 0,
        MovementSpeed = .65, BasalEnergyPerSecond = .035, MovementEnergyPerMeter = .08,
        MaxSatiety = 200, InitialSatiety = 160, HungerThreshold = 120,
        CompatibleFoodTypes = [FoodType.Apple, FoodType.Berry],
        MaximumLifespanSeconds = 28 * 86400,
        MinimumReproductiveAgeSeconds = 7 * 86400, ReproductionCooldownSeconds = 7 * 86400,
        ReproductionSatietyThreshold = 135, ReproductionEnergyCost = 70, OffspringInitialSatiety = 60,
        DecisionIntervalSeconds = 2,
        Perception = new() { PlantFood = 18, SameSpecies = 14, Predators = 15 },
        ThreatSpecies = ["Species C"],
        Hydration = new() { BasalWaterPerSecond = .02, WaterPerMeter = .04, DetectionRange = 20 },
        Human = new() { InventoryCapacity = 10, DesiredFoodReserve = 3, SharedStorageTarget = 20, DesignatedStorageIndex = 0 },
        Behavior = new()
        {
            RestWeight = 45, WanderWeight = 25, SocializeWeight = 30,
            MinRestSeconds = 60, MaxRestSeconds = 180, MinWanderDistance = 2, MaxWanderDistance = 8,
            MinSocializeSeconds = 60, MaxSocializeSeconds = 180, MaxSocialNeighbors = 4,
            MaxSocialDistance = 14, DesiredSocialProximity = 2.5,
            FleeDistance = 20, MinFleeSeconds = 15, FleeAngleVariationDegrees = 30,
            MinSearchLegDistance = 8, MaxSearchLegDistance = 16, SearchAngleVariationDegrees = 30
        }
    };

    public static StorageConfig SharedStorage => new()
    {
        Position = new(82, 55), Capacity = 50, InteractionRange = 1.5,
        AcceptedTypes = [FoodType.Apple, FoodType.Berry]
    };

    public static SpawnerConfig HumanSpawner => new()
    {
        Species = "Human", Position = new(80, 56), SpawnRadius = 4,
        MinimumPopulation = 3, DecisionIntervalSeconds = 30, Enabled = true
    };

    public static HumanIntroductionResult Introduce(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var original = checkpoint.Config;
        if (original.Width != 64 || original.Height != 48 || original.Species.Length != 3 ||
            !original.Species.Select(s => s.Name).Order().SequenceEqual(new[] { "Species A", "Species B", "Species C" }) ||
            original.Sources.Count(s => s.FoodType == FoodType.Apple) != 16 ||
            original.Sources.Count(s => s.FoodType == FoodType.Berry) != 12 || original.WaterSources.Length != 4 ||
            original.Storages.Length != 0 || (checkpoint.Storages?.Length ?? 0) != 0)
            throw new InvalidDataException("Human introduction requires the expanded three-species world with 28 plants and four water sources.");

        var nextId = checkpoint.LastAllocatedEntityId;
        var seed = unchecked(original.Seed ^ 0x31C82A57);
        var random = new DeterministicRandom(seed);
        var definitions = original.Sources.ToList();
        var sources = checkpoint.Sources.ToList();
        var addedFood = new List<int>();
        var storage = SharedStorage;
        WaterSourceConfig[] newWater =
        [
            new() { Position = new(78, 53) }, new() { Position = new(75, 18) }, new() { Position = new(29, 61) }
        ];
        // Sample independently in the eastern and southern extensions to retain varied density.
        AddRegion(7, 5, 66, 94, 3, 69);
        AddRegion(5, 3, 3, 62, 50, 70);
        var waterStates = newWater.Select(_ => new WaterSourceCheckpoint(checked(++nextId))).ToArray();
        var storageId = checked(++nextId);
        var spawnerId = checked(++nextId);
        var human = Human;
        var spawner = HumanSpawner;
        var config = original with
        {
            Width = 96, Height = 72,
            Sources = definitions.ToArray(), WaterSources = original.WaterSources.Concat(newWater).ToArray(),
            Species = original.Species.Append(human).ToArray(), Storages = [storage],
            Spawners = original.Spawners.Append(spawner).ToArray()
        };
        config.Validate();
        var actor = new ActorCheckpoint(new(DecisionTimingPolicy.Asynchronous, spawner.DecisionIntervalSeconds,
            config.DecisionLatencySeconds, config.DecisionTimeoutWallSeconds), checkpoint.SimulatedSeconds,
            0, 0, null, null, null, null, false, new PlanCheckpoint(PlanStatus.Idle, true, null, []));
        var migrated = checkpoint with
        {
            Config = config, LastAllocatedEntityId = nextId, Sources = sources.ToArray(),
            WaterSources = (checkpoint.WaterSources ?? []).Concat(waterStates).ToArray(),
            Storages = [new(storageId, new InventoryCheckpoint(new Dictionary<FoodType, int>()))],
            Spawners = checkpoint.Spawners.Append(new SpawnerCheckpoint(spawnerId, 0, actor)).ToArray(),
            NaturalBirths = new Dictionary<string, int>(checkpoint.NaturalBirths) { [human.Name] = 0 },
            Spawned = new Dictionary<string, long>(checkpoint.Spawned) { [human.Name] = 0 },
            Deaths = new Dictionary<string, int>(checkpoint.Deaths) { [human.Name] = 0 }
        };
        return new(migrated, new(original.Width, original.Height, config.Width, config.Height, seed,
            addedFood.ToArray(), waterStates.Select(s => s.Id).ToArray(), storageId, storage, spawnerId, spawner, human, 0));

        void AddRegion(int apples, int berries, double minX, double maxX, double minY, double maxY)
        {
            foreach (var food in Enumerable.Repeat(FoodType.Apple, apples).Concat(Enumerable.Repeat(FoodType.Berry, berries)))
            {
                Position position = default;
                var placed = false;
                for (var attempt = 0; attempt < 10000; attempt++)
                {
                    position = new(minX + random.NextDouble() * (maxX - minX), minY + random.NextDouble() * (maxY - minY));
                    if (definitions.All(s => s.Position.DistanceTo(position) >= 2.5) &&
                        newWater.All(s => s.Position.DistanceTo(position) >= 2.5) && storage.Position.DistanceTo(position) >= 3)
                    {
                        placed = true;
                        break;
                    }
                }
                if (!placed) throw new InvalidDataException("Unable to place new food sources.");
                var template = original.Sources.First(s => s.FoodType == food);
                definitions.Add(template with { Position = position, InitialFood = 4 });
                var id = checked(++nextId);
                sources.Add(new(id, 4, checkpoint.SimulatedSeconds +
                    template.ProductionIntervalSeconds + (random.NextDouble() * 2 - 1) * template.ProductionVariationSeconds));
                addedFood.Add(id);
            }
        }
    }

    public static EcosystemConfig LabConfig => new()
    {
        Width = 96, Height = 72, DecisionPolicy = DecisionTimingPolicy.Asynchronous,
        RequireAsynchronousDecisions = true, Carcass = new(),
        Species = [ExperimentPresets.SpeciesA with { InitialPopulation = 2 },
            ExperimentPresets.SpeciesB with { InitialPopulation = 2 }, PredatorSettings.SpeciesC, Human],
        Sources = Enumerable.Range(0, 8).Select(i => new FoodSourceConfig
        {
            Position = new(70 + i % 4 * 6, 48 + i / 4 * 12),
            FoodType = i % 2 == 0 ? FoodType.Apple : FoodType.Berry,
            Kind = i % 2 == 0 ? FoodSourceKind.AppleTree : FoodSourceKind.BerryBush,
            EnergyPerUnit = i % 2 == 0 ? 24 : 18, Capacity = 6, InitialFood = 4,
            ProductionIntervalSeconds = i % 2 == 0 ? 256 : 245, ProductionVariationSeconds = 30
        }).ToArray(),
        WaterSources = [new() { Position = new(78, 53) }, new() { Position = new(20, 20) }],
        Storages = [SharedStorage], Settlements = [ForeverWorldSettlements.FirstSettlement],
        Spawners = [HumanSpawner with { HomeSettlementIndex = 0 }]
    };
}
