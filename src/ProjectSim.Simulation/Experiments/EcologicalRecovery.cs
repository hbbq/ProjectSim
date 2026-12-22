using ProjectSim.Domain;
using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public static class EcologicalRecovery
{
    // Centers in the expanded 96 x 72 habitat, near dispersed food and water.
    private static readonly Position[] Regions =
        [new(10, 12), new(44, 9), new(73, 16), new(18, 33), new(53, 35), new(30, 58), new(65, 53)];

    private static SpawnerConfig Configure(SpawnerConfig spawner) => spawner.Species switch
    {
        "Species A" or "Species B" => spawner with
            { CooldownSeconds = 21_600, Regions = Regions.ToArray(), PredatorClearance = 12 },
        "Species C" => spawner with { CooldownSeconds = 86_400, Regions = Regions.ToArray() },
        "Human" => spawner with { CooldownSeconds = 3_600 },
        _ => throw new InvalidDataException("Unknown recovery spawner.")
    };

    private static SpeciesDefinition Configure(SpeciesDefinition species) => species.Name == "Species A"
        ? species with { MovementModes = species.MovementModes with
            { Flee = species.MovementModes.Flee with { SpeedMultiplier = 3 } } }
        : species;

    public static EcosystemCheckpoint Upgrade(EcosystemCheckpoint saved)
    {
        var config = saved.Config;
        var prey = config.Species.Single(s => s.Name == "Species A");
        if (config.Width != 96 || config.Height != 72 || prey.MovementSpeed != .62 ||
            prey.MovementModes.Flee.SpeedMultiplier != 2 || config.Agriculture?.Crop.FoodYield != 12 ||
            config.Spawners.Length != saved.Spawners.Length ||
            config.Spawners.Any(s => s.CooldownSeconds != SpawnerConfig.SurvivalReleaseCooldown(s.Species)))
            throw new InvalidDataException("Unexpected pre-recovery configuration.");
        var spawners = config.Spawners.Select(Configure).ToArray();
        // Keep elapsed credit since the last success. An overdue deadline permits one attempt.
        var states = saved.Spawners.Select((state, index) => state.TotalSpawned == 0 ? state : state with
        {
            NextSpawnAt = state.NextSpawnAt + (spawners[index].CooldownSeconds - config.Spawners[index].CooldownSeconds)
        }).ToArray();
        var upgraded = saved with
        {
            Config = config with { Species = config.Species.Select(Configure).ToArray(), Spawners = spawners },
            Animals = saved.Animals.Select(a => a with
                { Endurance = config.Species.Single(s => s.Name == a.Species).Endurance.Maximum }).ToArray(),
            Spawners = states
        };
        return BurrowConfig.Introduce(AgriculturalExpansion.Introduce(upgraded));
    }

    public static EcosystemConfig LabConfig
    {
        get
        {
            var lab = ForeverWorldAgriculture.LabConfig;
            var agriculture = lab.Agriculture!;
            SpawnerConfig[] spawners = [..ForeverWorldPreset.Config.Spawners,
                new() { Species = "Species C", Position = new(56, 40), SpawnRadius = 4, DecisionIntervalSeconds = 30 },
                ..lab.Spawners];
            return lab with
            {
                Species = lab.Species.Select(s => s.Name switch
                {
                    "Species A" => Configure(s with { MovementSpeed = .62 }),
                    "Species B" => s with { MovementSpeed = .4 },
                    _ => s
                }).ToArray(),
                Spawners = spawners.Select(Configure).ToArray(),
                Burrows = BurrowConfig.Distributed(lab.Width, lab.Height),
                Wells = new(),
                Agriculture = AgriculturalExpansion.Expand(agriculture)
            };
        }
    }
}
