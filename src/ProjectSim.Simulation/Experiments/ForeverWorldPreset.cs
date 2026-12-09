using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

namespace ProjectSim.Experiments;

public static class ForeverWorldPreset
{
    public static EcosystemConfig Config => new()
    {
        Width = 32,
        Height = 24,
        PopulationLimit = 60,
        HistoryIntervalSeconds = 5,
        HistoryCapacity = 720,
        DecisionPolicy = DecisionTimingPolicy.Asynchronous,
        RequireAsynchronousDecisions = true,
        Sources =
        [
            Plant(FoodType.Apple, new(5, 6)),
            Plant(FoodType.Apple, new(9, 17)),
            Plant(FoodType.Apple, new(21, 7)),
            Plant(FoodType.Apple, new(26, 19)),
            Plant(FoodType.Berry, new(7, 11)),
            Plant(FoodType.Berry, new(16, 17)),
            Plant(FoodType.Berry, new(25, 12))
        ],
        WaterSources = [new() { Position = new(10, 10) }, new() { Position = new(24, 18) }],
        Species =
        [
            ExperimentPresets.SpeciesA with { InitialPopulation = 4, Hydration = ForeverWorldWater.HydrationFor("Species A"), Behavior = BehaviorFor("Species A") },
            ExperimentPresets.SpeciesB with { InitialPopulation = 3, Hydration = ForeverWorldWater.HydrationFor("Species B"), Behavior = BehaviorFor("Species B") }
        ],
        Spawners =
        [
            new() { Species = ExperimentPresets.SpeciesA.Name, Position = new(8, 8), SpawnRadius = 4, MinimumPopulation = 3, DecisionIntervalSeconds = 8 },
            new() { Species = ExperimentPresets.SpeciesB.Name, Position = new(24, 16), SpawnRadius = 4, MinimumPopulation = 2, DecisionIntervalSeconds = 10 }
        ]
    };

    public static AnimalBehaviorConfig BehaviorFor(string species) => species switch
    {
        "Species A" => new()
        {
            RestWeight = 55, WanderWeight = 35, SocializeWeight = 10,
            MinRestSeconds = 60, MaxRestSeconds = 180,
            MinWanderDistance = 2, MaxWanderDistance = 7,
            MinSocializeSeconds = 60, MaxSocializeSeconds = 180,
            MaxSocialNeighbors = 2, MaxSocialDistance = 8, DesiredSocialProximity = 3
        },
        "Species B" => new()
        {
            RestWeight = 45, WanderWeight = 10, SocializeWeight = 45,
            MinRestSeconds = 90, MaxRestSeconds = 240,
            MinWanderDistance = 1, MaxWanderDistance = 4,
            FleeDistance = 14, MinFleeSeconds = 15,
            MinSocializeSeconds = 120, MaxSocializeSeconds = 360,
            MaxSocialNeighbors = 4, MaxSocialDistance = 12, DesiredSocialProximity = 2
        },
        _ => throw new ArgumentException($"No Forever World behavior parameters for species '{species}'.", nameof(species))
    };

    private static FoodSourceConfig Plant(FoodType foodType, Position position)
    {
        var apple = foodType == FoodType.Apple;
        return new()
        {
            Kind = apple ? FoodSourceKind.AppleTree : FoodSourceKind.BerryBush,
            FoodType = foodType,
            Position = position,
            InitialFood = 4,
            ProductionIntervalSeconds = apple ? 10 : 12,
            ProductionVariationSeconds = apple ? 1.5 : 1.8,
            EnergyPerUnit = apple ? 24 : 18,
            ConsumptionDurationSeconds = apple ? 1 : .7
        };
    }
}
