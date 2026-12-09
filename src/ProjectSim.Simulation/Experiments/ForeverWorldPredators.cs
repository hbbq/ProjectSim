using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

namespace ProjectSim.Experiments;

public sealed record PredatorIntroductionReport(string Species, int SpawnerId, SpawnerConfig Spawner,
    SpeciesDefinition Definition, CarcassConfig Carcass, int InitialLivingPredators);

public sealed record PredatorIntroductionResult(EcosystemCheckpoint Checkpoint, PredatorIntroductionReport Report);

public static class ForeverWorldPredators
{
    public static PredatorIntroductionResult Introduce(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var original = checkpoint.Config;
        if (original.Width != 64 || original.Height != 48 ||
            original.Species.Length != 2 || !original.Species.Any(s => s.Name == "Species A") ||
            !original.Species.Any(s => s.Name == "Species B") ||
            original.Spawners.Any(s => s.Species == "Species C") || (checkpoint.Carcasses?.Length ?? 0) != 0)
            throw new InvalidDataException("Predator introduction requires the expanded herbivore world before predator mechanisms.");

        var predator = PredatorSettings.SpeciesC with { InitialPopulation = 0 };
        var carcass = new CarcassConfig();
        var spawner = new SpawnerConfig
        {
            Species = predator.Name, Position = new Position(56, 40), SpawnRadius = 4,
            MinimumPopulation = 1, DecisionIntervalSeconds = 30, Enabled = true
        };
        var species = original.Species.Select(s => s with
        {
            Perception = s.Name == "Species A"
                ? new PerceptionConfig { PlantFood = 10, SameSpecies = 8, Predators = 9 }
                : new PerceptionConfig { PlantFood = 12, SameSpecies = 12, Predators = 7 }
        }).Append(predator).ToArray();
        var config = original with { Species = species, Spawners = original.Spawners.Append(spawner).ToArray(), Carcass = carcass };
        config.Validate();
        var spawnerId = checked(checkpoint.LastAllocatedEntityId + 1);
        var settings = new DecisionSettings(DecisionTimingPolicy.Asynchronous, spawner.DecisionIntervalSeconds,
            config.DecisionLatencySeconds, config.DecisionTimeoutWallSeconds);
        var actor = new ActorCheckpoint(settings, checkpoint.SimulatedSeconds, 0, 0, null, null, null, null, false,
            new PlanCheckpoint(PlanStatus.Idle, true, null, []));
        var births = new Dictionary<string, int>(checkpoint.NaturalBirths) { [predator.Name] = 0 };
        var spawned = new Dictionary<string, long>(checkpoint.Spawned) { [predator.Name] = 0 };
        var deaths = new Dictionary<string, int>(checkpoint.Deaths) { [predator.Name] = 0 };
        var migrated = checkpoint with
        {
            Config = config, LastAllocatedEntityId = spawnerId,
            Spawners = checkpoint.Spawners.Append(new SpawnerCheckpoint(spawnerId, 0, actor)).ToArray(),
            NaturalBirths = births, Spawned = spawned, Deaths = deaths,
            Carcasses = [], PredationDeaths = 0, SuccessfulAttacks = 0, FailedAttacks = 0
        };
        return new(migrated, new(predator.Name, spawnerId, spawner, predator, carcass, 0));
    }
}
