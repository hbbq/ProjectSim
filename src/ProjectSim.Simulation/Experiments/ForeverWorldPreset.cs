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
        Species =
        [
            ExperimentPresets.SpeciesA with { InitialPopulation = 4 },
            ExperimentPresets.SpeciesB with { InitialPopulation = 3 }
        ],
        Spawners =
        [
            new() { Species = ExperimentPresets.SpeciesA.Name, Position = new(8, 8), SpawnRadius = 4, MinimumPopulation = 3, DecisionIntervalSeconds = 8 },
            new() { Species = ExperimentPresets.SpeciesB.Name, Position = new(24, 16), SpawnRadius = 4, MinimumPopulation = 2, DecisionIntervalSeconds = 10 }
        ]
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
