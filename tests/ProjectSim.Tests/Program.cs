using System.Text.Json;
using ProjectSim.AppleWorld;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

var tests=new (string,Func<Task>)[] {
 ("Activity lifecycle effects run once",Lifecycle), ("Movement persists, uses simulated time and actual distance energy",Movement),
 ("Eating reserves at start and feeds once at completion",Eating), ("Abort refunds, respects capacity and grants no nutrition",AbortEating),
 ("Death and removal terminate activities",Death), ("Plans advance without decisions and discard failed tails",Plans),
 ("Same-snapshot synchronous competition resolves by actor ID",Competition), ("Decision intervals are independent of tick count",Intervals),
 ("Scheduled early/late results apply at the same fractional boundary",Scheduled), ("Async decisions keep time/activity advancing",Asynchronous),
 ("Reset and replacement invalidate stale decisions",StaleResults), ("Faults and cancellation release barriers and retain valid plans",Failures),
 ("Deterministic modes ignore computation completion timing",Determinism), ("Production uses seconds, seeded variation and capacity",Production),
 ("Boundaries and configuration validation",Boundaries), ("Single step remains pending without blocking controls",Session)
};
var failures=0;
foreach(var (name,run) in tests) {
 try { await run(); Console.WriteLine($"PASS {name}"); } catch(Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex}"); }
}
Console.WriteLine($"{tests.Length-failures}/{tests.Length} tests passed."); return failures==0?0:1;

static AppleWorldConfig Config() => new() {TreeCount=0,AnimalCount=1,InitialApples=0,TickSeconds=.5,InitialSatiety=50,
 BasalEnergyPerSecond=0,MovementEnergyPerMeter=0,ProductionVariationSeconds=0,DecisionIntervalSeconds=100};
static AppleWorldSimulation World(AppleWorldConfig c,IReadOnlyList<Position>? trees=null,IReadOnlyList<Position>? animals=null) {
 var w=new AppleWorldSimulation(c,trees,animals??Enumerable.Repeat(new Position(1,1),c.AnimalCount).ToArray());
 foreach(var a in w.Animals) w.SetController(a.Id,new Controller((_,_)=>ValueTask.FromResult(Decision<AnimalContext>.Keep())));
 return w;
}
static async Task Steps(AppleWorldSimulation w,int count) { for(var i=0;i<count;i++) await w.StepAsync(); }
static AnimalState Actor(AppleWorldSimulation w,int index=0) => w.Observe().Animals[index];
static async Task Ready(AppleWorldSimulation w,int index=0) {
 using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(5));
 while(!Actor(w,index).DecisionReady) await Task.Delay(1,timeout.Token);
}
static void Check(bool value,string message="Assertion failed") { if(!value) throw new InvalidOperationException(message); }
static void Equal<T>(T expected,T actual) { Check(EqualityComparer<T>.Default.Equals(expected,actual),$"Expected {expected}, got {actual}"); }
static void Near(double expected,double actual) { Check(double.IsFinite(actual)&&Math.Abs(expected-actual)<1e-8,$"Expected {expected:R}, got {actual:R}"); }
static void Reject(Action action) { try { action(); } catch(ArgumentException) { return; } throw new Exception("Expected rejection"); }

