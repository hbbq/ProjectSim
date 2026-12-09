using System.Text.Json.Serialization;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<DeathCause>))]
public enum DeathCause { Starvation, OldAge }
[JsonConverter(typeof(JsonStringEnumConverter<AnimalOrigin>))]
public enum AnimalOrigin { Initial, NaturalBirth, Spawned }

public sealed class FoodSource : Entity, ISpatial
{
    public FoodSource(int id, FoodSourceConfig config, DeterministicRandom random)
        : this(id, config, config.InitialFood, Interval(config, random)) { }

    internal FoodSource(int id, FoodSourceConfig config, int availableFood, double nextProductionAt) : base(id)
    {
        Config = config;
        Food = availableFood;
        NextProductionAt = nextProductionAt;
    }

    public FoodSourceConfig Config { get; }
    public Position Position => Config.Position;
    public FoodType FoodType => Config.FoodType;
    public int Food { get; private set; }
    public int Capacity => Config.Capacity;
    public double NextProductionAt { get; private set; }
    private static double Interval(FoodSourceConfig config,DeterministicRandom random) => config.ProductionIntervalSeconds+(random.NextDouble()*2-1)*config.ProductionVariationSeconds;
    internal void Advance(double now,DeterministicRandom random)
    {
        // Account for every production interval, including ticks larger than the interval.
        while(now+1e-9>=NextProductionAt)
        {
            if(Food<Capacity) Food++;
            NextProductionAt+=Interval(Config,random);
        }
    }
    internal bool TakeFood() { if(Food<=0) return false; Food--; return true; }
    internal void ReturnFood() { if(Food<Capacity) Food++; }
}
public sealed class Animal : Entity, ISpatial, INourishable
{
    public Animal(int id,Position position,SpeciesDefinition species,double variation,DeterministicRandom random,double? initialSatiety=null) : base(id)
    {
        Position=position; Species=species;
        double Sample(double value) => variation==0?value:value*(1+(random.NextDouble()*2-1)*variation);
        Speed=Sample(species.MovementSpeed); BasalEnergyPerSecond=Sample(species.BasalEnergyPerSecond);
        MaximumLifespanSeconds=Sample(species.MaximumLifespanSeconds);
        Satiety=initialSatiety??species.InitialSatiety;
        NextReproductionAgeSeconds=species.MinimumReproductiveAgeSeconds;
        if(Satiety<=0) DeathCause=Ecosystem.DeathCause.Starvation;
    }
    internal Animal(AnimalCheckpoint state, SpeciesDefinition species) : base(state.Id)
    {
        Species = species;
        Position = state.Position;
        Speed = state.Speed;
        BasalEnergyPerSecond = state.BasalEnergyPerSecond;
        MaximumLifespanSeconds = state.MaximumLifespanSeconds;
        Satiety = state.Satiety;
        AgeSeconds = state.AgeSeconds;
        NextReproductionAgeSeconds = state.NextReproductionAgeSeconds;
    }

    public SpeciesDefinition Species { get; }
    public AnimalOrigin Origin { get; internal set; }
    public Position Position { get; private set; }
    public double Speed { get; }
    public double BasalEnergyPerSecond { get; }
    public double MaximumLifespanSeconds { get; }
    public double MaxSatiety => Species.MaxSatiety;
    public double Satiety { get; private set; }
    public double AgeSeconds { get; private set; }
    public DeathCause? DeathCause { get; private set; }
    public bool IsAlive => DeathCause is null;
    public double NextReproductionAgeSeconds { get; private set; }
    public double ReproductionCooldownRemaining => Math.Max(0,NextReproductionAgeSeconds-AgeSeconds);
    public bool ReproductionEligible => IsAlive && Species.ReproductionEnabled && AgeSeconds+1e-9>=Species.MinimumReproductiveAgeSeconds
        && ReproductionCooldownRemaining<=1e-9 && Satiety>Species.ReproductionSatietyThreshold && Satiety>=Species.ReproductionEnergyCost;
    internal void Consume(double energy)
    {
        if(!IsAlive) return;
        Satiety=Math.Max(0,Satiety-energy);
        if(Satiety<=0) DeathCause=Ecosystem.DeathCause.Starvation;
    }
    internal void AdvanceMetabolism(double seconds)
    {
        if(!IsAlive) return;
        AgeSeconds+=seconds;
        Consume(BasalEnergyPerSecond*seconds);
        if(IsAlive && AgeSeconds+1e-9>=MaximumLifespanSeconds) DeathCause=Ecosystem.DeathCause.OldAge;
    }
    internal void Feed(double energy) { if(IsAlive) Satiety=Math.Min(MaxSatiety,Satiety+energy); }
    internal double MoveTowards(Position destination,double seconds,WorldBounds bounds)
    {
        if(!IsAlive) return 0;
        var next=bounds.Clamp(Position.MoveTowards(destination,Speed*seconds)); var distance=Position.DistanceTo(next);
        Position=next; Consume(distance*Species.MovementEnergyPerMeter); return distance;
    }
    internal void PayReproduction()
    {
        Consume(Species.ReproductionEnergyCost);
        NextReproductionAgeSeconds=AgeSeconds+Species.ReproductionCooldownSeconds;
    }
}

