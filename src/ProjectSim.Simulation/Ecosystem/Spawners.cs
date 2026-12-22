using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record SpawnerConfig
{
    public string Species { get; init; } = "Species A";
    public Position Position { get; init; }
    public double SpawnRadius { get; init; }
    public IReadOnlyList<Position> Regions { get; init; } = [];
    public double PredatorClearance { get; init; }
    internal SpawnerConfig Detach() => this with { Regions = Array.AsReadOnly(Regions.ToArray()) };
    public int MinimumPopulation { get; init; } = 1;
    public double DecisionIntervalSeconds { get; init; } = 8;
    public double CooldownSeconds { get; init; }
    public bool Enabled { get; init; } = true;
    public int? HomeSettlementIndex { get; init; }

    public static double SurvivalReleaseCooldown(string species) => species switch
    {
        "Species A" or "Species B" => 1_800,
        "Species C" => 21_600,
        "Human" => 3_600,
        _ => throw new ArgumentException($"No Forever World cooldown for {species}.", nameof(species))
    };
}

public sealed class Spawner(int id, SpawnerConfig config) : Entity(id), ISpatial
{
    public SpawnerConfig Config { get; } = config;
    public Position Position => Config.Position;
    public long TotalSpawned { get; internal set; }
    public double NextSpawnAt { get; internal set; }
    public long PredatorDeferrals { get; internal set; }
    public long CooldownRestrictions { get; internal set; }
}

public sealed record SpawnerState(int Id, string Species, double X, double Y, double SpawnRadius, int MinimumPopulation,
    double DecisionIntervalSeconds, bool Enabled, int LivingPopulation, long TotalSpawned, double NextDecisionAt,
    bool DecisionPending, string Activity, int? HomeSettlementId = null,
    double CooldownSeconds = 0, double NextSpawnAt = 0, long CooldownRestrictions = 0, long PredatorDeferrals = 0);

public sealed class SpawnerController(string species, int minimumPopulation) : IController<WorldObservation, EcosystemActorContext>
{
    public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request,
        CancellationToken cancellationToken)
    {
        var living = observation.Animals.Count(animal => animal.IsAlive && animal.Species == species);
        return ValueTask.FromResult(living < minimumPopulation
            ? Decision<EcosystemActorContext>.Replace(new SpawnAnimalRequest())
            : Decision<EcosystemActorContext>.Keep());
    }
}

public sealed record SpawnAnimalRequest : ActivityRequest<EcosystemActorContext>
{
    public override string Label => "Spawn animal";
    public override Activity<EcosystemActorContext> Create() => new SpawnAnimalActivity();
}

public sealed class SpawnAnimalActivity() : Activity<EcosystemActorContext>("SpawnAnimal", 0)
{
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if (context.Actor is not Spawner spawner || !context.IsEligible)
        {
            Reason = "Invalid or disabled spawner";
            return ActivityOutcome.Fail;
        }

        Reason = context.World.TrySpawnAnimal(spawner);
        return Reason is null ? ActivityOutcome.Complete : ActivityOutcome.Fail;
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}
