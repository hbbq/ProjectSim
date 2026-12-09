using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.Ecosystem;

public sealed record EcosystemActorContext(EcosystemSimulation World,Entity Actor)
{
    public Animal Animal => (Animal)Actor;
    public bool IsEligible => Actor switch
    {
        Animal animal => animal.IsAlive && World.IsActive(animal),
        Spawner spawner => spawner.Config.Enabled && World.IsActive(spawner),
        _ => false
    };
}
public sealed record MoveToRequest(Position Destination,MovementMode Mode,double Range=0,int? SourceId=null,int? PreyId=null) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => PreyId is int prey ? $"Pursue prey {prey}" : SourceId is int id ? $"MoveTo source {id}" : $"MoveTo ({Destination.X:F1}, {Destination.Y:F1})";
    public override Activity<EcosystemActorContext> Create() => new MoveToActivity(this);
}
public sealed class MoveToActivity(MoveToRequest request) : Activity<EcosystemActorContext>("MoveTo")
{
    private double initialDistance=double.NaN,remainingDistance;
    private Position? trackedDestination;
    public override double? Progress => request.PreyId is not null || !double.IsFinite(initialDistance)?null:initialDistance<=request.Range?1:Math.Clamp((initialDistance-remainingDistance)/(initialDistance-request.Range),0,1);
    public override int? TargetId => request.PreyId ?? request.SourceId;
    public override object? Destination => request.PreyId is null ? request.Destination : trackedDestination;
    public MovementMode Mode => request.Mode;
    internal MovementCheckpoint? CaptureMovement() =>
        double.IsFinite(initialDistance) ? new(initialDistance, remainingDistance, trackedDestination) : null;

    internal void RestoreMovement(MovementCheckpoint movement)
    {
        initialDistance = movement.InitialDistance;
        remainingDistance = movement.RemainingDistance;
        trackedDestination = movement.TrackedDestination;
    }
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if (context.Actor is not Animal || !context.IsEligible || !Enum.IsDefined(request.Mode) ||
            !context.World.Bounds.Contains(request.Destination) || !double.IsFinite(request.Range) || request.Range < 0 ||
            (request.PreyId is not null && (request.SourceId is not null || request.Mode != MovementMode.Run)))
        {
            Reason = "Invalid actor, destination or target";
            return ActivityOutcome.Fail;
        }
        if (!TryResolveDestination(context, out var destination)) return ActivityOutcome.Fail;
        initialDistance = remainingDistance = context.Animal.Position.DistanceTo(destination);
        return remainingDistance <= request.Range ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds)
    {
        if (!TryResolveDestination(context, out var destination)) return ActivityOutcome.Fail;
        context.Animal.MoveTowards(destination, seconds, context.World.Bounds, request.Mode);
        remainingDistance = context.Animal.Position.DistanceTo(destination);
        if (!context.IsEligible) { Reason = "Actor died"; return ActivityOutcome.Fail; }
        return remainingDistance <= request.Range ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }

    private bool TryResolveDestination(EcosystemActorContext context, out Position destination)
    {
        destination = request.Destination;
        if (request.PreyId is int preyId)
        {
            trackedDestination = context.World.DetectablePrey(context.Animal, preyId)?.Position;
            if (trackedDestination is Position visible)
            {
                destination = visible;
                return true;
            }
            Reason = "Prey is no longer detectable";
            return false;
        }
        if (request.SourceId is int sourceId &&
            context.World.FindWater(sourceId) is null &&
            (context.World.FindFood(sourceId) is not { } source || source.IsExpired(context.World.Clock.SimulatedSeconds)))
        {
            Reason = "Source is no longer available";
            return false;
        }
        return true;
    }
}

public sealed record AttackRequest(int PreyId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Attack prey {PreyId}";
    public override Activity<EcosystemActorContext> Create() => new AttackActivity(PreyId);
}

