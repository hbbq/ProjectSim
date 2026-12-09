using ProjectSim.Domain;
using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public static class ForeverWorldRefinements
{
    public static EcosystemCheckpoint Apply(EcosystemCheckpoint checkpoint)
    {
        var original = checkpoint.Config;
        var species = original.Species.Select(definition =>
        {
            var water = ForeverWorldWater.HydrationFor(definition.Name);
            return definition with
            {
                Hydration = definition.Hydration with
                {
                    BasalWaterPerSecond = water.BasalWaterPerSecond,
                    WaterPerMeter = water.WaterPerMeter
                },
                Behavior = definition.Behavior with
                {
                    FleeAngleVariationDegrees = 30,
                    MinSearchLegDistance = 8,
                    MaxSearchLegDistance = 16,
                    SearchAngleVariationDegrees = 30
                },
                Predator = definition.Predator is { } predator ? predator with { AttackRecoverySeconds = 2 } : null
            };
        }).ToArray();
        var drinking = new WaterSourceConfig();
        var config = original with
        {
            Species = species,
            WaterSources = original.WaterSources.Select(source => source with
            {
                HydrationPerDrink = drinking.HydrationPerDrink,
                DrinkingDurationSeconds = drinking.DrinkingDurationSeconds
            }).ToArray()
        };
        var animals = checkpoint.Animals.Select(animal =>
        {
            if (animal.Behavior is
                {
                    Kind: AnimalBehavior.SearchForFood or AnimalBehavior.SearchForWater,
                    Destination: Position destination
                } behavior && destination != animal.Position)
            {
                var heading = Math.Atan2(destination.Y - animal.Position.Y, destination.X - animal.Position.X);
                return animal with { Behavior = behavior with { SearchHeadingRadians = heading } };
            }
            return animal;
        }).ToArray();
        config.Validate();
        return checkpoint with { Config = config, Animals = animals };
    }
}
