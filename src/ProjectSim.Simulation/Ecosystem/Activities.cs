using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.Ecosystem;

public sealed record AnimalContext(EcosystemSimulation World,Animal Animal)
{
    public bool IsEligible => Animal.IsAlive && World.IsActive(Animal);
}
public sealed record MoveToRequest(Position Destination,double Range=0,int? SourceId=null) : ActivityRequest<AnimalContext>
{
    public override string Label => SourceId is int id?$"MoveTo source {id}":$"MoveTo ({Destination.X:F1}, {Destination.Y:F1})";
    public override Activity<AnimalContext> Create() => new MoveToActivity(this);
}
public sealed class MoveToActivity(MoveToRequest request) : Activity<AnimalContext>("MoveTo")
{
    private double initialDistance=double.NaN,remainingDistance;
    public override double? Progress => !double.IsFinite(initialDistance)?null:initialDistance<=request.Range?1:Math.Clamp((initialDistance-remainingDistance)/(initialDistance-request.Range),0,1);
    public override int? TargetId => request.SourceId;
    public override object Destination => request.Destination;
    protected override ActivityOutcome OnStart(AnimalContext context)
    {
        if(!context.IsEligible || !context.World.Bounds.Contains(request.Destination) || !double.IsFinite(request.Range) || request.Range<0 || request.SourceId is int id&&!context.World.Sources.Any(s=>s.Id==id))
        { Reason="Invalid actor, destination or target"; return ActivityOutcome.Fail; }
        initialDistance=remainingDistance=context.Animal.Position.DistanceTo(request.Destination);
        return remainingDistance<=request.Range?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(AnimalContext context,double seconds)
    {
        context.Animal.MoveTowards(request.Destination,seconds,context.World.Bounds);
        remainingDistance=context.Animal.Position.DistanceTo(request.Destination);
        if(!context.IsEligible) { Reason="Actor died"; return ActivityOutcome.Fail; }
        return remainingDistance<=request.Range?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
}
public sealed record ConsumeFoodRequest(int SourceId) : ActivityRequest<AnimalContext>
{
    public override string Label => $"Consume food from {SourceId}";
    public override Activity<AnimalContext> Create() => new ConsumeFoodActivity(SourceId);
}
public sealed class ConsumeFoodActivity(int sourceId) : Activity<AnimalContext>(ConsumeFoodActivity.ActivityName)
{
    internal const string ActivityName = "ConsumeFood";
    private FoodSource? source;
    private bool reserved;
    public override int? TargetId => sourceId;
    public override double? DurationSeconds => source?.Config.ConsumptionDurationSeconds;
    protected override ActivityOutcome OnStart(AnimalContext context)
    {
        source=context.World.Sources.FirstOrDefault(s=>s.Id==sourceId);
        if(!context.IsEligible || source is null || !context.Animal.Species.CompatibleFoodTypes.Contains(source.FoodType)
            || context.Animal.Position.DistanceTo(source.Position)>source.Config.InteractionRange)
        { Reason="Invalid actor/source, incompatible food or source out of range"; return ActivityOutcome.Fail; }
        if(!source.TakeFood()) { Reason="No food available"; return ActivityOutcome.Fail; }
        reserved=true;
        return source.Config.ConsumptionDurationSeconds==0?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(AnimalContext context,double seconds) => ElapsedSeconds+1e-9>=DurationSeconds?ActivityOutcome.Complete:ActivityOutcome.Continue;
    protected override void OnComplete(AnimalContext context)
    {
        if(!reserved) return;
        reserved=false; context.Animal.Feed(source!.Config.EnergyPerUnit);
    }
    protected override void OnAbort(AnimalContext context)
    {
        if(!reserved) return;
        reserved=false;
        if(source is not null&&context.World.Sources.Contains(source)) source.ReturnFood();
    }
}
public sealed record WaitRequest(double DurationSeconds,string Name="Wait") : ActivityRequest<AnimalContext>
{
    public override string Label => $"{Name} {DurationSeconds:g}s";
    public override Activity<AnimalContext> Create() => new WaitActivity(DurationSeconds,Name);
}
public sealed class WaitActivity(double duration,string name) : Activity<AnimalContext>(name,duration)
{
    protected override ActivityOutcome OnStart(AnimalContext context)
    {
        if(!context.IsEligible || !double.IsFinite(duration)||duration<0) { Reason="Invalid actor or duration"; return ActivityOutcome.Fail; }
        return duration==0?ActivityOutcome.Complete:ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(AnimalContext context,double seconds) => ElapsedSeconds+1e-9>=duration?ActivityOutcome.Complete:ActivityOutcome.Continue;
}