public sealed record ActivityState(string Name,string Status,double ElapsedSeconds,double? DurationSeconds,double? Progress,int? TargetId,Position? Destination,string? Reason);
public sealed record FoodSourceState(int Id,FoodSourceKind Kind,FoodType FoodType,double X,double Y,int Food,int Capacity,double NextProductionAt,double EnergyPerUnit,double ConsumptionDurationSeconds,double InteractionRange)
{ public Position Position => new(X,Y); }
public sealed record AnimalState(int Id,string Species,double X,double Y,double Satiety,double MaxSatiety,bool IsAlive,
    double AgeSeconds,double MaximumLifespanSeconds,double Speed,double BasalEnergyPerSecond,double MovementEnergyPerMeter,
    double HungerThreshold,IReadOnlyList<FoodType> CompatibleFoodTypes,bool ReproductionEligible,double ReproductionCooldownRemaining,DeathCause? DeathCause,
    string Activity,int? TargetSourceId,ActivityState? CurrentActivity,string PlanStatus,bool HasPlan,IReadOnlyList<string> RemainingPlan,
    bool DecisionPending,bool DecisionReady,DecisionTimingPolicy DecisionPolicy,long? DecisionRequestId,double? DecisionRequestedAt,
    double? DecisionApplyAt,double? LastDecisionAppliedAt,double? ComputationMilliseconds,long DecisionRequests,long DecisionsApplied,string? DecisionError,AnimalOrigin Origin)
{ public Position Position => new(X,Y); }
public sealed record WorldObservation(IReadOnlyList<FoodSourceState> Sources,IReadOnlyList<AnimalState> Animals,double RestDurationSeconds,double WaitDurationSeconds);
public sealed record SpeciesStatistics(string Name,int Living,int Births,int Deaths,double AverageSatiety,long Spawned);
public sealed record FoodStatistics(FoodType FoodType,int Available);
public sealed record HistorySample(long Tick,double SimulatedSeconds,int LivingAnimals,int Births,int Deaths,int StarvationDeaths,int OldAgeDeaths,
    IReadOnlyList<SpeciesStatistics> Species,IReadOnlyList<FoodStatistics> Food,bool PopulationLimitReached,long Spawned);
public sealed record SimulationEvent(long Tick,string Message);

public sealed class ForagingController : IController<WorldObservation,EcosystemActorContext>
{
    public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation,DecisionRequestInfo request,CancellationToken cancellationToken)
    {
        var animal=observation.Animals.Single(a=>a.Id==request.ActorId);
        var activity = animal.HasPlan ? animal.Activity : null;
        if (activity == ConsumeFoodActivity.ActivityName)
            return ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());

        var hungry = animal.Satiety < animal.HungerThreshold;
        if (!hungry && activity != "MoveTo")
            return activity == "Rest"
                ? ValueTask.FromResult(Decision<EcosystemActorContext>.Keep())
                : ReplacePlan(new WaitRequest(observation.RestDurationSeconds, "Rest"));

        var position = animal.Position;
        var source = observation.Sources.Where(s => s.Food > 0 && animal.CompatibleFoodTypes.Contains(s.FoodType))
            .OrderBy(s => position.DistanceTo(s.Position)).ThenBy(s => s.Id).FirstOrDefault();
        if (source is null)
            return activity == "Wait"
                ? ValueTask.FromResult(Decision<EcosystemActorContext>.Keep())
                : ReplacePlan(new WaitRequest(observation.WaitDurationSeconds));
        if (activity == "MoveTo" && animal.TargetSourceId == source.Id)
            return ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());

        return position.DistanceTo(source.Position) <= source.InteractionRange
            ? ReplacePlan(new ConsumeFoodRequest(source.Id))
            : ReplacePlan(new MoveToRequest(source.Position, source.InteractionRange, source.Id), new ConsumeFoodRequest(source.Id));

        static ValueTask<Decision<EcosystemActorContext>> ReplacePlan(params ActivityRequest<EcosystemActorContext>[] plan) =>
            ValueTask.FromResult(Decision<EcosystemActorContext>.Replace(plan) with { PreserveRunningActivity = ConsumeFoodActivity.ActivityName });
    }
}
public sealed class DelayedController(IController<WorldObservation,EcosystemActorContext> inner,double delaySeconds) : IController<WorldObservation,EcosystemActorContext>
{
    internal bool IsBuiltIn => inner is ForagingController;

    public async ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation,DecisionRequestInfo request,CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds),cancellationToken).ConfigureAwait(false);
        return await inner.DecideAsync(observation,request,cancellationToken).ConfigureAwait(false);
    }
}
