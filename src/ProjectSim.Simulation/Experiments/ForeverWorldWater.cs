using ProjectSim.Domain;
using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public sealed record WaterIntroductionReport(SpeciesDefinition[] Species, WaterSourceCheckpoint[] Sources,
    WaterSourceConfig[] WaterSources, int AnimalsInitialized, double AppleHydration, double BerryHydration, double MeatHydration);

public sealed record WaterIntroductionResult(EcosystemCheckpoint Checkpoint, WaterIntroductionReport Report);

public static class ForeverWorldWater
{
    public static HydrationConfig HydrationFor(string species) => species switch
    {
        "Species A" => new(),
        "Species B" => new() { BasalWaterPerSecond = .020, WaterPerMeter = .04, DetectionRange = 16 },
        "Species C" => new() { BasalWaterPerSecond = .0225, WaterPerMeter = .055, DetectionRange = 17 },
        _ => throw new ArgumentException($"No hydration settings for species '{species}'.", nameof(species))
    };

    public static WaterIntroductionResult Introduce(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var original = checkpoint.Config;
        if (original.Width != 64 || original.Height != 48 || original.Species.Length != 3 ||
            !original.Species.Select(s => s.Name).Order().SequenceEqual(new[] { "Species A", "Species B", "Species C" }) ||
            original.WaterSources.Length != 0 || (checkpoint.WaterSources?.Length ?? 0) != 0)
            throw new InvalidDataException("Water introduction requires the existing expanded three-species world without water sources.");

        var species = original.Species.Select(definition => definition with
        {
            Hydration = HydrationFor(definition.Name),
            MovementModes = definition.MovementModes with
            {
                Run = definition.MovementModes.Run with { WaterCostPerMeterMultiplier = 1.5 },
                Flee = definition.MovementModes.Flee with { WaterCostPerMeterMultiplier = 2 }
            }
        }).ToArray();
        Position[] positions = [new(10, 10), new(47, 7), new(18, 36), new(52, 32)];
        var waterConfigs = positions.Select(position => new WaterSourceConfig { Position = position }).ToArray();
        var nextId = checkpoint.LastAllocatedEntityId;
        var waters = waterConfigs.Select(_ => new WaterSourceCheckpoint(checked(++nextId))).ToArray();
        var config = original with
        {
            Species = species,
            WaterSources = waterConfigs,
            Sources = original.Sources.Select(source => source with
            {
                HydrationPerUnit = source.FoodType == FoodType.Apple ? 8 : 12
            }).ToArray(),
            Carcass = (original.Carcass ?? new CarcassConfig()) with { HydrationPerUnit = 15 }
        };
        config.Validate();
        var definitions = species.ToDictionary(s => s.Name, StringComparer.Ordinal);
        var animals = checkpoint.Animals.Select(animal => animal with
        {
            Hydration = definitions[animal.Species].Hydration.MaxHydration
        }).ToArray();
        var migrated = checkpoint with
        {
            Config = config,
            LastAllocatedEntityId = nextId,
            Animals = animals,
            WaterSources = waters,
            Carcasses = (checkpoint.Carcasses ?? []).Select(carcass => carcass with
            {
                Capacity = carcass.Capacity ?? original.Carcass?.MeatUnits ?? 6
            }).ToArray(),
            DehydrationDeaths = 0,
            CompletedDrinks = 0
        };
        return new(migrated, new(species, waters, waterConfigs, animals.Length, 8, 12, 15));
    }
}
