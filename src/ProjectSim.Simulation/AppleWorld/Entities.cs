using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.AppleWorld;

public sealed class AppleTree : Entity, ISpatial
{
    private readonly double interval, variation;
    public AppleTree(int id, Position position, AppleWorldConfig config, DeterministicRandom random) : base(id)
    {
        Position=position; Apples=config.InitialApples; Capacity=config.AppleCapacity;
        interval=config.ProductionIntervalSeconds; variation=config.ProductionVariationSeconds; NextProductionAt=NextInterval(random);
    }
    public Position Position { get; }
    public int Apples { get; private set; }
    public int Capacity { get; }
    public double NextProductionAt { get; private set; }
    private double NextInterval(DeterministicRandom random) => interval + (random.NextDouble()*2-1)*variation;
    internal bool Advance(double now, DeterministicRandom random)
    {
        if (now+1e-9 < NextProductionAt) return false;
        var produced=Apples<Capacity; if(produced) Apples++;
        NextProductionAt=now+NextInterval(random); return produced;
    }
    internal bool TakeApple() { if(Apples==0) return false; Apples--; return true; }
    internal bool ReturnApple() { if(Apples>=Capacity) return false; Apples++; return true; }
}
public sealed class Animal(int id, Position position, AppleWorldConfig config) : Entity(id), ISpatial, INourishable
{
    public Position Position { get; private set; } = position;
    public double Speed { get; } = config.AnimalSpeed;
    public double Satiety { get; private set; } = config.InitialSatiety;
    public double MaxSatiety { get; } = config.MaxSatiety;
    public bool IsAlive => Satiety>0;
    internal void Consume(double energy) { if(IsAlive) Satiety=Math.Max(0,Satiety-energy); }
    internal void AdvanceMetabolism(double seconds) => Consume(config.BasalEnergyPerSecond*seconds);
    internal void Feed(double energy) { if(IsAlive) Satiety=Math.Min(MaxSatiety,Satiety+energy); }
    internal double MoveTowards(Position destination, double seconds, WorldBounds bounds)
    {
        if(!IsAlive) return 0;
        var next=bounds.Clamp(Position.MoveTowards(destination,Speed*seconds)); var distance=Position.DistanceTo(next);
        Position=next; Consume(distance*config.MovementEnergyPerMeter); return distance;
    }
}
public sealed record ActivityState(string Name, string Status, double ElapsedSeconds, double? DurationSeconds, double? Progress, int? TargetId, Position? Destination, string? Reason);
public sealed record TreeState(int Id,double X,double Y,int Apples,int Capacity,double NextProductionAt)
{ public Position Position => new(X,Y); }
public sealed record AnimalState(int Id,double X,double Y,double Satiety,double MaxSatiety,bool IsAlive,
    string Activity,int? TargetTreeId,ActivityState? CurrentActivity,string PlanStatus,bool HasPlan,IReadOnlyList<string> RemainingPlan,
    bool DecisionPending,bool DecisionReady,DecisionTimingPolicy DecisionPolicy,long? DecisionRequestId,double? DecisionRequestedAt,
    double? DecisionApplyAt,double? LastDecisionAppliedAt,double? ComputationMilliseconds,long DecisionRequests,long DecisionsApplied,string? DecisionError)
{ public Position Position => new(X,Y); }
public sealed record WorldObservation(IReadOnlyList<TreeState> Trees,IReadOnlyList<AnimalState> Animals,double HungerThreshold,double InteractionRange,double RestDurationSeconds,double WaitDurationSeconds);
public sealed record SatietySample(int Id,double Value);
public sealed record HistorySample(long Tick,double SimulatedSeconds,int LivingAnimals,int TotalApples,IReadOnlyList<SatietySample> Satiety);
public sealed record SimulationEvent(long Tick,string Message);

public sealed class ForagingController : IController<WorldObservation,AnimalContext>
{
    public ValueTask<Decision<AnimalContext>> DecideAsync(WorldObservation observation,DecisionRequestInfo request,CancellationToken cancellationToken)
    {
        var animal=observation.Animals.Single(a=>a.Id==request.ActorId);
        var hungry=animal.Satiety<observation.HungerThreshold;
        // Reconsider rest when hunger crosses the threshold; retain moving/eating progress.
        if(animal.HasPlan && (animal.Activity!="Rest" || !hungry)) return ValueTask.FromResult(Decision<AnimalContext>.Keep());
        if(!hungry) return ValueTask.FromResult(Decision<AnimalContext>.Replace(new WaitRequest(observation.RestDurationSeconds,"Rest")));
        var tree=observation.Trees.Where(t=>t.Apples>0).OrderBy(t=>animal.Position.DistanceTo(t.Position)).ThenBy(t=>t.Id).FirstOrDefault();
        if(tree is null) return ValueTask.FromResult(Decision<AnimalContext>.Replace(new WaitRequest(observation.WaitDurationSeconds)));
        return ValueTask.FromResult(animal.Position.DistanceTo(tree.Position)<=observation.InteractionRange
            ? Decision<AnimalContext>.Replace(new PickAndEatRequest(tree.Id))
            : Decision<AnimalContext>.Replace(new MoveToRequest(tree.Position,observation.InteractionRange,tree.Id),new PickAndEatRequest(tree.Id)));
    }
}

/// <summary>Development-only wall-clock delay; the controller remains unaware of scheduling policy.</summary>
public sealed class DelayedController(IController<WorldObservation,AnimalContext> inner,double delaySeconds) : IController<WorldObservation,AnimalContext>
{
    public async ValueTask<Decision<AnimalContext>> DecideAsync(WorldObservation observation,DecisionRequestInfo request,CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds),cancellationToken).ConfigureAwait(false);
        return await inner.DecideAsync(observation,request,cancellationToken).ConfigureAwait(false);
    }
}
