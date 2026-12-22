using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record HydrationConfig
{
    public double MaxHydration { get; init; } = 100;
    public double InitialHydration { get; init; } = 100;
    public double OffspringInitialHydration { get; init; } = 80;
    public double BasalWaterPerSecond { get; init; } = .025;
    public double WaterPerMeter { get; init; } = .05;
    public double ThirstThreshold { get; init; } = 45;
    public double DetectionRange { get; init; } = 14;

    public void Validate()
    {
        double[] nonnegative = [BasalWaterPerSecond, WaterPerMeter, DetectionRange];
        if (!double.IsFinite(MaxHydration) || MaxHydration <= 0 || MaxHydration > 1000000 ||
            !double.IsFinite(InitialHydration) || InitialHydration < 0 || InitialHydration > MaxHydration ||
            !double.IsFinite(OffspringInitialHydration) || OffspringInitialHydration <= 0 || OffspringInitialHydration > MaxHydration ||
            !double.IsFinite(ThirstThreshold) || ThirstThreshold < 0 || ThirstThreshold > MaxHydration ||
            nonnegative.Any(value => !double.IsFinite(value) || value < 0 || value > 10000))
            throw new ArgumentException("Invalid hydration reserves, consumption or detection range.");
    }
}

public sealed record WaterSourceConfig
{
    public Position Position { get; init; } = new(10, 10);
    public double InteractionRange { get; init; } = 1.5;
    public double HydrationPerDrink { get; init; } = 100;
    public double DrinkingDurationSeconds { get; init; } = 8;

    public void Validate(WorldBounds bounds)
    {
        if (!bounds.Contains(Position) || !double.IsFinite(InteractionRange) || InteractionRange < 0 || InteractionRange > 10000 ||
            !double.IsFinite(HydrationPerDrink) || HydrationPerDrink <= 0 || HydrationPerDrink > 1000000 ||
            !double.IsFinite(DrinkingDurationSeconds) || DrinkingDurationSeconds <= 0 || DrinkingDurationSeconds > 1000000)
            throw new ArgumentException("Invalid water source position, range, hydration or drinking duration.");
    }
}

public sealed class WaterSource(int id, WaterSourceConfig config, int? settlementId = null) : Entity(id), ISpatial
{
    public WaterSourceConfig Config { get; } = config;
    public Position Position => Config.Position;
    public int? SettlementId { get; } = settlementId;
}

public sealed record WaterSourceState(int Id, double X, double Y, double InteractionRange,
    double HydrationPerDrink, double DrinkingDurationSeconds, int? SettlementId = null)
{
    public Position Position => new(X, Y);
}

public sealed record DrinkRequest(int SourceId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Drink from {SourceId}";
    public override Activity<EcosystemActorContext> Create() => new DrinkActivity(SourceId);
}

public sealed class DrinkActivity(int sourceId) : Activity<EcosystemActorContext>(DrinkActivity.ActivityName)
{
    internal const string ActivityName = "Drink";
    private WaterSource? source;
    public override int? TargetId => sourceId;
    public override double? DurationSeconds => source?.Config.DrinkingDurationSeconds;
    internal void RestoreSource(WaterSource? restoredSource) => source = restoredSource;

    private bool Validate(EcosystemActorContext context) => context.Actor is Animal && context.IsEligible &&
        source is not null && ReferenceEquals(context.World.FindWater(sourceId), source) &&
        context.Animal.Position.DistanceTo(source.Position) <= source.Config.InteractionRange;

    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        source = context.World.FindWater(sourceId);
        if (Validate(context)) return ActivityOutcome.Continue;
        Reason = "Invalid actor or water source, or source out of range";
        return ActivityOutcome.Fail;
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds)
    {
        if (!Validate(context))
        {
            Reason = "Actor or water source no longer eligible or in range";
            return ActivityOutcome.Fail;
        }
        return ElapsedSeconds + 1e-9 >= DurationSeconds ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }

    protected override void OnComplete(EcosystemActorContext context)
    {
        var before = context.Animal.Hydration;
        context.Animal.Hydrate(source!.Config.HydrationPerDrink);
        context.World.RecordIndividualDrink(context.Animal, context.Animal.Hydration - before);
        context.World.RecordWaterSourceDrink(context.Animal, source, context.Animal.Hydration - before);
        context.World.RecordDrink();
    }
}