public sealed class AttackActivity(int preyId) : Activity<EcosystemActorContext>(AttackActivity.ActivityName)
{
    internal const string ActivityName = "Attack";
    private double? duration;
    public override double? DurationSeconds => duration;
    public override int? TargetId => preyId;
    internal void RestoreDuration(double? seconds) => duration = seconds;

    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        var settings = (context.Actor as Animal)?.Species.Predator;
        duration = settings?.AttackDurationSeconds;
        if (!context.IsEligible || settings is null ||
            context.Animal.Satiety >= context.Animal.Species.HungerThreshold || InRange(context, settings) is null)
        {
            Reason = "No eligible prey in attack range or hunter is satiated";
            return ActivityOutcome.Fail;
        }
        return ActivityOutcome.Continue;
    }

    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) =>
        ElapsedSeconds + 1e-9 >= duration ? Resolve(context, context.Animal.Species.Predator!) : ActivityOutcome.Continue;

    private Animal? InRange(EcosystemActorContext context, PredatorConfig settings) =>
        context.World.DetectablePrey(context.Animal, preyId) is { } prey &&
        prey.Position.DistanceTo(context.Animal.Position) <= settings.AttackRange ? prey : null;

    private ActivityOutcome Resolve(EcosystemActorContext context, PredatorConfig settings)
    {
        if (InRange(context, settings) is not { } prey)
        {
            context.World.RecordInvalidatedAttack();
            Reason = "Prey is no longer in attack range";
            return ActivityOutcome.Fail;
        }
        if (context.World.TryAttack(prey, settings.AttackSuccessProbability)) return ActivityOutcome.Complete;
        Reason = "Attack missed";
        return ActivityOutcome.Fail;
    }
}
public sealed record ConsumeFoodRequest(int SourceId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Consume food from {SourceId}";
    public override Activity<EcosystemActorContext> Create() => new ConsumeFoodActivity(SourceId);
}
public sealed class ConsumeFoodActivity(int sourceId) : Activity<EcosystemActorContext>(ConsumeFoodActivity.ActivityName)
{
    internal const string ActivityName = "ConsumeFood";
    private FoodSource? source;
    private bool reserved;
    public override int? TargetId => sourceId;
    internal bool HasReservation => reserved;

    internal void RestoreSource(FoodSource? restoredSource, bool reservation)
    {
        source = restoredSource;
        reserved = reservation;
        if (reserved) source!.RestoreReservation();
    }
    public override double? DurationSeconds => source?.Config.ConsumptionDurationSeconds;
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        source=context.World.FindFood(sourceId);
        if(context.Actor is not Animal || !context.IsEligible || source is null || source.IsExpired(context.World.Clock.SimulatedSeconds) || !context.Animal.Species.CompatibleFoodTypes.Contains(source.FoodType)
            || context.Animal.Position.DistanceTo(source.Position)>source.Config.InteractionRange)
        { Reason="Invalid actor/source, incompatible food or source out of range"; return ActivityOutcome.Fail; }
        if(!source.ReserveFood()) { Reason="No food available"; return ActivityOutcome.Fail; }
        reserved=true;
        return source.Config.ConsumptionDurationSeconds==0?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context,double seconds) => ElapsedSeconds+1e-9>=DurationSeconds?ActivityOutcome.Complete:ActivityOutcome.Continue;
    protected override void OnComplete(EcosystemActorContext context)
    {
        if(!reserved) return;
        reserved = false;
        source!.ReleaseReservation(returnFood: false);
        context.Animal.Feed(source.Config.EnergyPerUnit);
        context.Animal.Hydrate(source.Config.HydrationPerUnit);
    }
    protected override void OnAbort(EcosystemActorContext context)
    {
        if(!reserved) return;
        reserved=false;
        source!.ReleaseReservation(returnFood: !source.IsExpired(context.World.Clock.SimulatedSeconds));
    }
}
public sealed record WaitRequest(double DurationSeconds,string Name="Wait") : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"{Name} {DurationSeconds:g}s";
    public override Activity<EcosystemActorContext> Create() => new WaitActivity(DurationSeconds,Name);
}
public sealed class WaitActivity(double duration,string name) : Activity<EcosystemActorContext>(name,duration)
{
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if(!context.IsEligible || !double.IsFinite(duration)||duration<0) { Reason="Invalid actor or duration"; return ActivityOutcome.Fail; }
        return duration==0?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context,double seconds) => ElapsedSeconds+1e-9>=duration?ActivityOutcome.Complete:ActivityOutcome.Continue;
}
