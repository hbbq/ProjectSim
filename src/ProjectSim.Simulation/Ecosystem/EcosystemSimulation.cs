using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.Ecosystem;

public sealed partial class EcosystemSimulation : ISimulation
{
    private static long nextGeneration;
    private readonly DeterministicRandom random;
    private readonly DeterministicRandom executionRandom;
    private readonly List<FoodSource> sources=[];
    private readonly List<FoodSource> carcasses=[];
    private readonly List<WaterSource> waterSources=[];
    private readonly List<Animal> animals=[];
    private readonly Dictionary<int,Animal> animalById=[];
    private readonly List<Spawner> spawners=[];
    private readonly List<DecisionAgent<WorldObservation,EcosystemActorContext>> agents=[];
    private readonly Dictionary<int,DecisionAgent<WorldObservation,EcosystemActorContext>> actorById=[];
    private readonly List<AnimalState> deadHistory=[];
    private readonly List<HistorySample> history=[];
    private readonly List<SimulationEvent> events=[];
    private readonly Dictionary<string,int> births=[];
    private readonly Dictionary<string,int> deaths=[];
    private readonly Dictionary<string,long> spawned=[];
    private readonly DecisionCoordinator<WorldObservation,EcosystemActorContext> decisions;
    private readonly IReadOnlyDictionary<string, AnimalBehaviorConfig> behaviorBySpecies;
    private int nextEntityId,starvationDeaths,oldAgeDeaths,predationDeaths,dehydrationDeaths;
    private long successfulAttacks,failedAttacks,attackProbabilityFailures,attackEligibilityFailures,completedDrinks;
    private double nextHistoryAt;
    private bool disposed;
    public long Generation { get; } = Interlocked.Increment(ref nextGeneration);
    public EcosystemConfig Config { get; }
    public SimulationClock Clock { get; }
    public WorldTime WorldTime => Config.DayNight.At(Clock.SimulatedSeconds);
    public WorldBounds Bounds { get; }
    public IReadOnlyList<FoodSource> Sources => sources.AsReadOnly();
    public IReadOnlyList<FoodSource> Carcasses => carcasses.AsReadOnly();
    public IReadOnlyList<WaterSource> WaterSources => waterSources.AsReadOnly();
    public IReadOnlyList<Animal> Animals => animals.AsReadOnly();
    public IReadOnlyList<AnimalState> HistoricAnimals => deadHistory.AsReadOnly();
    public IReadOnlyList<Spawner> Spawners => spawners.AsReadOnly();
    public IReadOnlyList<HistorySample> History => history.AsReadOnly();
    public IReadOnlyList<SimulationEvent> Events => events.AsReadOnly();
    public int LivingAnimals => animals.Count;
    public int DeadAnimals => starvationDeaths+oldAgeDeaths+predationDeaths+dehydrationDeaths;
    public int TotalBirths => births.Values.Sum();
    public long TotalSpawned => spawned.Values.Sum();
    public int TotalFood => VisibleSources().Sum(s=>s.Food);
    public bool PopulationLimitReached { get; private set; }
    public long PopulationLimitBlocks { get; private set; }
    public bool IsWaitingForDecisions => decisions.IsWaiting;
    public HistorySample Statistics => new(Clock.Tick,Clock.SimulatedSeconds,LivingAnimals,TotalBirths,DeadAnimals,starvationDeaths,oldAgeDeaths,
        Array.AsReadOnly(Config.Species.Select(s=> {
            var living=animals.Where(a=>a.Species.Name==s.Name).ToArray();
            var behavior = new AnimalBehaviorCounts(
                living.Count(a => a.Behavior.Kind == AnimalBehavior.Rest),
                living.Count(a => a.Behavior.Kind == AnimalBehavior.Wander),
                living.Count(a => a.Behavior.Kind == AnimalBehavior.Socialize),
                living.Count(a => a.Behavior.Kind == AnimalBehavior.Forage),
                living.Count(a => Eating(Actor(a.Id).Execution)),
                living.Count(a => a.Behavior.Kind == AnimalBehavior.SearchForFood),
                living.Count(a => a.Behavior.Kind == AnimalBehavior.Scavenge),
                living.Count(a => a.Behavior.Kind == AnimalBehavior.Hunt),
                living.Count(a => a.Behavior.Kind == AnimalBehavior.Flee),
                living.Count(a => a.Behavior.Kind is AnimalBehavior.SeekWater or AnimalBehavior.SearchForWater),
                living.Count(a => Actor(a.Id).Execution.Current is DrinkActivity { Status: ActivityStatus.Running }));
            return new SpeciesStatistics(s.Name,living.Length,births[s.Name],deaths[s.Name],living.Length==0?0:living.Average(a=>a.Satiety),spawned[s.Name],behavior,
                living.Length==0?0:living.Average(a=>a.Hydration),living.Count(a=>a.Hydration<s.Hydration.ThirstThreshold));
        }).ToArray()),
        Array.AsReadOnly(Enum.GetValues<FoodType>().Where(t => t.IsFood() && (t != FoodType.RootVegetable || Config.Agriculture is not null))
            .Select(t => new FoodStatistics(t, t == FoodType.RootVegetable ? farmPlots.Sum(plot => plot.AvailableFood) : VisibleSources().Where(s => s.FoodType == t).Sum(s => s.Food))).ToArray()),PopulationLimitReached,TotalSpawned,
        predationDeaths,VisibleCarcasses().Count(),successfulAttacks,failedAttacks,dehydrationDeaths,completedDrinks,
        attackProbabilityFailures,attackEligibilityFailures,HumanStatistics());

