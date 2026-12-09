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
public sealed record MoveToRequest(Position Destination,MovementMode Mode,double Range=0,int? SourceId=null) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => SourceId is int id?$"MoveTo source {id}":$"MoveTo ({Destination.X:F1}, {Destination.Y:F1})";
    public override Activity<EcosystemActorContext> Create() => new MoveToActivity(this);
}
public sealed class MoveToActivity(MoveToRequest request) : Activity<EcosystemActorContext>("MoveTo")
{
    private double initialDistance=double.NaN,remainingDistance;
    public override double? Progress => !double.IsFinite(initialDistance)?null:initialDistance<=request.Range?1:Math.Clamp((initialDistance-remainingDistance)/(initialDistance-request.Range),0,1);
    public override int? TargetId => request.SourceId;
    public override object Destination => request.Destination;
    public MovementMode Mode => request.Mode;
    internal MovementCheckpoint? CaptureMovement() =>
        double.IsFinite(initialDistance) ? new(initialDistance, remainingDistance) : null;

    internal void RestoreMovement(MovementCheckpoint movement)
    {
        initialDistance = movement.InitialDistance;
        remainingDistance = movement.RemainingDistance;
    }
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        if(context.Actor is not Animal || !context.IsEligible || !Enum.IsDefined(request.Mode) || !context.World.Bounds.Contains(request.Destination) || !double.IsFinite(request.Range) || request.Range<0 || request.SourceId is int id&&!context.World.Sources.Any(s=>s.Id==id))
        { Reason="Invalid actor, destination or target"; return ActivityOutcome.Fail; }
        initialDistance=remainingDistance=context.Animal.Position.DistanceTo(request.Destination);
        return remainingDistance<=request.Range?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context,double seconds)
    {
        context.Animal.MoveTowards(request.Destination,seconds,context.World.Bounds,request.Mode);
        remainingDistance=context.Animal.Position.DistanceTo(request.Destination);
        if(!context.IsEligible) { Reason="Actor died"; return ActivityOutcome.Fail; }
        return remainingDistance<=request.Range?ActivityOutcome.Complete:ActivityOutcome.Continue;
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
    }
    public override double? DurationSeconds => source?.Config.ConsumptionDurationSeconds;
    protected override ActivityOutcome OnStart(EcosystemActorContext context)
    {
        source=context.World.Sources.FirstOrDefault(s=>s.Id==sourceId);
        if(context.Actor is not Animal || !context.IsEligible || source is null || !context.Animal.Species.CompatibleFoodTypes.Contains(source.FoodType)
            || context.Animal.Position.DistanceTo(source.Position)>source.Config.InteractionRange)
        { Reason="Invalid actor/source, incompatible food or source out of range"; return ActivityOutcome.Fail; }
        if(!source.TakeFood()) { Reason="No food available"; return ActivityOutcome.Fail; }
        reserved=true;
        return source.Config.ConsumptionDurationSeconds==0?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(EcosystemActorContext context,double seconds) => ElapsedSeconds+1e-9>=DurationSeconds?ActivityOutcome.Complete:ActivityOutcome.Continue;
    protected override void OnComplete(EcosystemActorContext context)
    {
        if(!reserved) return;
        reserved=false; context.Animal.Feed(source!.Config.EnergyPerUnit);
    }
    protected override void OnAbort(EcosystemActorContext context)
    {
        if(!reserved) return;
        reserved=false;
        if(source is not null&&context.World.Sources.Contains(source)) source.ReturnFood();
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