static Task Lifecycle() {
 var counts=new Counters(); var a=new Probe(counts,false); a.Start(counts); a.Start(counts); a.Tick(counts,1); a.Tick(counts,1); a.Abort(counts,"late");
 Equal(1,counts.Starts); Equal(1,counts.Completes); Equal(0,counts.Aborts); Equal(ActivityStatus.Completed,a.Status);
 var b=new Probe(counts,true); b.Start(counts); b.Abort(counts,"stop"); b.Abort(counts,"again"); b.Tick(counts,1);
 Equal(1,counts.Aborts); Equal(ActivityStatus.Aborted,b.Status); return Task.CompletedTask;
}
static async Task Movement() {
 using var w=World(Config() with {TickSeconds=.25,InitialSatiety=80,AnimalSpeed=2,BasalEnergyPerSecond=1,MovementEnergyPerMeter=2});
 var calls=0; w.SetController(1,new Controller((_,_)=>{calls++;return ValueTask.FromResult(Decision<AnimalContext>.Replace(new MoveToRequest(new(5,1))));}));
 await Steps(w,4); Near(3,w.Animals[0].Position.X); Near(75,w.Animals[0].Satiety); Equal(1,calls); Near(1,Actor(w).CurrentActivity!.ElapsedSeconds); Near(.5,Actor(w).CurrentActivity!.Progress!.Value);
 await Steps(w,4); Near(5,w.Animals[0].Position.X); Near(70,w.Animals[0].Satiety); Equal(1,calls); Equal("Completed",Actor(w).CurrentActivity!.Status);
}
static async Task Eating() {
 using var w=World(Config() with {TreeCount=1,InitialApples=1,BasalEnergyPerSecond=1,AppleEnergy=20,EatingDurationSeconds=2},[new(1,1)]);
 w.AssignPlan(2,new PickAndEatRequest(1)); await Steps(w,1); Equal(0,w.TotalApples); Near(49.5,w.Animals[0].Satiety); Near(.5,Actor(w).CurrentActivity!.ElapsedSeconds);
 await Steps(w,2); Near(48.5,w.Animals[0].Satiety); await Steps(w,1); Near(68,w.Animals[0].Satiety);
 await Steps(w,1); Near(67.5,w.Animals[0].Satiety); Equal("Completed",Actor(w).CurrentActivity!.Status);
 using var instant=World(Config() with {TreeCount=1,InitialApples=1,EatingDurationSeconds=0},[new(1,1)]);
 instant.AssignPlan(2,new PickAndEatRequest(1)); await Steps(instant,2); Near(75,instant.Animals[0].Satiety); Equal(0,instant.TotalApples);
}
static async Task AbortEating() {
 using var w=World(Config() with {TreeCount=1,InitialApples=1},[new(1,1)]);
 w.AssignPlan(2,new PickAndEatRequest(1)); await Steps(w,1); w.AbortPlan(2); w.AbortPlan(2); Equal(1,w.TotalApples); Near(50,w.Animals[0].Satiety);
 using var full=World(Config() with {TreeCount=1,InitialApples=1,AppleCapacity=1,ProductionIntervalSeconds=.5},[new(1,1)]);
 full.AssignPlan(2,new PickAndEatRequest(1)); await Steps(full,1); Equal(1,full.TotalApples); full.AbortPlan(2); Equal(1,full.TotalApples); Near(50,full.Animals[0].Satiety);
}
static async Task Death() {
 using var w=World(Config() with {TreeCount=1,InitialApples=1,InitialSatiety=1,BasalEnergyPerSecond=2},[new(1,1)]);
 w.AssignPlan(2,new PickAndEatRequest(1)); await Steps(w,1); Equal(0,w.LivingAnimals); Equal(1,w.TotalApples); Equal("Aborted",Actor(w).CurrentActivity!.Status);
 await Steps(w,4); Near(0,w.Animals[0].Satiety); Equal(0L,Actor(w).DecisionRequests);
 using var moving=World(Config() with {InitialSatiety=1,MovementEnergyPerMeter=10});
 moving.AssignPlan(1,new MoveToRequest(new(8,1))); await Steps(moving,1); Equal(0,moving.LivingAnimals); Equal("Aborted",Actor(moving).PlanStatus);
 using var pending=World(Config() with {DecisionPolicy=DecisionTimingPolicy.Asynchronous,InitialSatiety=1,BasalEnergyPerSecond=2});
 var deadGate=new Gate(); pending.SetController(1,deadGate); await pending.StepAsync(); Check(!Actor(pending).DecisionPending);
 deadGate.Result.SetResult(Decision<AnimalContext>.Replace(new WaitRequest(30))); await pending.StepAsync(); Near(0,pending.Animals[0].Satiety); Check(!Actor(pending).HasPlan);
 using var removed=World(Config() with {TreeCount=1,InitialApples=1},[new(1,1)]);
 removed.AssignPlan(2,new PickAndEatRequest(1)); await Steps(removed,1); removed.RemoveAnimal(2); Equal(1,removed.TotalApples); await Steps(removed,1); Equal(0,removed.Animals.Count);
}
static async Task Plans() {
 using var w=World(Config() with {TickSeconds=1,TreeCount=1,InitialApples=1,AnimalSpeed=1},[new(4,1)]);
 var calls=0; w.SetController(2,new Controller((_,_)=>{ calls++;return ValueTask.FromResult(calls==1?Decision<AnimalContext>.Replace(new MoveToRequest(new(4,1)),new PickAndEatRequest(1),new WaitRequest(1)):Decision<AnimalContext>.Keep()); }));
 await Steps(w,3); Equal(1,calls); Equal(2,Actor(w).RemainingPlan.Count); Near(4,w.Animals[0].Position.X);
 await Steps(w,3); Equal(1,calls); Near(75,w.Animals[0].Satiety); Equal("Completed",Actor(w).PlanStatus);
 using var failed=World(Config() with {TreeCount=1},[new(1,1)]); failed.AssignPlan(2,new PickAndEatRequest(1),new WaitRequest(20));
 await Steps(failed,1); Equal("Failed",Actor(failed).PlanStatus); Equal(0,Actor(failed).RemainingPlan.Count); await Steps(failed,1); Equal(1L,Actor(failed).DecisionRequests);
}
static async Task Competition() {
 using var w=World(Config() with {TreeCount=1,AnimalCount=2,InitialApples=1},[new(1,1)]);
 var first=new Gate(); var second=new Gate(); w.SetController(2,first); w.SetController(3,second);
 Check(!w.TryStep()); Equal(1,first.Calls); Equal(1,second.Calls); Equal(1,first.Observation!.Trees[0].Apples); Equal(1,second.Observation!.Trees[0].Apples);
 second.Result.SetResult(Decision<AnimalContext>.Replace(new PickAndEatRequest(1))); Check(!w.TryStep()); Equal(0L,w.Clock.Tick); Equal(1,w.TotalApples);
 first.Result.SetResult(Decision<AnimalContext>.Replace(new PickAndEatRequest(1))); await w.StepAsync(); Equal(0,w.TotalApples);
 Equal("Running",Actor(w).CurrentActivity!.Status); Equal("Failed",Actor(w,1).CurrentActivity!.Status);
 await Steps(w,3); Near(75,w.Animals[0].Satiety); Near(50,w.Animals[1].Satiety);
}
static async Task Intervals() {
 foreach(var dt in new[]{.1,.25}) {
  using var w=World(Config() with {TickSeconds=dt,DecisionIntervalSeconds=1}); var calls=0;
  w.AssignPlan(1,new WaitRequest(100)); w.SetController(1,new Controller((_,_)=>{calls++;return ValueTask.FromResult(Decision<AnimalContext>.Keep());}));
  await Steps(w,(int)(3/dt)+1); Equal(4,calls);
 }
}
static async Task Scheduled() {
 async Task<double> Run(bool early) {
  using var w=World(Config() with {TickSeconds=.1,DecisionPolicy=DecisionTimingPolicy.Scheduled,DecisionLatencySeconds=.4});
  w.AssignPlan(1,new WaitRequest(100)); await Steps(w,2); var gate=new Gate(); w.SetController(1,gate);
  Check(w.TryStep()); if(early) gate.Result.SetResult(Decision<AnimalContext>.Keep());
  while(w.Clock.Tick<6) Check(w.TryStep()); Near(.6,Actor(w).DecisionApplyAt!.Value); Equal(0L,Actor(w).DecisionsApplied);
  if(!early) { Check(!w.TryStep()); Equal(6L,w.Clock.Tick); gate.Result.SetResult(Decision<AnimalContext>.Keep()); }
  await w.StepAsync(); Near(.6,Actor(w).LastDecisionAppliedAt!.Value); return w.Animals[0].Satiety;
 }
 Near(await Run(true),await Run(false));
 using var fractional=World(Config() with {TickSeconds=.01,DecisionPolicy=DecisionTimingPolicy.Scheduled,DecisionLatencySeconds=.07});
 Check(fractional.TryStep()); Near(.07,Actor(fractional).DecisionApplyAt!.Value);
}
static async Task Asynchronous() {
 using var w=World(Config() with {TickSeconds=1,DecisionPolicy=DecisionTimingPolicy.Asynchronous,BasalEnergyPerSecond=1});
 w.AssignPlan(1,new WaitRequest(100)); var gate=new Gate(); w.SetController(1,gate); await Steps(w,5);
 Equal(5L,w.Clock.Tick); Near(45,w.Animals[0].Satiety); Near(5,Actor(w).CurrentActivity!.ElapsedSeconds); Equal(1,gate.Calls);
 gate.Result.SetResult(Decision<AnimalContext>.Keep()); await Ready(w); await w.StepAsync(); Near(6,Actor(w).CurrentActivity!.ElapsedSeconds); Near(5,Actor(w).LastDecisionAppliedAt!.Value);
 using var ended=World(Config() with {DecisionPolicy=DecisionTimingPolicy.Asynchronous}); ended.AssignPlan(1,new WaitRequest(.5));
 var keepGate=new Gate(); ended.SetController(1,keepGate); await ended.StepAsync(); Equal("Completed",Actor(ended).PlanStatus);
 keepGate.Result.SetResult(Decision<AnimalContext>.Keep()); await Ready(ended); await Steps(ended,2); Equal(2,keepGate.Calls);
 using var immediate=World(Config() with {TickSeconds=1,DecisionPolicy=DecisionTimingPolicy.Asynchronous});
 await Steps(immediate,1); Equal(0L,Actor(immediate).DecisionsApplied); await Steps(immediate,1); Near(1,Actor(immediate).LastDecisionAppliedAt!.Value);
}
static async Task StaleResults() {
 using var session=new SimulationSession<AppleWorldSimulation>(()=>World(Config())); var old=session.Simulation; var gate=new Gate(); old.SetController(1,gate);
 session.Step(); Check(session.StepPending); var generation=old.Generation; session.Reset(); Check(session.Simulation.Generation!=generation);
 gate.Result.SetResult(Decision<AnimalContext>.Replace(new MoveToRequest(new(20,1)))); await Task.Yield(); Equal(0L,session.Simulation.Clock.Tick); Equal(0L,Actor(session.Simulation).DecisionRequests);
 using var w=World(Config() with {DecisionPolicy=DecisionTimingPolicy.Asynchronous}); var stale=new Gate(); w.SetController(1,stale); await w.StepAsync();
 w.AssignPlan(1,new WaitRequest(42)); stale.Result.SetResult(Decision<AnimalContext>.Replace(new MoveToRequest(new(20,1)))); await w.StepAsync();
 Equal("Wait",Actor(w).CurrentActivity!.Name); Near(42,Actor(w).CurrentActivity!.DurationSeconds!.Value);
}
static async Task Failures() {
 using var w=World(Config() with {DecisionIntervalSeconds=2}); w.AssignPlan(1,new WaitRequest(20)); var calls=0;
 w.SetController(1,new Controller((_,_)=>{calls++;throw new InvalidOperationException("failed immediately");}));
 await Steps(w,3); Equal(1,calls); Check(Actor(w).DecisionError is not null); Near(1.5,Actor(w).CurrentActivity!.ElapsedSeconds);
 using var delayed=World(Config()); delayed.AssignPlan(1,new WaitRequest(20)); var gate=new Gate(); delayed.SetController(1,gate); Check(!delayed.TryStep());
 gate.Result.SetException(new Exception("failed asynchronously")); await delayed.StepAsync(); Check(!delayed.IsWaitingForDecisions); Check(Actor(delayed).HasPlan);
 using var cancelled=World(Config()); cancelled.SetController(1,new Controller((_,_)=>new(Task.FromCanceled<Decision<AnimalContext>>(new CancellationToken(true)))));
 await cancelled.StepAsync(); Check(!cancelled.IsWaitingForDecisions); Check(Actor(cancelled).DecisionError is not null);
}
static string Snapshot(AppleWorldSimulation w) => JsonSerializer.Serialize(new {w.Clock.Tick,w.TotalApples,Trees=w.Observe().Trees,
 Animals=w.Observe().Animals.Select(a=>new {a.Id,a.X,a.Y,a.Satiety,a.IsAlive,a.CurrentActivity,a.RemainingPlan,a.PlanStatus,a.DecisionRequests,a.DecisionsApplied,a.LastDecisionAppliedAt})});