    public EcosystemSimulation(EcosystemConfig config,IReadOnlyList<Position>? animalPositions=null) : this(config,true,animalPositions) { }

    private EcosystemSimulation(EcosystemConfig config,bool initialize,IReadOnlyList<Position>? animalPositions=null)
    {
        config.Validate();
        Config=config with { Carcass=config.Carcass??new(),MaterialSources=config.MaterialSources.ToArray(),WaterSources=config.WaterSources.ToArray(),Burrows=config.Burrows.ToArray(),Sources=config.Sources.ToArray(),Species=config.Species.Select(DetachSpecies).ToArray(),Spawners=config.Spawners.Select(s => s.Detach()).ToArray(),Storages=config.Storages.Select(DetachStorage).ToArray(),Settlements=config.Settlements.Select(DetachSettlement).ToArray() };
        var foodDefinitions = Config.Sources.GroupBy(source => source.FoodType).ToDictionary(group => group.Key, group => group.First());
        if (Config.Agriculture is not null)
            foodDefinitions.Add(FoodType.RootVegetable, new()
            {
                FoodType = FoodType.RootVegetable, EnergyPerUnit = 40, HydrationPerUnit = 5, ConsumptionDurationSeconds = 1
            });
        storedFood = foodDefinitions;
        behaviorBySpecies = new System.Collections.ObjectModel.ReadOnlyDictionary<string, AnimalBehaviorConfig>(
            Config.Species.ToDictionary(s => s.Name, s => s.Behavior, StringComparer.Ordinal));
        Clock=new(config.TickSeconds); Bounds=new(config.Width,config.Height);
        random=new(config.Seed); executionRandom=new(unchecked(config.Seed^0x51F15EED));
        decisions=new(Generation,Log,Config.RequireAsynchronousDecisions);
        foreach(var species in Config.Species) { births[species.Name]=0; deaths[species.Name]=0; spawned[species.Name]=0; }
        if(!initialize) return;
        var initialCount=Config.Species.Sum(s=>s.InitialPopulation);
        if(animalPositions is not null&&(animalPositions.Count!=initialCount||animalPositions.Any(p=>!Bounds.Contains(p))))
            throw new ArgumentException("Animal positions must match configured population and lie within bounds.");
        foreach(var source in Config.Sources) sources.Add(new(++nextEntityId,source,random));
        foreach(var source in Config.WaterSources) waterSources.Add(new(checked(++nextEntityId),source));
        foreach (var configStorage in Config.Storages) storages.Add(CreateStorage(checked(++nextEntityId), configStorage));
        foreach (var settlement in Config.Settlements)
            settlements.Add(new(checked(++nextEntityId), settlement, SettlementStorageIds(settlement)));
        foreach (var source in Config.MaterialSources) materialSources.Add(new(checked(++nextEntityId), source, source.Capacity, source.ReplenishmentSeconds));
        var index=0;
        foreach(var species in Config.Species)
        {
            for(var i=0;i<species.InitialPopulation;i++)
            {
                AddAnimal(species,animalPositions?[index]??UniformPosition(),null); index++;
            }
        }
        foreach(var spawner in Config.Spawners) RegisterSpawner(new(checked(++nextEntityId),spawner));
        foreach (var feature in Config.Burrows)
        {
            var id = checked(++nextEntityId);
            burrows.Add(id, new(id, feature));
        }
        foreach(var animal in animals.Where(a=>!a.IsAlive).ToArray()) HandleDeath(animal);
        Log($"World initialized: {Config.Experiment}, seed {Config.Seed}, {Config.DecisionPolicy} decisions.");
        NotePopulationLimit();
        RecordHistory();
    }
    private Position UniformPosition() => new(random.NextDouble()*Bounds.Width,random.NextDouble()*Bounds.Height);
    private Animal AddAnimal(SpeciesDefinition species,Position position,double? satiety,AnimalOrigin origin=AnimalOrigin.Initial, int? homeSettlementId=null, int? parentId=null, int? spawnerId=null)
    {
        var animal=new Animal(checked(++nextEntityId),position,species,Config.IndividualVariation,random,satiety,
            origin==AnimalOrigin.NaturalBirth?species.Hydration.OffspringInitialHydration:null) { Origin=origin };
        if (species.Human is not null) animal.DisplayName = HumanNames.Select(Config.Seed, animal.Id);
        SetHome(animal, homeSettlementId);
        RegisterAnimal(animal);
        StartIndividual(animal, parentId, spawnerId);
        return animal;
    }
    private void RegisterAnimal(Animal animal)
    {
        animals.Add(animal); animalById.Add(animal.Id,animal);
        IController<WorldObservation,EcosystemActorContext> controller=new ForagingController();
        if(Config.DemoDecisionDelaySeconds>0) controller=new DelayedController(controller,Config.DemoDecisionDelaySeconds);
        RegisterActor(animal,controller,Config.DecisionSettings(animal.Species),"Animal");
    }
    private void RegisterSpawner(Spawner spawner)
    {
        spawners.Add(spawner);
        var config=spawner.Config;
        RegisterActor(spawner,new SpawnerController(config.Species,config.MinimumPopulation),
            new(Config.DecisionPolicy,config.DecisionIntervalSeconds,Config.DecisionLatencySeconds,Config.DecisionTimeoutWallSeconds),"Spawner");
    }
    private void RegisterActor(Entity actor,IController<WorldObservation,EcosystemActorContext> controller,DecisionSettings settings,string kind)
    {
        Config.ValidateActorSettings(settings);
        var context=new EcosystemActorContext(this,actor);
        var execution=new PlanExecutor<EcosystemActorContext>(context,()=>context.IsEligible,message=> { Log($"{kind} {actor.Id}: {message}"); RecordActorDiagnostic(actor.Id, message); });
        var agent=new DecisionAgent<WorldObservation,EcosystemActorContext>(actor.Id,execution,controller,settings,()=>context.IsEligible,
            actor is Animal animal ? decision => ApplyAnimalDecision(animal, execution, decision) : null);
        agents.Add(agent); actorById.Add(actor.Id,agent);
    }
    public DecisionAgent<WorldObservation,EcosystemActorContext> Actor(int id) => actorById.TryGetValue(id,out var actor)?actor:throw new ArgumentException($"No active actor {id}.");
    internal bool IsActive(Animal animal) => animalById.TryGetValue(animal.Id,out var active)&&ReferenceEquals(active,animal);
    internal bool IsActive(Spawner spawner) => spawners.Contains(spawner);
    public void SetController(int actorId,IController<WorldObservation,EcosystemActorContext> controller,DecisionSettings? settings=null)
    {
        var actor=Actor(actorId); Config.ValidateActorSettings(settings??actor.Settings); decisions.Cancel(actor);
        actor.Controller=controller??throw new ArgumentNullException(nameof(controller)); actor.Settings=settings??actor.Settings;
        actor.Execution.Reconsider=true; actor.NextDecisionAt=Clock.SimulatedSeconds;
    }
    public void AssignPlan(int actorId,params ActivityRequest<EcosystemActorContext>[] plan)
    {
        var actor=Actor(actorId);
        if (!actor.Execution.CanInterrupt) return;
        decisions.Cancel(actor); actor.Execution.Replace(plan);
        if (animalById.TryGetValue(actorId, out var animal))
        {
            animal.MemoryDestination = null;
            var move = plan.OfType<MoveToRequest>().FirstOrDefault(request => request.SourceId is not null);
            var drink = plan.OfType<DrinkRequest>().FirstOrDefault();
            var waterId = drink?.SourceId ?? (move?.SourceId is int target && FindWater(target) is not null ? target : (int?)null);
            animal.Behavior = waterId is int water
                ? AnimalBehaviorState.None with { Kind = AnimalBehavior.SeekWater, Destination = move?.Destination, TargetId = water }
                : move is not null || plan.Any(request => request is ConsumeFoodRequest)
                ? AnimalBehaviorState.None with { Kind = AnimalBehavior.Forage, Destination = move?.Destination }
                : AnimalBehaviorState.None;
        }
        actor.Execution.Reconsider=false; actor.NextDecisionAt=Clock.SimulatedSeconds+actor.Settings.IntervalSeconds;
    }
    public void AbortPlan(int actorId,string reason="Experiment interruption")
    {
        var actor=Actor(actorId);
        if (!actor.Execution.CanInterrupt) return;
        decisions.Cancel(actor); actor.Execution.Abort(reason); actor.Execution.Reconsider=true;
        if (animalById.TryGetValue(actorId, out var animal)) animal.Behavior = AnimalBehaviorState.None;
        RemoveSpentCarcasses();
    }
    public void RemoveAnimal(int actorId)
    {
        if(!animalById.TryGetValue(actorId,out var animal)) throw new ArgumentException($"No active animal {actorId}.");
        var actor=Actor(actorId); decisions.Cancel(actor); actor.Execution.ForceAbort("Actor removed");
        ReleaseBurrow(animal);
        LeaveShelter(animal);
        DropInventory(animal);
        agents.Remove(actor); actorById.Remove(actorId); animals.Remove(animal); animalById.Remove(actorId);
        individuals.Remove(actorId); nextDiagnosticAt.Remove(actorId);
        RemoveSpentCarcasses();
    }
    private AnimalState AnimalSnapshot(Animal a, IReadOnlyList<DetectedEntity>? detected = null)
    {
        var agent=Actor(a.Id); var activity=agent.Execution.Current; var request=agent.LastRequest;
        var behavior = a.Behavior;
        var designated = DesignatedStorage(a);
        var home = HomeOf(a);
        var distanceFromHome = home?.Position.DistanceTo(a.Position);
        var atHome = home is not null && home.Contains(a.Position);
        var awaySeconds = home is null ? (double?)null : a.AwayFromHomeSince is double since
            ? Clock.SimulatedSeconds - since : 0;
        var behaviorDestination = behavior.Kind == AnimalBehavior.Forage
            ? (activity is MoveToActivity { Status: ActivityStatus.Running } move ? move.Destination as Position? : null)
            : behavior.Destination;
        var current=activity is null?null:new ActivityState(activity.Name,activity.Status.ToString(),activity.ElapsedSeconds,activity.DurationSeconds,activity.Progress,activity.TargetId,activity.Destination is Position destination?destination:null,activity.Reason,
            activity is MoveToActivity { Status: ActivityStatus.Running } moving ? moving.Mode : null,
            activity is MoveToActivity { Status: ActivityStatus.Running } activeMove ? a.EffectiveMovementSpeed(activeMove.Mode) : null);
        return new(a.Id,a.Species.Name,a.Position.X,a.Position.Y,a.Satiety,a.MaxSatiety,a.IsAlive,a.AgeSeconds,a.MaximumLifespanSeconds,a.Speed,a.BasalEnergyPerSecond,a.Species.MovementEnergyPerMeter,
            a.Species.HungerThreshold,Array.AsReadOnly(a.Species.CompatibleFoodTypes.ToArray()),a.ReproductionEligible,a.ReproductionCooldownRemaining,a.DeathCause,
            !a.IsAlive?"Dead":agent.Execution.HasPlan?(activity?.Name??"Plan pending"):"Idle",agent.Execution.HasPlan?activity?.TargetId:null,current,
            agent.Execution.Status.ToString(),agent.Execution.HasPlan,Array.AsReadOnly(agent.Execution.Remaining.ToArray()),agent.DecisionPending,agent.ResultReady,agent.Settings.Policy,
            request?.RequestId,request?.RequestedAt,request?.ApplyAt,agent.LastAppliedAt,agent.ComputationMilliseconds,agent.RequestsIssued,agent.ResultsApplied,agent.LastDecisionError,a.Origin,
            behavior.Kind, behavior.ExpiresAt is double expires ? Math.Max(0, expires - Clock.SimulatedSeconds) : null,
            behaviorDestination, behavior.SocialNeighbors, behavior.SocialCenter, behavior.ExpiresAt,
            a.Hydration, a.Species.Hydration, a.Species.Perception, detected, behavior.TargetId,
            behavior.FleeUntil, behavior.LastThreatPosition, behavior.WanderLegsRemaining, behavior.SearchHeadingRadians,
            a.Inventory?.Observe(), a.Species.Human, designated?.Id, designated?.Position,
            a.HomeSettlementId, home?.ObserveHome(), distanceFromHome, awaySeconds, atHome, a.DisplayName, a.ShelterId, Endurance: a.Endurance, MaxEndurance: a.Species.Endurance.Maximum, Exhausted: a.Exhausted)
        {
            BurrowId = a.BurrowId, BurrowEntryAt = a.BurrowEntryAt, BurrowReentryAt = a.BurrowReentryAt
        };
    }
    public WorldObservation Observe() => Observe(inspectAnimals: true);
    public WorldObservation ObserveLiving() => Observe(inspectAnimals: false);

