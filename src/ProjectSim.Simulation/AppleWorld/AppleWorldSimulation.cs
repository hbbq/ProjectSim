using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.AppleWorld;

public sealed class AppleWorldSimulation : ISimulation
{
    private static long nextGeneration;
    private readonly DeterministicRandom random;
    private readonly List<AppleTree> trees=[];
    private readonly List<Animal> animals=[];
    private readonly List<DecisionAgent<WorldObservation,AnimalContext>> agents=[];
    private readonly List<HistorySample> history=[];
    private readonly List<SimulationEvent> events=[];
    private readonly DecisionCoordinator<WorldObservation,AnimalContext> decisions;
    private bool disposed;
    public long Generation { get; } = Interlocked.Increment(ref nextGeneration);
    public AppleWorldConfig Config { get; }
    public SimulationClock Clock { get; }
    public WorldBounds Bounds { get; }
    public IReadOnlyList<AppleTree> Trees => trees.AsReadOnly();
    public IReadOnlyList<Animal> Animals => animals.AsReadOnly();
    public IReadOnlyList<HistorySample> History => history.AsReadOnly();
    public IReadOnlyList<SimulationEvent> Events => events.AsReadOnly();
    public int LivingAnimals => animals.Count(a=>a.IsAlive);
    public int DeadAnimals => animals.Count-LivingAnimals;
    public int TotalApples => trees.Sum(t=>t.Apples);
    public bool IsWaitingForDecisions => decisions.IsWaiting;

