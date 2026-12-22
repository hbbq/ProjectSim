using System.Text.Json.Serialization;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<DeathCause>))]
public enum DeathCause { Starvation, OldAge, Predation, Dehydration }
[JsonConverter(typeof(JsonStringEnumConverter<AnimalOrigin>))]
public enum AnimalOrigin { Initial, NaturalBirth, Spawned }

public sealed class FoodSource : Entity, ISpatial
{
    public FoodSource(int id, FoodSourceConfig config, DeterministicRandom random)
        : this(id, config, config.InitialFood, Interval(config, random)) { }

    internal FoodSource(int id, FoodSourceConfig config, int availableFood, double nextProductionAt, double? expiresAt = null,
        int? animalId = null, string? species = null, DeathCause? deathCause = null) : base(id)
    {
        Config = config;
        Food = availableFood;
        NextProductionAt = nextProductionAt;
        ExpiresAt = expiresAt;
        AnimalId = animalId;
        Species = species;
        DeathCause = deathCause;
    }

    public FoodSourceConfig Config { get; }
    public Position Position => Config.Position;
    public FoodType FoodType => Config.FoodType;
    public int Food { get; private set; }
    public int Capacity => Config.Capacity;
    public double NextProductionAt { get; private set; }
    public double? ExpiresAt { get; }
    public int? AnimalId { get; }
    public string? Species { get; }
    public DeathCause? DeathCause { get; }
    internal int Reservations { get; private set; }
    internal int GatherReservations { get; private set; }
    internal bool IsExpired(double now) => ExpiresAt is double expiration && now + 1e-9 >= expiration;
    private static double Interval(FoodSourceConfig config,DeterministicRandom random) => config.ProductionIntervalSeconds+(random.NextDouble()*2-1)*config.ProductionVariationSeconds;
    internal void Advance(double now,DeterministicRandom random)
    {
        // Account for every production interval, including ticks larger than the interval.
        while(now+1e-9>=NextProductionAt)
        {
            if (Food + GatherReservations < Capacity) Food++;
            NextProductionAt+=Interval(Config,random);
        }
    }
    internal bool ReserveFood()
    {
        if (Food <= 0) return false;
        Food--;
        Reservations++;
        return true;
    }

    internal void RestoreReservation() => Reservations++;

    internal void ReleaseReservation(bool returnFood)
    {
        Reservations--;
        if (returnFood && Food + GatherReservations < Capacity) Food++;
    }

    internal bool ReserveGather()
    {
        if (Food <= 0) return false;
        Food--;
        GatherReservations++;
        return true;
    }

    internal void RestoreGatherReservation() => GatherReservations++;

    internal void ReleaseGather(bool returnFood)
    {
        GatherReservations--;
        if (returnFood) Food++;
    }
}
public sealed partial class Animal : Entity, ISpatial, INourishable
{
    public Animal(int id,Position position,SpeciesDefinition species,double variation,DeterministicRandom random,double? initialSatiety=null,double? initialHydration=null) : base(id)
    {
        Position=position; Species=species;
        Inventory = CreateInventory(species);
        SpatialMemory = species.Human is null ? null : [];
        double Sample(double value) => variation==0?value:value*(1+(random.NextDouble()*2-1)*variation);
        Speed=Sample(species.MovementSpeed); BasalEnergyPerSecond=Sample(species.BasalEnergyPerSecond);
        MaximumLifespanSeconds=Sample(species.MaximumLifespanSeconds);
        Endurance = species.Endurance.Maximum;
        Satiety=initialSatiety??species.InitialSatiety;
        Hydration=initialHydration??species.Hydration.InitialHydration;
        NextReproductionAgeSeconds=species.MinimumReproductiveAgeSeconds;
        if(Satiety<=0) DeathCause=Ecosystem.DeathCause.Starvation;
        else if(Hydration<=0) DeathCause=Ecosystem.DeathCause.Dehydration;
    }
    internal Animal(AnimalCheckpoint state, SpeciesDefinition species) : base(state.Id)
    {
        Species = species;
        Inventory = CreateInventory(species);
        SpatialMemory = species.Human is null ? null : [];
        if ((Inventory is null) != (state.Inventory is null)) throw new InvalidDataException("Inventory does not match species.");
        if (state.Inventory is { } inventory) Inventory!.Restore(inventory);
        Position = state.Position;
        DisplayName = state.DisplayName;
        ShelterId = state.ShelterId;
        Speed = state.Speed;
        BasalEnergyPerSecond = state.BasalEnergyPerSecond;
        MaximumLifespanSeconds = state.MaximumLifespanSeconds;
        Satiety = state.Satiety;
        Hydration = state.Hydration;
        Endurance = state.Endurance ?? species.Endurance.Maximum;
        Exhausted = state.Exhausted;
        AgeSeconds = state.AgeSeconds;
        NextReproductionAgeSeconds = state.NextReproductionAgeSeconds;
    }