    public IReadOnlyList<SpawnerState> ObserveSpawners() => Array.AsReadOnly(spawners.Select(spawner=>
    {
        var config=spawner.Config; var agent=Actor(spawner.Id);
        return new SpawnerState(spawner.Id,config.Species,spawner.Position.X,spawner.Position.Y,config.SpawnRadius,config.MinimumPopulation,
            config.DecisionIntervalSeconds,config.Enabled,LivingPopulation(config.Species),spawner.TotalSpawned,agent.NextDecisionAt,
            agent.DecisionPending,!config.Enabled?"Disabled":agent.Execution.HasPlan?(agent.Execution.Current?.Name??"Plan pending"):"Idle", ConfiguredHome(config)?.Id,
            config.CooldownSeconds, spawner.NextSpawnAt, spawner.CooldownRestrictions, spawner.PredatorDeferrals);
    }).ToArray());

    private int LivingPopulation(string species) => animals.Count(animal=>animal.IsAlive&&animal.Species.Name==species);

    internal string? TrySpawnAnimal(Spawner spawner)
    {
        var config=spawner.Config;
        if(LivingPopulation(config.Species)>=config.MinimumPopulation) return "Population minimum met";
        if(LivingAnimals>=Config.PopulationLimit)
        {
            PopulationLimitBlocks++;
            return "Population safety limit reached";
        }
        if (Clock.SimulatedSeconds < spawner.NextSpawnAt)
        {
            spawner.CooldownRestrictions++;
            return "Spawn cooldown active";
        }
        var species=Config.Species.Single(s=>s.Name==config.Species);
        if (SafeSpawnPosition(config) is not { } position)
        {
            spawner.PredatorDeferrals++;
            RecoveryMilestone("FirstPredatorDeferral", spawner.Id);
            return "Predators near sampled spawn positions";
        }
        var animal=AddAnimal(species,position,null,AnimalOrigin.Spawned,ConfiguredHome(config)?.Id, spawnerId: spawner.Id);
        spawner.TotalSpawned++; spawned[species.Name]++;
        spawner.NextSpawnAt = Clock.SimulatedSeconds + config.CooldownSeconds;
        Log($"Spawn: {species.Name} animal {animal.Id}, spawner {spawner.Id}.");
        NotePopulationLimit();
        return null;
    }