static async Task Determinism() {
 foreach(var policy in new[]{DecisionTimingPolicy.Synchronous,DecisionTimingPolicy.Scheduled}) {
  var config=new AppleWorldConfig {TickSeconds=.2,DecisionPolicy=policy,DecisionLatencySeconds=.6};
  using var fast=new AppleWorldSimulation(config); using var delayed=new AppleWorldSimulation(config);
  foreach(var a in delayed.Animals) delayed.SetController(a.Id,new YieldingController());
  for(var i=0;i<200;i++) {await fast.StepAsync();await delayed.StepAsync();Equal(Snapshot(fast),Snapshot(delayed));}
 }
}
static async Task Production() {
 using var w=World(Config() with {TreeCount=1,AnimalCount=0,TickSeconds=.25,ProductionIntervalSeconds=.75,AppleCapacity=2},[new(1,1)]);
 await Steps(w,2); Equal(0,w.TotalApples); await Steps(w,1); Equal(1,w.TotalApples); await Steps(w,12); Equal(2,w.TotalApples); Check(w.Trees[0].NextProductionAt>w.Clock.SimulatedSeconds);
 using var varied=World(Config() with {TreeCount=1,AnimalCount=0,ProductionIntervalSeconds=2,ProductionVariationSeconds=.5},[new(1,1)]);
 var intervals=new HashSet<double>();
 for(var i=0;i<40;i++) { var before=varied.Trees[0].NextProductionAt; await varied.StepAsync(); if(varied.Trees[0].NextProductionAt!=before) {var next=varied.Trees[0].NextProductionAt-varied.Clock.SimulatedSeconds;Check(next>=1.5&&next<=2.5);intervals.Add(next);} }
 Check(intervals.Count>1);
}
static async Task Boundaries() {
 using var w=World(Config()); w.AssignPlan(1,new MoveToRequest(new(-1,1))); await w.StepAsync(); Equal("Failed",Actor(w).PlanStatus); Near(1,w.Animals[0].Position.X);
 using var distant=World(Config() with {TreeCount=1,InitialApples=1},[new(10,1)]); distant.AssignPlan(2,new PickAndEatRequest(1)); await distant.StepAsync();
 Equal("Failed",Actor(distant).PlanStatus); Equal(1,distant.TotalApples); Near(50,distant.Animals[0].Satiety);
 var incompatible=new PickAndEatRequest(1).Create(); incompatible.Start(new AnimalContext(distant,new Animal(999,new(10,1),Config())));
 Equal(ActivityStatus.Failed,incompatible.Status); Equal(1,distant.TotalApples);
 Reject(()=>new AppleWorldSimulation(Config() with {TickSeconds=0})); Reject(()=>new AppleWorldSimulation(Config() with {ProductionVariationSeconds=12}));
 Reject(()=>new AppleWorldSimulation(Config() with {EatingDurationSeconds=-1})); Reject(()=>new AppleWorldSimulation(Config() with {DecisionIntervalSeconds=0}));
 Reject(()=>new AppleWorldSimulation(Config() with {DecisionLatencySeconds=double.NaN})); Reject(()=>new AppleWorldSimulation(Config() with {InteractionRange=2}));
}
static async Task Session() {
 using var session=new SimulationSession<AppleWorldSimulation>(()=>World(Config())); Near(1,session.Speed); var gate=new Gate(); session.Simulation.SetController(1,gate);
 session.Step(); Check(session.StepPending&&!session.IsRunning); Equal(0L,session.Simulation.Clock.Tick); Check(!session.Pump()); Equal(1,gate.Calls);
 gate.Result.SetResult(Decision<AnimalContext>.Keep()); await Ready(session.Simulation); Check(session.Pump()); Check(!session.StepPending); Equal(1L,session.Simulation.Clock.Tick);
 session.Pause(); Check(!session.Pump()); session.Reset(); Equal(0L,session.Simulation.Clock.Tick); Check(!session.IsRunning); Reject(()=>session.SetSpeed(double.NaN));
}
sealed class Controller(Func<WorldObservation,DecisionRequestInfo,ValueTask<Decision<AnimalContext>>> decide) : IController<WorldObservation,AnimalContext> {
 public ValueTask<Decision<AnimalContext>> DecideAsync(WorldObservation observation,DecisionRequestInfo request,CancellationToken token)=>decide(observation,request);
}
sealed class Gate : IController<WorldObservation,AnimalContext> {
 public TaskCompletionSource<Decision<AnimalContext>> Result {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
 public int Calls {get;private set;} public WorldObservation? Observation {get;private set;}
 public ValueTask<Decision<AnimalContext>> DecideAsync(WorldObservation o,DecisionRequestInfo r,CancellationToken token) { Calls++;Observation=o;return Calls==1?new(Result.Task):ValueTask.FromResult(Decision<AnimalContext>.Keep()); }
}
sealed class YieldingController : IController<WorldObservation,AnimalContext> {
 private readonly ForagingController inner=new();
 public async ValueTask<Decision<AnimalContext>> DecideAsync(WorldObservation o,DecisionRequestInfo r,CancellationToken token) { await Task.Yield();return await inner.DecideAsync(o,r,token); }
}
sealed class Counters { public int Starts,Completes,Aborts; }
sealed class Probe(Counters counters,bool continueRunning) : Activity<Counters>("Probe") {
 protected override ActivityOutcome OnStart(Counters context) {counters.Starts++;return ActivityOutcome.Continue;}
 protected override ActivityOutcome OnTick(Counters context,double seconds)=>continueRunning?ActivityOutcome.Continue:ActivityOutcome.Complete;
 protected override void OnComplete(Counters context)=>counters.Completes++;
 protected override void OnAbort(Counters context)=>counters.Aborts++;
}