    public AnimalBehaviorState Behavior { get; internal set; } = AnimalBehaviorState.None;
    public int? HomeSettlementId { get; internal set; }
    public string? DisplayName { get; internal set; }
    public int? ShelterId { get; internal set; }
    internal double? AwayFromHomeSince { get; set; }
    public SpeciesDefinition Species { get; }
    public Inventory? Inventory { get; }
    internal Dictionary<(int, FoodType?), SpatialMemoryRecord>? SpatialMemory { get; }
    internal SpatialMemoryRecord? MemoryDestination { get; set; }
    private static Inventory? CreateInventory(SpeciesDefinition species) => species.Human is { } human
        ? new Inventory(human.InventoryCapacity, species.CompatibleFoodTypes.Contains(FoodType.RootVegetable)
            ? [FoodType.Apple, FoodType.Berry, FoodType.Wood, FoodType.Stone, FoodType.StoneAxe, FoodType.RootVegetable, FoodType.RootVegetableSeed]
            : [FoodType.Apple, FoodType.Berry, FoodType.Wood, FoodType.Stone, FoodType.StoneAxe]) : null;
    public int? BurrowId { get; internal set; }
    internal double? BurrowEntryAt { get; set; }
    internal double BurrowReentryAt { get; set; }
    internal int[] KnownBurrowIds { get; set; } = [];
    public AnimalOrigin Origin { get; internal set; }
    public Position Position { get; private set; }
    public double Speed { get; }
    public double BasalEnergyPerSecond { get; }
    public double MaximumLifespanSeconds { get; }
    public double MaxSatiety => Species.MaxSatiety;
    public double Satiety { get; private set; }
    public double Hydration { get; private set; }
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
    internal void AdvanceMetabolism(double seconds, double basalMultiplier = 1)
    {
        if(!IsAlive) return;
        AgeSeconds+=seconds;
        Consume(BasalEnergyPerSecond*seconds*basalMultiplier);
        ConsumeWater(Species.Hydration.BasalWaterPerSecond*seconds*basalMultiplier);
        if(IsAlive && AgeSeconds+1e-9>=MaximumLifespanSeconds) DeathCause=Ecosystem.DeathCause.OldAge;
    }
    internal void Feed(double energy) { if(IsAlive) Satiety=Math.Min(MaxSatiety,Satiety+energy); }
    internal void Hydrate(double hydration) { if(IsAlive) Hydration=Math.Min(Species.Hydration.MaxHydration,Hydration+hydration); }
    private void ConsumeWater(double water)
    {
        if(!IsAlive) return;
        Hydration=Math.Max(0,Hydration-water);
        if(Hydration<=0) DeathCause=Ecosystem.DeathCause.Dehydration;
    }
    internal void SetPosition(Position position) => Position = position;
    internal void KillByPredation() => DeathCause = Ecosystem.DeathCause.Predation;
    internal void PayReproduction()
    {
        Consume(Species.ReproductionEnergyCost);
        NextReproductionAgeSeconds=AgeSeconds+Species.ReproductionCooldownSeconds;
    }
}