    private Position? SafeSpawnPosition(SpawnerConfig config)
    {
        var count = config.Regions.Count;
        var start = count == 0 ? 0 : (int)(random.NextDouble() * count);
        // Try every region before deferring. Never pass placement information to controllers.
        for (var i = 0; i < Math.Max(1, count); i++)
        {
            var center = count == 0 ? config.Position : config.Regions[(start + i) % count];
            var point = SpawnPosition(center, config.SpawnRadius);
            if (config.PredatorClearance == 0 || !animals.Any(a => a.IsAlive &&
                a.Species.Predator?.PreySpecies.Contains(config.Species) == true &&
                a.Position.DistanceTo(point) < config.PredatorClearance)) return point;
        }
        return null;
    }

    private Position SpawnPosition(Position center,double radius)
    {
        if(radius==0) return center;
        var lower=Bounds.Clamp(new(center.X-radius,center.Y-radius));
        var upper=Bounds.Clamp(new(center.X+radius,center.Y+radius));
        // Uniform sampling in the bounded rectangle, rejecting points outside the radius.
        Position candidate;
        do candidate=new(lower.X+(upper.X-lower.X)*random.NextDouble(),lower.Y+(upper.Y-lower.Y)*random.NextDouble());
        while(center.DistanceTo(candidate)>radius);
        return candidate;
    }