    public AppleWorldSimulation(AppleWorldConfig config,IReadOnlyList<Position>? treePositions=null,IReadOnlyList<Position>? animalPositions=null)
    {
        Config=config.Validate(); Clock=new(config.TickSeconds); Bounds=new(config.Width,config.Height); random=new(config.Seed);
        decisions=new(Generation,Log);
        ValidatePositions(treePositions,config.TreeCount); ValidatePositions(animalPositions,config.AnimalCount);
        for(var i=0;i<config.TreeCount;i++) trees.Add(new(i+1,treePositions?[i]??TreePosition(i),config,random));
        for(var i=0;i<config.AnimalCount;i++)
        {
            var animal=new Animal(config.TreeCount+i+1,animalPositions?[i]??UniformPosition(),config); animals.Add(animal);
            var context=new AnimalContext(this,animal);
            var execution=new PlanExecutor<AnimalContext>(context,()=>context.IsEligible,message=>Log($"Animal {animal.Id}: {message}"));
            IController<WorldObservation,AnimalContext> controller=new ForagingController();
            if(config.DemoDecisionDelaySeconds>0) controller=new DelayedController(controller,config.DemoDecisionDelaySeconds);
            agents.Add(new(animal.Id,execution,controller,config.DecisionSettings,()=>context.IsEligible));
        }
        Log($"World initialized: seed {config.Seed}, {config.DecisionPolicy} decisions."); RecordHistory();
    }
    private void ValidatePositions(IReadOnlyList<Position>? positions,int count)
    {
        if(positions is not null && (positions.Count!=count || positions.Any(p=>!Bounds.Contains(p))))
            throw new ArgumentException("Explicit positions must match configured count and lie within bounds.");
    }
    private Position UniformPosition() => new(random.NextDouble()*Bounds.Width,random.NextDouble()*Bounds.Height);
    private Position TreePosition(int index)
    {
        var center=new Position(Bounds.Width/2,Bounds.Height/2);
        return Config.TreeDistribution switch {
            TreeDistribution.Clustered=>new(center.X+(random.NextDouble()-.5)*Bounds.Width*.2,center.Y+(random.NextDouble()-.5)*Bounds.Height*.2),
            TreeDistribution.Ring=>new(center.X+Math.Cos(index*2*Math.PI/Math.Max(1,Config.TreeCount))*Bounds.Width*.4,center.Y+Math.Sin(index*2*Math.PI/Math.Max(1,Config.TreeCount))*Bounds.Height*.4),
            _=>UniformPosition()
        };
    }
    public DecisionAgent<WorldObservation,AnimalContext> Actor(int id) => agents.Single(a=>a.ActorId==id);
    public void SetController(int actorId,IController<WorldObservation,AnimalContext> controller,DecisionSettings? settings=null)
    {
        var actor=Actor(actorId); AppleWorldConfig.ValidateSettings(settings??actor.Settings); decisions.Cancel(actor);
        actor.Controller=controller??throw new ArgumentNullException(nameof(controller)); actor.Settings=settings??actor.Settings;
        actor.Execution.Reconsider=true; actor.NextDecisionAt=Clock.SimulatedSeconds;
    }
    public void AssignPlan(int actorId,params ActivityRequest<AnimalContext>[] plan)
    {
        var actor=Actor(actorId); decisions.Cancel(actor); actor.Execution.Replace(plan);
        actor.Execution.Reconsider=false; actor.NextDecisionAt=Clock.SimulatedSeconds+actor.Settings.IntervalSeconds;
    }
    public void AbortPlan(int actorId,string reason="Experiment interruption")
    {
        var actor=Actor(actorId); decisions.Cancel(actor); actor.Execution.Abort(reason); actor.Execution.Reconsider=true;
    }
    public void RemoveAnimal(int actorId)
    {
        var actor=Actor(actorId); decisions.Cancel(actor); actor.Execution.Abort("Actor removed"); agents.Remove(actor); animals.RemoveAll(a=>a.Id==actorId);
    }
    public WorldObservation Observe()
    {
        var treeStates=trees.Select(t=>new TreeState(t.Id,t.Position.X,t.Position.Y,t.Apples,t.Capacity,t.NextProductionAt)).ToArray();
        var animalStates=animals.Select(a=> {
            var agent=Actor(a.Id); var activity=agent.Execution.Current;
            var current=activity is null ? null : new ActivityState(activity.Name,activity.Status.ToString(),activity.ElapsedSeconds,activity.DurationSeconds,activity.Progress,activity.TargetId,activity.Destination is Position destination ? destination : null,activity.Reason);
            var request=agent.LastRequest;
            return new AnimalState(a.Id,a.Position.X,a.Position.Y,a.Satiety,a.MaxSatiety,a.IsAlive,
                !a.IsAlive?"Dead":agent.Execution.HasPlan?(activity?.Name??"Plan pending"):"Idle",agent.Execution.HasPlan?activity?.TargetId:null,current,
                agent.Execution.Status.ToString(),agent.Execution.HasPlan,Array.AsReadOnly(agent.Execution.Remaining.ToArray()),
                agent.DecisionPending,agent.ResultReady,agent.Settings.Policy,request?.RequestId,request?.RequestedAt,request?.ApplyAt,
                agent.LastAppliedAt,agent.ComputationMilliseconds,agent.RequestsIssued,agent.ResultsApplied,agent.LastDecisionError);
        }).ToArray();
        return new(Array.AsReadOnly(treeStates),Array.AsReadOnly(animalStates),Config.HungerThreshold,Config.InteractionRange,Config.RestDurationSeconds,Config.WaitDurationSeconds);
    }
    /// <summary>Attempts one tick. False means the current boundary is waiting; time and domain state do not advance.</summary>
    public bool TryStep()
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        // All requests use one detached observation before any accepted decision changes a plan.
        decisions.PrepareBoundary(agents,Observe(),Clock.SimulatedSeconds,Clock.TickSeconds);
        if(!decisions.ApplyBoundary(agents,Clock.SimulatedSeconds)) return false;
        foreach(var agent in agents) if(agent.IsEligible) agent.Execution.StartReady();
        Clock.Advance();
        foreach(var tree in trees) if(tree.Advance(Clock.SimulatedSeconds,random)) Log($"Tree {tree.Id} produced an apple ({tree.Apples}).");
        foreach(var animal in animals.Where(a=>a.IsAlive))
        {
            animal.AdvanceMetabolism(Clock.TickSeconds);
            if(!animal.IsAlive) { HandleDeath(animal); continue; }
            Actor(animal.Id).Execution.Tick(Clock.TickSeconds);
            if(!animal.IsAlive) HandleDeath(animal);
        }
        RecordHistory(); return true;
    }
    public async ValueTask StepAsync(CancellationToken cancellationToken=default)
    {
        while(!TryStep()) await decisions.WaitForRequiredAsync(agents,Clock.SimulatedSeconds,cancellationToken).ConfigureAwait(false);
    }
    private void HandleDeath(Animal animal)
    {
        var actor=Actor(animal.Id); actor.Execution.Abort("Actor died"); decisions.Cancel(actor); Log($"Animal {animal.Id} died of starvation.");
    }
    private void Log(string message)
    {
        events.Add(new(Clock.Tick,message)); if(events.Count>200) events.RemoveAt(0);
    }
    private void RecordHistory()
    {
        history.Add(new(Clock.Tick,Clock.SimulatedSeconds,LivingAnimals,TotalApples,Array.AsReadOnly(animals.Select(a=>new SatietySample(a.Id,a.Satiety)).ToArray())));
        if(history.Count>2000) history.RemoveAt(0);
    }
    public void Dispose()
    {
        if(disposed) return; disposed=true;
        foreach(var actor in agents) { decisions.Cancel(actor); actor.Execution.Abort("World reset or disposed"); }
        decisions.Dispose();
    }
}