public sealed record ActivityState(string Name,string Status,double ElapsedSeconds,double? DurationSeconds,double? Progress,int? TargetId,Position? Destination,string? Reason,MovementMode? MovementMode=null,double? EffectiveMovementSpeed=null);
public sealed record FoodSourceState(int Id,FoodSourceKind Kind,FoodType FoodType,double X,double Y,int Food,int Capacity,double? NextProductionAt,double EnergyPerUnit,double ConsumptionDurationSeconds,double InteractionRange,double? ExpiresAt=null,double HydrationPerUnit=0,int? AnimalId=null,string? Species=null,DeathCause? DeathCause=null)
{ public Position Position => new(X,Y); }
public sealed record AnimalState(int Id,string Species,double X,double Y,double Satiety,double MaxSatiety,bool IsAlive,
    double AgeSeconds,double MaximumLifespanSeconds,double Speed,double BasalEnergyPerSecond,double MovementEnergyPerMeter,
    double HungerThreshold,IReadOnlyList<FoodType> CompatibleFoodTypes,bool ReproductionEligible,double ReproductionCooldownRemaining,DeathCause? DeathCause,
    string Activity,int? TargetSourceId,ActivityState? CurrentActivity,string PlanStatus,bool HasPlan,IReadOnlyList<string> RemainingPlan,
    bool DecisionPending,bool DecisionReady,DecisionTimingPolicy DecisionPolicy,long? DecisionRequestId,double? DecisionRequestedAt,
    double? DecisionApplyAt,double? LastDecisionAppliedAt,double? ComputationMilliseconds,long DecisionRequests,long DecisionsApplied,string? DecisionError,AnimalOrigin Origin,
    AnimalBehavior Behavior,double? BehaviorRemainingSeconds,Position? BehaviorDestination,IReadOnlyList<int> SocialNeighbors,
    Position? SocialCenter,[property: JsonIgnore] double? BehaviorExpiresAt, double Hydration,HydrationConfig HydrationSettings, PerceptionConfig? Perception=null,
    IReadOnlyList<DetectedEntity>? DetectedEntities=null, int? BehaviorTargetId=null,
    double? FleeUntil=null,Position? LastThreatPosition=null,int WanderLegsRemaining=0,double? SearchHeadingRadians=null,
    InventoryState? Inventory=null, HumanConfig? Human=null, int? DesignatedStorageId=null, Position? DesignatedStoragePosition=null,
    int? HomeSettlementId=null, HomeSettlementObservation? HomeSettlement=null, double? DistanceFromHome=null,
    double? SecondsAwayFromHome=null, bool IsAtHome=false, string? DisplayName=null, int? ShelterId=null,
    double Endurance=100, double MaxEndurance=100, bool Exhausted=false,
    IReadOnlyList<SpatialMemoryRecord>? SpatialMemory=null, int? MemoryDestinationId=null)
{
    public Position Position => new(X,Y);
    public int? BurrowId { get; init; }
    public double? BurrowEntryAt { get; init; }
    public double BurrowReentryAt { get; init; }
}
public sealed record WorldObservation(IReadOnlyList<FoodSourceState> Sources,IReadOnlyList<AnimalState> Animals,double WaitDurationSeconds,
    IReadOnlyDictionary<string,AnimalBehaviorConfig> BehaviorBySpecies,WorldBounds Bounds,int Seed,IReadOnlyList<WaterSourceState> WaterSources,PredatorConfig? Predator=null,
    IReadOnlyList<InventoryContainerState>? Containers=null, WorldTime? WorldTime=null, BuilderObservation? Builders=null, AgricultureObservation? Agriculture=null)
{
    public IReadOnlyList<BurrowState>? Burrows { get; init; }
}
[JsonConverter(typeof(JsonStringEnumConverter<DetectionKind>))]
public enum DetectionKind { PlantFood, SameSpecies, Predator, Prey, Carcass, WaterSource }
public sealed record DetectedEntity(int Id, DetectionKind Kind);
public sealed record SpeciesStatistics(string Name,int Living,int Births,int Deaths,double AverageSatiety,long Spawned,AnimalBehaviorCounts? Behavior=null,double AverageHydration=0,int Thirsty=0);
public sealed record FoodStatistics(FoodType FoodType,int Available);
public sealed record HistorySample(long Tick,double SimulatedSeconds,int LivingAnimals,int Births,int Deaths,int StarvationDeaths,int OldAgeDeaths,
    IReadOnlyList<SpeciesStatistics> Species,IReadOnlyList<FoodStatistics> Food,bool PopulationLimitReached,long Spawned,
    int PredationDeaths=0,int CarcassCount=0,long SuccessfulAttacks=0,long FailedAttacks=0,int DehydrationDeaths=0,long CompletedDrinks=0,
    long AttackProbabilityFailures=0,long AttackEligibilityFailures=0,HumanResourceStatistics? Humans=null);
public sealed record SimulationEvent(long Tick,string Message);

public sealed class DelayedController(IController<WorldObservation,EcosystemActorContext> inner,double delaySeconds) : IController<WorldObservation,EcosystemActorContext>
{
    internal bool IsBuiltIn => inner is ForagingController;

    public async ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation,DecisionRequestInfo request,CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(delaySeconds),cancellationToken).ConfigureAwait(false);
        return await inner.DecideAsync(observation,request,cancellationToken).ConfigureAwait(false);
    }
}