    private WorldObservation Observe(bool inspectAnimals) => new(
        Array.AsReadOnly(VisibleSources().Select(SourceSnapshot).ToArray()),
        Array.AsReadOnly(inspectAnimals
            ? animals.Select(InspectAnimal).OrderBy(a=>a.Id).ToArray()
            : animals.Select(a => AnimalSnapshot(a)).ToArray()),Config.WaitDurationSeconds,behaviorBySpecies,Bounds,Config.Seed,
            Array.AsReadOnly(waterSources.Select(WaterSnapshot).ToArray()), Containers: ObserveContainers(), WorldTime: WorldTime, Builders: ObserveBuilders(), Agriculture: ObserveAgriculture())
        { Burrows = ObserveBurrows() };

    public bool TryStep()
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        WorldObservation? spawnerObservation = null;
        decisions.PrepareBoundary(agents, id => animalById.TryGetValue(id, out var animal)
            ? ObserveForDecision(animal.Id)
            : spawnerObservation ??= Observe(inspectAnimals: false), Clock.SimulatedSeconds, Clock.TickSeconds);
        if(!decisions.ApplyBoundary(agents,Clock.SimulatedSeconds)) return false;
        // Draw only after a boundary is ready, so wall-clock waiting cannot change the permutation.
        var order=agents.ToArray();
        if(Config.Experiment==ExperimentKind.PopulationDynamics)
            for(var i=order.Length-1;i>0;i--) { var j=executionRandom.NextInclusive(0,i); (order[i],order[j])=(order[j],order[i]); }
        foreach(var actor in order) actor.Execution.StartReady();
        Clock.Advance();
        foreach(var source in sources) source.Advance(Clock.SimulatedSeconds,random);
        foreach(var source in materialSources) source.Advance(Clock.SimulatedSeconds);
        AdvanceFarms();
        var parents=new List<Animal>();
        foreach(var actor in order)
        {
            if (!actorById.ContainsKey(actor.ActorId)) continue;
            if(!animalById.TryGetValue(actor.ActorId,out var animal))
            {
                actor.Execution.Tick(Clock.TickSeconds);
                // A spawner checks on its configured cadence even when an activity just finished or failed.
                actor.Execution.Reconsider=false;
                continue;
            }
            if (animal.ShelterId is not null && actor.Execution.Current is { Status: ActivityStatus.Running } current &&
                current is not RestInShelterActivity) LeaveShelter(animal);
            var shelterMultiplier = animal.ShelterId is not null ? ShelterMetabolismMultiplier(animal) : 1;
            AccumulateIndividualInterval(animal, Clock.SimulatedSeconds - Clock.TickSeconds, Clock.TickSeconds, shelterMultiplier);
            if (animal.ShelterId is not null) RecordShelterInterval(animal, Clock.TickSeconds, shelterMultiplier < 1);
            CountBurrowOccupancy(animal, Clock.TickSeconds);
            animal.AdvanceMetabolism(Clock.TickSeconds, shelterMultiplier);
            if(animal.IsAlive)
            {
                AccumulateActivityTime(animal, actor.Execution.Current, Clock.TickSeconds);
                animal.MovementEnduranceInterval = null;
                var activity = actor.Execution.Current;
                var wasExhausted = animal.Exhausted;
                actor.Execution.Tick(Clock.TickSeconds);
                var canRecover = activity is not (BuildActivity or SowCropActivity or HarvestCropActivity or GatherMaterialActivity or AttackActivity);
                AccumulateEnduranceInterval(animal, Clock.SimulatedSeconds - Clock.TickSeconds, Clock.TickSeconds, canRecover);
                if (!wasExhausted && animal.Exhausted) RecoveryMilestone("FirstExhaustion", animal.Id, animal.Id);
            }
            if(!animal.IsAlive) HandleDeath(animal);
            else
            {
                UpdateHomePresence(animal);
                RevalidateMemoryDestination(animal, actor.Execution);
                UpdateBehaviorAfterActivity(animal, actor.Execution);
                SampleIndividual(animal);
                if(animal.BurrowId is null && animal.ReproductionEligible) parents.Add(animal);
            }
        }
        // Births are committed after every pre-existing actor's update. Newborns first execute next tick.
        foreach(var parent in parents)
        {
            if (!parent.IsAlive) continue;
            if(LivingAnimals>=Config.PopulationLimit)
            {
                PopulationLimitBlocks++; continue;
            }
            parent.PayReproduction();
            var angle=random.NextDouble()*2*Math.PI; var distance=random.NextDouble();
            var position=Bounds.Clamp(new(parent.Position.X+Math.Cos(angle)*distance,parent.Position.Y+Math.Sin(angle)*distance));
            var offspring=AddAnimal(parent.Species,position,parent.Species.OffspringInitialSatiety,AnimalOrigin.NaturalBirth,parent.HomeSettlementId, parentId: parent.Id);
            births[parent.Species.Name]++;
            Log($"Birth: {parent.Species.Name} animal {offspring.Id}, parent {parent.Id}.");
            if(!parent.IsAlive) HandleDeath(parent);
            NotePopulationLimit();
        }
        RemoveSpentCarcasses();
        if(Clock.SimulatedSeconds+1e-9>=nextHistoryAt) RecordHistory();
        return true;
    }
    public async ValueTask StepAsync(CancellationToken cancellationToken=default)
    {
        while(!TryStep()) await decisions.WaitForRequiredAsync(agents,Clock.SimulatedSeconds,cancellationToken).ConfigureAwait(false);
    }
    private void HandleDeath(Animal animal, int? attackerId = null)
    {
        var finalActivity = Actor(animal.Id).Execution.Current;
        var finalIntention = animal.Behavior.Kind;
        var finalActivityName = finalActivity?.Name;
        var finalActivityStatus = finalActivity?.Status.ToString();
        var finalActivityReason = finalActivity?.Reason;
        var actor=Actor(animal.Id); actor.Execution.ForceAbort($"Actor died of {animal.DeathCause}"); decisions.Cancel(actor);
        deaths[animal.Species.Name]++;
        switch (animal.DeathCause)
        {
            case DeathCause.Starvation: starvationDeaths++; break;
            case DeathCause.OldAge: oldAgeDeaths++; break;
            case DeathCause.Predation: predationDeaths++; break;
            case DeathCause.Dehydration: dehydrationDeaths++; break;
        }
        ReleaseBurrow(animal);
        AddCarcass(animal);
        RecordIndividualDeath(animal, new(Clock.SimulatedSeconds, animal.AgeSeconds, animal.DeathCause!.Value,
            animal.Position, animal.Satiety, animal.Hydration, finalIntention, finalActivityName, attackerId,
            carcasses.LastOrDefault(carcass => carcass.AnimalId == animal.Id)?.Id, animal.HomeSettlementId, finalActivityStatus, finalActivityReason, animal.MaxSatiety,
            animal.Species.Hydration.MaxHydration, animal.Species.HungerThreshold, animal.Species.Hydration.ThirstThreshold));
        LeaveShelter(animal);
        DropInventory(animal);
        animal.Behavior = AnimalBehaviorState.None;
        deadHistory.Add(AnimalSnapshot(animal)); if(deadHistory.Count>1000) deadHistory.RemoveAt(0);
        Log($"Animal {animal.Id} ({animal.Species.Name}) died of {animal.DeathCause} at age {animal.AgeSeconds:F1}s.");
        agents.Remove(actor); actorById.Remove(animal.Id); animals.Remove(animal); animalById.Remove(animal.Id);
    }
    internal WaterSource? FindWater(int id) => waterSources.Find(source=>source.Id==id);
    private static WaterSourceState WaterSnapshot(WaterSource source) => new(source.Id,source.Position.X,source.Position.Y,
        source.Config.InteractionRange,source.Config.HydrationPerDrink,source.Config.DrinkingDurationSeconds,source.SettlementId);
    internal void RecordDrink() => completedDrinks++;
    private void Log(string message)
    {
        events.Add(new(Clock.Tick,message)); if(events.Count>200) events.RemoveAt(0);
    }
    private void NotePopulationLimit()
    {
        if(PopulationLimitReached || LivingAnimals<Config.PopulationLimit) return;
        PopulationLimitReached=true;
        Log($"Artificial population safety limit {Config.PopulationLimit} reached; births and spawns are blocked while full.");
    }
    private void RecordHistory()
    {
        history.Add(Statistics); if(history.Count>Config.HistoryCapacity) history.RemoveAt(0);
        nextHistoryAt=Clock.SimulatedSeconds+Config.HistoryIntervalSeconds;
    }
    public void Dispose()
    {
        if(disposed) return; disposed=true;
        foreach(var actor in agents) { decisions.Cancel(actor); actor.Execution.ForceAbort("World reset or disposed"); }
        decisions.Dispose();
    }
}
