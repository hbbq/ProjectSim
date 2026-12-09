using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.AppleWorld;

public sealed record AnimalContext(AppleWorldSimulation World,Animal Animal)
{
    public bool IsEligible => Animal.IsAlive && World.Animals.Contains(Animal);
}
public sealed record MoveToRequest(Position Destination,double Range=0,int? TreeId=null) : ActivityRequest<AnimalContext>
{
    public override string Label => TreeId is int id ? $"MoveTo tree {id}" : $"MoveTo ({Destination.X:F1}, {Destination.Y:F1})";
    public override Activity<AnimalContext> Create() => new MoveToActivity(this);
}
public sealed class MoveToActivity(MoveToRequest request) : Activity<AnimalContext>("MoveTo")
{
    private double initialDistance=double.NaN, remainingDistance;
    public override double? Progress => !double.IsFinite(initialDistance) ? null : initialDistance<=request.Range ? 1 : Math.Clamp((initialDistance-remainingDistance)/(initialDistance-request.Range),0,1);
    public override int? TargetId => request.TreeId;
    public override object Destination => request.Destination;
    protected override ActivityOutcome OnStart(AnimalContext context)
    {
        if(!context.IsEligible || !context.World.Bounds.Contains(request.Destination) || !double.IsFinite(request.Range) || request.Range<0 ||
            request.TreeId is int id && !context.World.Trees.Any(t=>t.Id==id))
        { Reason="Invalid actor, destination or target"; return ActivityOutcome.Fail; }
        initialDistance=remainingDistance=context.Animal.Position.DistanceTo(request.Destination);
        return remainingDistance<=request.Range ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(AnimalContext context,double seconds)
    {
        context.Animal.MoveTowards(request.Destination,seconds,context.World.Bounds);
        remainingDistance=context.Animal.Position.DistanceTo(request.Destination);
        if(!context.IsEligible) { Reason="Actor died"; return ActivityOutcome.Fail; }
        return remainingDistance<=request.Range ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }
}
public sealed record PickAndEatRequest(int TreeId) : ActivityRequest<AnimalContext>
{
    public override string Label => $"PickAndEat tree {TreeId}";
    public override Activity<AnimalContext> Create() => new PickAndEatActivity(TreeId);
}
public sealed class PickAndEatActivity(int treeId) : Activity<AnimalContext>("PickAndEat")
{
    private AppleTree? tree;
    private bool reserved;
    private double duration;
    public override int? TargetId => treeId;
    public override double? DurationSeconds => duration;
    protected override ActivityOutcome OnStart(AnimalContext context)
    {
        tree=context.World.Trees.FirstOrDefault(t=>t.Id==treeId);
        if(!context.IsEligible || tree is null || context.Animal.Position.DistanceTo(tree.Position)>context.World.Config.InteractionRange)
        { Reason="Invalid actor/tree or tree out of range"; return ActivityOutcome.Fail; }
        if(!tree.TakeApple()) { Reason="No apples available"; return ActivityOutcome.Fail; }
        reserved=true; duration=context.World.Config.EatingDurationSeconds;
        return duration==0 ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(AnimalContext context,double seconds) => ElapsedSeconds+1e-9>=duration ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    protected override void OnComplete(AnimalContext context)
    {
        if(!reserved) return; reserved=false; context.Animal.Feed(context.World.Config.AppleEnergy);
    }
    protected override void OnAbort(AnimalContext context)
    {
        if(!reserved) return; reserved=false;
        if(tree is not null && context.World.Trees.Contains(tree)) tree.ReturnApple();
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
        if(!context.IsEligible || !double.IsFinite(duration) || duration<0) { Reason="Invalid actor or duration"; return ActivityOutcome.Fail; }
        return duration==0 ? ActivityOutcome.Complete : ActivityOutcome.Continue;
    }
    protected override ActivityOutcome OnTick(AnimalContext context,double seconds) => ElapsedSeconds+1e-9>=duration ? ActivityOutcome.Complete : ActivityOutcome.Continue;
}
