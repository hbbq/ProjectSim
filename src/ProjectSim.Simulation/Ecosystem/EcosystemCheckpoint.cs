using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record EcosystemCheckpoint(
    EcosystemConfig Config, long Tick, double SimulatedSeconds, int LastAllocatedEntityId,
    ulong WorldRandomState, ulong ExecutionRandomState, double NextHistoryAt,
    FoodSourceCheckpoint[] Sources, AnimalCheckpoint[] Animals, SpawnerCheckpoint[] Spawners,
    Dictionary<string, int> NaturalBirths, Dictionary<string, long> Spawned, Dictionary<string, int> Deaths,
    int StarvationDeaths, int OldAgeDeaths, bool PopulationLimitReached, long PopulationLimitBlocks,
    HistorySample[] History, SimulationEvent[] Events, CarcassCheckpoint[]? Carcasses = null,
    int PredationDeaths = 0, long SuccessfulAttacks = 0, long FailedAttacks = 0,
    WaterSourceCheckpoint[]? WaterSources = null, int DehydrationDeaths = 0, long CompletedDrinks = 0,
    long AttackProbabilityFailures = 0, long AttackEligibilityFailures = 0,
    InventoryContainerCheckpoint[]? Storages = null, ResourceActivityTotals? ResourceTotals = null,
    SettlementCheckpoint[]? Settlements = null, ObservabilityCheckpoint? Observability = null, BuilderCheckpoint? Builders = null,
    FarmPlotCheckpoint[]? Agriculture = null)
{
    public BurrowCheckpoint[]? Burrows { get; init; }
}

public sealed record WaterSourceCheckpoint(int Id);
public sealed record SettlementCheckpoint(int Id, int[] AssociatedEntityIds);
public sealed record FoodSourceCheckpoint(int Id, int AvailableFood, double NextProductionAt);
public sealed record CarcassCheckpoint(int Id, Position Position, int AvailableFood, double ExpiresAt,
    int? Capacity = null, int? AnimalId = null, string? Species = null, DeathCause? DeathCause = null);

public sealed record AnimalCheckpoint(
    int Id, string Species, AnimalOrigin Origin, Position Position, double Satiety, double AgeSeconds,
    double Speed, double BasalEnergyPerSecond, double MaximumLifespanSeconds, double NextReproductionAgeSeconds,
    ActorCheckpoint Actor, AnimalBehaviorState? Behavior = null, double Hydration = 100, InventoryCheckpoint? Inventory = null,
    int? HomeSettlementId = null, double? AwayFromHomeSince = null, IndividualHistory? Individual = null,
    string? DisplayName = null, int? ShelterId = null,
    double? Endurance = null, bool Exhausted = false,
    SpatialMemoryRecord[]? SpatialMemory = null, SpatialMemoryRecord? MemoryDestination = null)
{
    public int? BurrowId { get; init; }
    public double? BurrowEntryAt { get; init; }
    public double BurrowReentryAt { get; init; }
    public int[]? KnownBurrowIds { get; init; }
}

public sealed record SpawnerCheckpoint(int Id, long TotalSpawned, ActorCheckpoint Actor,
    double NextSpawnAt = 0, long CooldownRestrictions = 0, long PredatorDeferrals = 0);

public sealed record ActorCheckpoint(
    DecisionSettings Settings, double NextDecisionAt, long RequestsIssued, long ResultsApplied,
    DecisionRequestCheckpoint? LastRequest, double? LastAppliedAt, double? LastComputationMilliseconds,
    string? LastDecisionError, bool ReissueDecision, PlanCheckpoint Plan);

public sealed record DecisionRequestCheckpoint(long Id, double RequestedAt, double? ApplyAt, DecisionTimingPolicy Policy);
public sealed record PlanCheckpoint(
    PlanStatus Status, bool Reconsider, ActivityCheckpoint? Current, ActivityRequestCheckpoint[] Remaining);

public sealed record ActivityCheckpoint(
    ActivityRequestCheckpoint Request, ActivityStatus Status, double ElapsedSeconds, string? Reason,
    MovementCheckpoint? Movement, bool HoldsFoodReservation, bool HoldsResourceReservation = false, double? MaterialGatherDurationSeconds = null, int? CommittedCropYield = null);

public sealed record MovementCheckpoint(double InitialDistance, double RemainingDistance, Position? TrackedDestination = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(MoveToCheckpoint), "moveTo")]
[JsonDerivedType(typeof(ConsumeFoodCheckpoint), "consumeFood")]
[JsonDerivedType(typeof(WaitCheckpoint), "wait")]
[JsonDerivedType(typeof(SpawnAnimalCheckpoint), "spawnAnimal")]
[JsonDerivedType(typeof(AttackCheckpoint), "attack")]
[JsonDerivedType(typeof(DrinkCheckpoint), "drink")]
[JsonDerivedType(typeof(GatherCheckpoint), "gather")]
[JsonDerivedType(typeof(ConsumeFromInventoryCheckpoint), "consumeFromInventory")]
[JsonDerivedType(typeof(DepositCheckpoint), "deposit")]
[JsonDerivedType(typeof(WithdrawCheckpoint), "withdraw")]
[JsonDerivedType(typeof(GatherMaterialCheckpoint), "gatherMaterial")]
[JsonDerivedType(typeof(CraftCheckpoint), "craft")]
[JsonDerivedType(typeof(StartConstructionCheckpoint), "startConstruction")]
[JsonDerivedType(typeof(DeliverMaterialCheckpoint), "deliverMaterial")]
[JsonDerivedType(typeof(BuildCheckpoint), "build")]
[JsonDerivedType(typeof(EnterBurrowCheckpoint), "enterBurrow")]
[JsonDerivedType(typeof(LeaveBurrowCheckpoint), "leaveBurrow")]
[JsonDerivedType(typeof(EnterShelterCheckpoint), "enterShelter")]
[JsonDerivedType(typeof(RestInShelterCheckpoint), "restInShelter")]
[JsonDerivedType(typeof(LeaveShelterCheckpoint), "leaveShelter")]
[JsonDerivedType(typeof(SowCropCheckpoint), "sowCrop")]
[JsonDerivedType(typeof(HarvestCropCheckpoint), "harvestCrop")]
public abstract record ActivityRequestCheckpoint;

public sealed record MoveToCheckpoint(Position Destination, MovementMode Mode, double Range, int? SourceId, int? PreyId = null) : ActivityRequestCheckpoint;
public sealed record AttackCheckpoint(int PreyId) : ActivityRequestCheckpoint;
public sealed record DrinkCheckpoint(int SourceId) : ActivityRequestCheckpoint;
public sealed record ConsumeFoodCheckpoint(int SourceId) : ActivityRequestCheckpoint;
public sealed record GatherCheckpoint(int SourceId) : ActivityRequestCheckpoint;
public sealed record ConsumeFromInventoryCheckpoint(FoodType FoodType) : ActivityRequestCheckpoint;
public sealed record DepositCheckpoint(int TargetId, FoodType FoodType, int Quantity) : ActivityRequestCheckpoint;
public sealed record WithdrawCheckpoint(int TargetId, FoodType FoodType, int Quantity) : ActivityRequestCheckpoint;
public sealed record WaitCheckpoint(double DurationSeconds, string Name) : ActivityRequestCheckpoint;
public sealed record SpawnAnimalCheckpoint : ActivityRequestCheckpoint;
public sealed record GatherMaterialCheckpoint(int SourceId) : ActivityRequestCheckpoint;
public sealed record CraftCheckpoint(RecipeKind Recipe) : ActivityRequestCheckpoint;
public sealed record StartConstructionCheckpoint(int SettlementId, BuildingKind Result = BuildingKind.Shelter) : ActivityRequestCheckpoint;
public sealed record DeliverMaterialCheckpoint(int ProjectId, FoodType Resource, int Quantity) : ActivityRequestCheckpoint;
public sealed record BuildCheckpoint(int ProjectId, double WorkSeconds) : ActivityRequestCheckpoint;
public sealed record EnterBurrowCheckpoint(int BurrowId) : ActivityRequestCheckpoint;
public sealed record LeaveBurrowCheckpoint : ActivityRequestCheckpoint;
public sealed record EnterShelterCheckpoint(int ShelterId) : ActivityRequestCheckpoint;
public sealed record RestInShelterCheckpoint(int ShelterId, double RestSeconds) : ActivityRequestCheckpoint;
public sealed record LeaveShelterCheckpoint : ActivityRequestCheckpoint;
public sealed record SowCropCheckpoint(int PlotId) : ActivityRequestCheckpoint;
public sealed record HarvestCropCheckpoint(int PlotId, FoodType Resource) : ActivityRequestCheckpoint;

public sealed partial class EcosystemSimulation
{
    // Call while holding the same execution lock used to advance or administer the simulation.
    public EcosystemCheckpoint CaptureCheckpoint()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var config = Config with
        {
            Sources = Config.Sources.ToArray(),
            Species = Config.Species.Select(DetachSpecies).ToArray(),
            Burrows = Config.Burrows.ToArray(),
            Spawners = Config.Spawners.Select(s => s.Detach()).ToArray(),
            WaterSources = Config.WaterSources.ToArray(),
            Storages = Config.Storages.Select(DetachStorage).ToArray(),
            Settlements = Config.Settlements.Select(DetachSettlement).ToArray(),
            MaterialSources = Config.MaterialSources.ToArray()
        };
        return new(config, Clock.Tick, Clock.SimulatedSeconds, nextEntityId, random.State, executionRandom.State, nextHistoryAt,
            sources.Select(s => new FoodSourceCheckpoint(s.Id, s.Food, s.NextProductionAt)).ToArray(),
            animals.Select(a => new AnimalCheckpoint(a.Id, a.Species.Name, a.Origin, a.Position, a.Satiety, a.AgeSeconds,
                a.Speed, a.BasalEnergyPerSecond, a.MaximumLifespanSeconds, a.NextReproductionAgeSeconds, CaptureActor(Actor(a.Id)), a.Behavior, a.Hydration, a.Inventory?.Capture(),
                a.HomeSettlementId, a.AwayFromHomeSince, InspectIndividual(a.Id), a.DisplayName, a.ShelterId,
                a.Endurance, a.Exhausted,
                a.SpatialMemory?.Values.OrderBy(record => record.EntityId).ThenBy(record => record.Resource).ToArray(),
                a.MemoryDestination)
                {
                    BurrowId = a.BurrowId, BurrowEntryAt = a.BurrowEntryAt, BurrowReentryAt = a.BurrowReentryAt,
                    KnownBurrowIds = a.KnownBurrowIds.ToArray()
                }).ToArray(),
            spawners.Select(s => new SpawnerCheckpoint(s.Id, s.TotalSpawned, CaptureActor(Actor(s.Id)),
                s.NextSpawnAt, s.CooldownRestrictions, s.PredatorDeferrals)).ToArray(),
            new(births), new(spawned), new(deaths), starvationDeaths, oldAgeDeaths, PopulationLimitReached, PopulationLimitBlocks,
            history.ToArray(), events.ToArray(),
            carcasses.Select(c => new CarcassCheckpoint(c.Id, c.Position, c.Food, c.ExpiresAt!.Value, c.Capacity, c.AnimalId, c.Species, c.DeathCause)).ToArray(),
            predationDeaths, successfulAttacks, failedAttacks,
            waterSources.Where(w => w.SettlementId is null).Select(w => new WaterSourceCheckpoint(w.Id)).ToArray(), dehydrationDeaths, completedDrinks,
            attackProbabilityFailures, attackEligibilityFailures,
            storages.Select(container => new InventoryContainerCheckpoint(container.Id, container.Inventory.Capture()))
                .Concat(droppedResources.Select(container => new InventoryContainerCheckpoint(container.Id,
                    container.Inventory.Capture(), container.Position, container.Inventory.Capacity))).ToArray(), ResourceTotals,
            settlements.Select(settlement => new SettlementCheckpoint(settlement.Id, settlement.AssociatedEntityIds.ToArray())).ToArray(),
            new(ObservabilityTotals, lifecycleRecords.Select(record => record with { Individual = DetachIndividual(record.Individual) }).ToArray(),
                builderEvents.ToArray(), Config.Agriculture is null ? null : agricultureEvents.ToArray(),
                recoveryFirsts.Order(StringComparer.Ordinal).ToArray(), recoveryEvents.ToArray()), CaptureBuilders(), CaptureFarms())
        {
            Burrows = burrows.Values.Select(burrow => new BurrowCheckpoint(burrow.Id, burrow.Totals)).ToArray()
        };
    }

    private static ActorCheckpoint CaptureActor(DecisionAgent<WorldObservation, EcosystemActorContext> agent)
    {
        if (agent.Controller is not (ForagingController or SpawnerController or DelayedController { IsBuiltIn: true }))
            throw new InvalidOperationException($"Actor {agent.ActorId} has a controller that cannot be saved.");
        var execution = agent.Execution;
        var lastRequest = agent.LastRequest;
        ActivityCheckpoint? current = execution.Current is { } activity ? new(
            CaptureRequest(execution.CurrentRequest!), activity.Status, activity.ElapsedSeconds, activity.Reason,
            (activity as MoveToActivity)?.CaptureMovement(), activity is ConsumeFoodActivity { HasReservation: true }
                or GatherActivity { HasReservation: true } or ConsumeFromInventoryActivity { HasReservation: true },
            activity is GatherMaterialActivity { HasReservation: true } or CraftActivity { HasReservation: true }
                or SowCropActivity { HasReservation: true } or HarvestCropActivity { HasReservation: true },
            (activity as GatherMaterialActivity)?.DurationSeconds,
            activity is SowCropActivity { HasReservation: true } sow ? sow.CommittedFoodYield : null) : null;
        return new(agent.Settings, agent.NextDecisionAt, agent.RequestsIssued, agent.ResultsApplied,
            lastRequest is null ? null : new(lastRequest.RequestId, lastRequest.RequestedAt, lastRequest.ApplyAt, lastRequest.Policy),
            agent.LastAppliedAt, agent.LastComputationMilliseconds, agent.LastDecisionError, agent.DecisionPending,
            new(execution.Status, execution.Reconsider, current, execution.CaptureRemainingRequests().Select(CaptureRequest).ToArray()));
    }

    private static ActivityRequestCheckpoint CaptureRequest(ActivityRequest<EcosystemActorContext> request) => request switch
    {
        MoveToRequest move => new MoveToCheckpoint(move.Destination, move.Mode, move.Range, move.SourceId, move.PreyId),
        AttackRequest attack => new AttackCheckpoint(attack.PreyId),
        ConsumeFoodRequest meal => new ConsumeFoodCheckpoint(meal.SourceId),
        DrinkRequest drink => new DrinkCheckpoint(drink.SourceId),
        GatherRequest gather => new GatherCheckpoint(gather.SourceId),
        ConsumeFromInventoryRequest consume => new ConsumeFromInventoryCheckpoint(consume.FoodType),
        DepositRequest deposit => new DepositCheckpoint(deposit.TargetId, deposit.FoodType, deposit.Quantity),
        WithdrawRequest withdraw => new WithdrawCheckpoint(withdraw.TargetId, withdraw.FoodType, withdraw.Quantity),
        WaitRequest wait => new WaitCheckpoint(wait.DurationSeconds, wait.Name),
        GatherMaterialRequest gather => new GatherMaterialCheckpoint(gather.SourceId),
        CraftRequest craft => new CraftCheckpoint(craft.Recipe),
        StartConstructionRequest start => new StartConstructionCheckpoint(start.SettlementId, start.Result),
        SowCropRequest sow => new SowCropCheckpoint(sow.PlotId),
        HarvestCropRequest harvest => new HarvestCropCheckpoint(harvest.PlotId, harvest.Resource),
        DeliverMaterialRequest deliver => new DeliverMaterialCheckpoint(deliver.ProjectId, deliver.Resource, deliver.Quantity),
        BuildRequest build => new BuildCheckpoint(build.ProjectId, build.WorkSeconds),
        EnterBurrowRequest enter => new EnterBurrowCheckpoint(enter.BurrowId),
        LeaveBurrowRequest => new LeaveBurrowCheckpoint(),
        EnterShelterRequest enter => new EnterShelterCheckpoint(enter.ShelterId),
        RestInShelterRequest rest => new RestInShelterCheckpoint(rest.ShelterId, rest.RestSeconds),
        LeaveShelterRequest => new LeaveShelterCheckpoint(),
        SpawnAnimalRequest => new SpawnAnimalCheckpoint(),
        _ => throw new InvalidOperationException($"Activity {request.Label} cannot be saved.")
    };

    public static EcosystemSimulation RestoreCheckpoint(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        Require(checkpoint.Config is not null, "Missing configuration.");
        var world = new EcosystemSimulation(checkpoint.Config!, initialize: false);
        try
        {
            world.RestoreState(checkpoint);
            return world;
        }
        catch
        {
            // No saved activity is executed during restoration.
            world.Dispose();
            throw;
        }
    }

    private void RestoreState(EcosystemCheckpoint saved)
    {
        Require(saved.Tick >= 0 && double.IsFinite(saved.SimulatedSeconds) &&
            saved.SimulatedSeconds == saved.Tick * Clock.TickSeconds, "Tick and simulated time disagree.");
        Clock.Restore(saved.Tick);
        Require(saved.LastAllocatedEntityId >= 0 && saved.LastAllocatedEntityId < int.MaxValue, "Invalid last allocated identity.");
        nextEntityId = saved.LastAllocatedEntityId;
        random.State = saved.WorldRandomState;
        executionRandom.State = saved.ExecutionRandomState;
        Require(AtOrAfterNow(saved.NextHistoryAt), "Invalid next history sample time.");
        nextHistoryAt = saved.NextHistoryAt;
        Require(saved.Sources is not null && saved.Sources.Length == Config.Sources.Length &&
            saved.Sources.All(s => s is not null), "Source state must match configured sources.");
        Require(saved.Animals is not null && saved.Animals.Length <= Config.PopulationLimit &&
            saved.Animals.All(a => a is not null), "Invalid saved animal population.");
        Require(saved.Spawners is not null && saved.Spawners.Length == Config.Spawners.Length &&
            saved.Spawners.All(s => s is not null), "Spawner state must match configured spawners.");

        var ids = new HashSet<int>();
        void AddId(int id) => Require(id > 0 && id <= nextEntityId && ids.Add(id), $"Invalid or duplicate entity identity {id}.");
        foreach (var (source, config) in saved.Sources!.Zip(Config.Sources))
        {
            AddId(source.Id);
            Require(source.AvailableFood >= 0 && source.AvailableFood <= config.Capacity &&
                AtOrAfterNow(source.NextProductionAt), $"Invalid food or schedule for source {source.Id}.");
            sources.Add(new(source.Id, config, source.AvailableFood, source.NextProductionAt));
        }

        Require((saved.WaterSources ?? []).Length == Config.WaterSources.Length, "Water source state must match configured water sources.");
        foreach (var (water, config) in (saved.WaterSources ?? []).Zip(Config.WaterSources))
        {
            Require(water is not null, "Missing water source state.");
            AddId(water!.Id);
            waterSources.Add(new(water.Id, config));
        }

        foreach (var carcass in saved.Carcasses ?? [])
        {
            Require(carcass is not null && Config.Carcass is not null, "Missing carcass state or configuration.");
            AddId(carcass!.Id);
            var capacity = carcass.Capacity ?? Config.Carcass!.MeatUnits;
            Require(capacity >= 0 && capacity <= 10000000 && Bounds.Contains(carcass.Position) && carcass.AvailableFood >= 0 &&
                carcass.AvailableFood <= capacity &&
                (carcass.AnimalId is null || ValidTargetId(carcass.AnimalId.Value) && carcass.AnimalId != carcass.Id) &&
                (carcass.Species is null || Config.Species.Any(s => s.Name == carcass.Species)) &&
                (carcass.DeathCause is null || Enum.IsDefined(carcass.DeathCause.Value)) &&
                Nonnegative(carcass.ExpiresAt) && carcass.ExpiresAt <= Clock.SimulatedSeconds + Config.Carcass!.DecaySeconds + 1e-9,
                $"Invalid carcass {carcass.Id}.");
            carcasses.Add(CreateCarcass(carcass.Id, carcass.Position, carcass.AvailableFood, carcass.ExpiresAt,
                capacity, carcass.AnimalId, carcass.Species, carcass.DeathCause));
        }

        var savedContainers = saved.Storages ?? [];
        Require(savedContainers.Length >= Config.Storages.Length, "Storage state must match configured storage.");
        for (var index = 0; index < savedContainers.Length; index++)
        {
            var state = savedContainers[index];
            if (state?.Inventory is null) throw new InvalidDataException("Missing storage inventory.");
            AddId(state.Id);
            if (index < Config.Storages.Length)
            {
                Require(state.DroppedPosition is null && state.DroppedCapacity is null, "Invalid configured storage state.");
                var storage = CreateStorage(state.Id, Config.Storages[index]);
                storage.Inventory.Restore(state.Inventory);
                storages.Add(storage);
            }
            else
            {
                if (state.DroppedPosition is not Position position || !Bounds.Contains(position) ||
                    state.DroppedCapacity is not (>= 1 and <= 100000))
                    throw new InvalidDataException("Invalid dropped resources.");
                var dropped = CreateDroppedResources(state.Id, position, state.DroppedCapacity.Value);
                dropped.Inventory.Restore(state.Inventory);
                Require(dropped.Inventory.Occupied > 0, "Empty dropped resource container.");
                droppedResources.Add(dropped);
            }
        }

        var savedSettlements = saved.Settlements ?? [];
        Require(savedSettlements.Length == Config.Settlements.Length, "Settlement state must match configured settlements.");
        foreach (var (state, config) in savedSettlements.Zip(Config.Settlements))
        {
            if (state?.AssociatedEntityIds is null || !state.AssociatedEntityIds.SequenceEqual(SettlementStorageIds(config)))
                throw new InvalidDataException("Settlement associations do not match configured storage.");
            AddId(state.Id);
            settlements.Add(new(state.Id, config, state.AssociatedEntityIds));
        }

        RestoreBuilders(saved.Builders, AddId);
        RestoreFarms(saved.Agriculture, AddId);
        RestoreObservability(saved.Observability);
        if (saved.Observability is { } measurements) RestoreAgricultureObservability(measurements);

        var definitions = Config.Species.ToDictionary(s => s.Name, StringComparer.Ordinal);
        var liveAnimals = new Dictionary<int, AnimalCheckpoint>();
        foreach (var animal in saved.Animals!)
        {
            AddId(animal.Id);
            if (animal.Species is null || !definitions.TryGetValue(animal.Species, out var species))
                throw new InvalidDataException($"Unknown species for animal {animal.Id}.");
            Require(Enum.IsDefined(animal.Origin) && Bounds.Contains(animal.Position) && double.IsFinite(animal.Satiety) &&
                animal.Satiety > 0 && animal.Satiety <= species.MaxSatiety &&
                ValidEndurance(animal, species.Endurance) &&
                double.IsFinite(animal.Hydration) && animal.Hydration > 0 && animal.Hydration <= species.Hydration.MaxHydration &&
                InPast(animal.AgeSeconds) &&
                Nonnegative(animal.Speed) && Nonnegative(animal.BasalEnergyPerSecond) &&
                double.IsFinite(animal.MaximumLifespanSeconds) && animal.MaximumLifespanSeconds > animal.AgeSeconds &&
                Nonnegative(animal.NextReproductionAgeSeconds) &&
                (species.Human is null ? animal.DisplayName is null :
                    Config.MaterialSources.Length == 0 && animal.DisplayName is null || !string.IsNullOrWhiteSpace(animal.DisplayName)),
                $"Invalid state for animal {animal.Id}.");
            liveAnimals.Add(animal.Id, animal);
        }

        var carcassAnimalIds = carcasses.Where(c => c.AnimalId is not null).Select(c => c.AnimalId!.Value).ToArray();
        Require(carcassAnimalIds.Distinct().Count() == carcassAnimalIds.Length &&
            carcassAnimalIds.All(id => !liveAnimals.ContainsKey(id)), "Duplicate carcasses or carcass metadata referencing living animals.");

        RestoreBurrows(saved.Burrows, AddId);
        var configuredSpawners = new Dictionary<int, (SpawnerCheckpoint State, SpawnerConfig Config)>();
        foreach (var (spawner, config) in saved.Spawners!.Zip(Config.Spawners))
        {
            AddId(spawner.Id);
            Require(spawner.TotalSpawned >= 0 && spawner.TotalSpawned <= nextEntityId, $"Invalid spawn count for spawner {spawner.Id}.");
            Require(double.IsFinite(spawner.NextSpawnAt) && spawner.NextSpawnAt >= 0 &&
                spawner.CooldownRestrictions >= 0 && spawner.PredatorDeferrals >= 0, $"Invalid cooldown state for spawner {spawner.Id}.");
            configuredSpawners.Add(spawner.Id, (spawner, config));
        }

        // Register all actors in identity order, including spawners interleaved with later births.
        foreach (var id in liveAnimals.Keys.Concat(configuredSpawners.Keys).Order())
        {
            if (liveAnimals.TryGetValue(id, out var animal))
            {
                var species = definitions[animal.Species];
                var restored = new Animal(animal, species) { Origin = animal.Origin };
                SetHome(restored, animal.HomeSettlementId);
                RestoreOccupancy(restored);
                RestoreBurrowOccupancy(restored, animal);
                if (restored.AwayFromHomeSince is not null && animal.AwayFromHomeSince is double since && InPast(since))
                    restored.AwayFromHomeSince = since;
                var home = HomeOf(restored);
                var actor = animal.Actor;
                if (animal.Behavior?.Kind == AnimalBehavior.ReturnHome && home is null)
                    actor = actor with { Plan = new(PlanStatus.Idle, true, null, []) };
                else
                    restored.Behavior = RestoreBehavior(animal, home);
                RegisterAnimal(restored);
                RestoreIndividual(restored, animal.Individual);
                RestoreActor(Actor(id), actor, restored);
                RestoreSpatialMemory(restored, animal);
            }
            else
            {
                var (state, config) = configuredSpawners[id];
                RegisterSpawner(new Spawner(id, config)
                {
                    TotalSpawned = state.TotalSpawned,
                    NextSpawnAt = state.NextSpawnAt,
                    PredatorDeferrals = state.PredatorDeferrals,
                    CooldownRestrictions = state.CooldownRestrictions
                });
                RestoreActor(Actor(id), state.Actor, animal: null);
            }
        }

        Require(carcasses.All(c => c.Food + c.Reservations <= c.Capacity &&
            (c.Reservations > 0 || c.Food > 0 && !c.IsExpired(Clock.SimulatedSeconds))), "Invalid carcass food reservations or expiration.");

        Require(sources.All(source => source.Food + source.GatherReservations <= source.Capacity),
            "Invalid gathering reservations.");
        ValidateBuilderReservations();
        ResourceTotals = saved.ResourceTotals ?? new();
        Require(ResourceTotals is { Gathered: >= 0, Consumed: >= 0, Deposited: >= 0, Withdrawn: >= 0 },
            "Invalid resource activity totals.");
        RestoreCounters(saved.NaturalBirths, births, "natural birth");
        Require(saved.Spawned is not null && saved.Spawned.Count == Config.Species.Length &&
            Config.Species.All(s => saved.Spawned.TryGetValue(s.Name, out var value) && value >= 0 && value <= nextEntityId),
            "Invalid spawn totals.");
        spawned.Clear();
        foreach (var (species, count) in saved.Spawned!) spawned.Add(species, count);
        Require(Config.Species.All(s => spawners.Where(p => p.Config.Species == s.Name).Sum(p => p.TotalSpawned) <= spawned[s.Name]) &&
            births.Values.Sum(value => (long)value) + spawned.Values.Sum() <= nextEntityId, "Inconsistent birth or spawn totals.");
        RestoreCounters(saved.Deaths, deaths, "death");
        var totalDeaths = (long)saved.StarvationDeaths + saved.OldAgeDeaths + saved.PredationDeaths + saved.DehydrationDeaths;
        Require(saved.StarvationDeaths >= 0 && saved.OldAgeDeaths >= 0 && saved.PredationDeaths >= 0 &&
            saved.DehydrationDeaths >= 0 && saved.CompletedDrinks >= 0 &&
            totalDeaths == deaths.Values.Sum(value => (long)value) && totalDeaths <= nextEntityId &&
            saved.SuccessfulAttacks == saved.PredationDeaths && saved.FailedAttacks >= 0 &&
            saved.AttackProbabilityFailures >= 0 && saved.AttackEligibilityFailures >= 0 &&
            saved.AttackProbabilityFailures <= saved.FailedAttacks &&
            saved.AttackEligibilityFailures <= saved.FailedAttacks - saved.AttackProbabilityFailures &&
            saved.PopulationLimitBlocks >= 0, "Invalid aggregate statistics.");
        starvationDeaths = saved.StarvationDeaths;
        oldAgeDeaths = saved.OldAgeDeaths;
        predationDeaths = saved.PredationDeaths;
        dehydrationDeaths = saved.DehydrationDeaths;
        completedDrinks = saved.CompletedDrinks;
        successfulAttacks = saved.SuccessfulAttacks;
        failedAttacks = saved.FailedAttacks;
        attackProbabilityFailures = saved.AttackProbabilityFailures;
        attackEligibilityFailures = saved.AttackEligibilityFailures;
        PopulationLimitReached = saved.PopulationLimitReached;
        PopulationLimitBlocks = saved.PopulationLimitBlocks;
        Require(saved.History is not null && saved.History.Length <= Config.HistoryCapacity &&
            saved.History.All(h => h is not null && h.Tick >= 0 && h.Tick <= saved.Tick &&
                h.SimulatedSeconds == h.Tick * Clock.TickSeconds && h.Species is not null && h.Food is not null),
            "Invalid history samples.");
        Require(saved.Events is not null && saved.Events.Length <= 200 &&
            saved.Events.All(e => e is not null && e.Tick >= 0 && e.Tick <= saved.Tick && e.Message is not null),
            "Invalid recent events.");
        history.AddRange(saved.History!);
        events.AddRange(saved.Events!);
    }

    private AnimalBehaviorState RestoreBehavior(AnimalCheckpoint animal, Settlement? home)
    {
        var behavior = animal.Behavior ?? AnimalBehaviorState.None;
        var social = behavior.Kind == AnimalBehavior.Socialize;
        var timed = social || behavior.Kind == AnimalBehavior.Rest;
        Require(Enum.IsDefined(behavior.Kind) && (timed
                ? behavior.ExpiresAt is double deadline && AtOrAfterNow(deadline)
                : behavior.ExpiresAt is null) &&
            (behavior.Destination is not Position destination
                ? behavior.Kind is not (AnimalBehavior.Wander or AnimalBehavior.SearchForFood or AnimalBehavior.SearchForWater or AnimalBehavior.Flee or AnimalBehavior.ReturnHome)
                : Bounds.Contains(destination) && behavior.Kind is AnimalBehavior.Wander or AnimalBehavior.Forage or AnimalBehavior.Socialize
                    or AnimalBehavior.SearchForFood or AnimalBehavior.SearchForWater or AnimalBehavior.SeekWater or AnimalBehavior.Scavenge or AnimalBehavior.Hunt or AnimalBehavior.Flee
                    or AnimalBehavior.Gather or AnimalBehavior.GatherForStorage or AnimalBehavior.Deposit or AnimalBehavior.Withdraw or AnimalBehavior.ReturnHome
                    or AnimalBehavior.Builder or AnimalBehavior.ShelterRest or AnimalBehavior.Farming or AnimalBehavior.BurrowRefuge) &&
            (behavior.TargetId is int target ? ValidTargetId(target) && target != animal.Id &&
                behavior.Kind is AnimalBehavior.Hunt or AnimalBehavior.Forage or AnimalBehavior.Scavenge or AnimalBehavior.SeekWater
                    or AnimalBehavior.Gather or AnimalBehavior.GatherForStorage or AnimalBehavior.Deposit or AnimalBehavior.Withdraw or AnimalBehavior.ReturnHome
                    or AnimalBehavior.Builder or AnimalBehavior.ShelterRest or AnimalBehavior.Farming or AnimalBehavior.BurrowRefuge
                : behavior.Kind is not (AnimalBehavior.Hunt or AnimalBehavior.SeekWater or AnimalBehavior.ReturnHome)) &&
            (behavior.Kind != AnimalBehavior.ReturnHome || home is not null && behavior.TargetId == home.Id &&
                behavior.Destination is Position homeDestination && home.Contains(homeDestination)) &&
            (social ? behavior.SocialCenter is Position center && Bounds.Contains(center) : behavior.SocialCenter is null) &&
            (behavior.Kind == AnimalBehavior.Flee
                ? behavior.FleeUntil is double minimum && Nonnegative(minimum) &&
                    (behavior.LastThreatPosition is not Position threat || Bounds.Contains(threat))
                : behavior.FleeUntil is null && behavior.LastThreatPosition is null) &&
            (behavior.SearchHeadingRadians is not double heading ||
                double.IsFinite(heading) && heading >= -Math.PI && heading <= Math.PI &&
                behavior.Kind is AnimalBehavior.SearchForFood or AnimalBehavior.SearchForWater) &&
            behavior.WanderLegsRemaining >= 0 &&
            (behavior.WanderLegsRemaining == 0 || behavior.Kind == AnimalBehavior.Wander &&
                Config.Species.Single(s => s.Name == animal.Species).Behavior.WanderExcursion is { } excursion &&
                behavior.WanderLegsRemaining < excursion.MaxLegs),
            $"Invalid behavior for animal {animal.Id}.");
        var neighbors = behavior.SocialNeighbors?.ToArray();
        Require(neighbors is not null && (social ? neighbors.Length > 0 : neighbors.Length == 0) &&
            neighbors.All(id => id > 0 && id <= nextEntityId && id != animal.Id) &&
            neighbors.Distinct().Count() == neighbors.Length, $"Invalid social neighbors for animal {animal.Id}.");
        return behavior with { SocialNeighbors = Array.AsReadOnly(neighbors!) };
    }

    private void RestoreCounters(Dictionary<string, int>? saved, Dictionary<string, int> counters, string label)
    {
        Require(saved is not null && saved.Count == Config.Species.Length &&
            Config.Species.All(s => saved.TryGetValue(s.Name, out var value) && value >= 0), $"Invalid {label} totals.");
        counters.Clear();
        foreach (var (name, value) in saved!) counters.Add(name, value);
    }

    private void RestoreActor(DecisionAgent<WorldObservation, EcosystemActorContext> agent, ActorCheckpoint? saved, Animal? animal)
    {
        if (saved?.Settings is null || saved.Plan is null)
            throw new InvalidDataException($"Missing actor state for entity {agent.ActorId}.");
        Config.ValidateActorSettings(saved.Settings);
        Require(Nonnegative(saved.NextDecisionAt) && saved.RequestsIssued >= 0 &&
            saved.ResultsApplied >= 0 && saved.ResultsApplied <= saved.RequestsIssued &&
            (saved.LastAppliedAt is null || InPast(saved.LastAppliedAt.Value)) &&
            (saved.LastComputationMilliseconds is null || Nonnegative(saved.LastComputationMilliseconds.Value)),
            $"Invalid scheduling state for actor {agent.ActorId}.");
        var last = saved.LastRequest;
        Require((last is null) == (saved.RequestsIssued == 0) && (!saved.ReissueDecision || last is not null),
            $"Missing last request for actor {agent.ActorId}.");
        if (last is not null)
        {
            Require(last.Id == saved.RequestsIssued && InPast(last.RequestedAt) && Enum.IsDefined(last.Policy) &&
                (last.Policy == DecisionTimingPolicy.Asynchronous ? last.ApplyAt is null :
                    last.ApplyAt is double at && double.IsFinite(at) && at >= last.RequestedAt),
                $"Invalid last request for actor {agent.ActorId}.");
            agent.LastRequest = new(Generation, agent.ActorId, last.Id, last.RequestedAt, last.ApplyAt, last.Policy);
        }
        agent.Settings = saved.Settings;
        // Pending results have no authority after restore. Reissue against the restored observation.
        agent.NextDecisionAt = saved.ReissueDecision ? Clock.SimulatedSeconds : saved.NextDecisionAt;
        agent.RequestsIssued = saved.RequestsIssued;
        agent.ResultsApplied = saved.ResultsApplied;
        agent.LastAppliedAt = saved.LastAppliedAt;
        agent.LastComputationMilliseconds = saved.LastComputationMilliseconds;
        agent.LastDecisionError = saved.LastDecisionError;

        var plan = saved.Plan;
        var active = plan.Current;
        var running = active?.Status == ActivityStatus.Running;
        Require(Enum.IsDefined(plan.Status) && plan.Remaining is not null && plan.Remaining.Length <= 32 &&
            (plan.Status == PlanStatus.Running ? running || plan.Remaining.Length > 0 : !running && plan.Remaining.Length == 0) &&
            (plan.Status != PlanStatus.Idle || active is null), $"Invalid plan for actor {agent.ActorId}.");
        var remaining = plan.Remaining!.Select(request => RestoreRequest(request, animal)).ToArray();
        if (active is null)
        {
            agent.Execution.Restore(plan.Status, plan.Reconsider || saved.ReissueDecision, null, null, remaining);
            return;
        }

        Require(Enum.IsDefined(active.Status) && active.Status != ActivityStatus.Pending &&
            InPast(active.ElapsedSeconds), $"Invalid activity for actor {agent.ActorId}.");
        var currentRequest = RestoreRequest(active.Request, animal);
        var activity = currentRequest.Create();
        Require(active.Movement is null || activity is MoveToActivity, "Unexpected movement state.");
        Require(!active.HoldsFoodReservation || running && activity is ConsumeFoodActivity or GatherActivity or ConsumeFromInventoryActivity,
            "Unexpected food reservation.");
        Require(!active.HoldsResourceReservation || running && activity is GatherMaterialActivity or CraftActivity or SowCropActivity or HarvestCropActivity,
            "Unexpected crafting or material gathering reservation.");
        Require(active.CommittedCropYield is null || running && activity is SowCropActivity,
            "Only active sowing can hold a committed crop yield.");
        Require(active.MaterialGatherDurationSeconds is null || activity is GatherMaterialActivity,
            "Unexpected material gathering duration.");
        EcosystemActorContext? context = animal is null ? null : new(this, animal);
        switch (activity)
        {
            case MoveToActivity move:
                Require(!running || active.Movement is not null, "Incomplete running movement.");
                if (active.Movement is { } distances)
                {
                    var pursuit = currentRequest is MoveToRequest { PreyId: not null };
                    Require(Nonnegative(distances.InitialDistance) && Nonnegative(distances.RemainingDistance) &&
                        (pursuit || distances.RemainingDistance <= distances.InitialDistance + 1e-8) &&
                        (distances.TrackedDestination is Position tracked ? pursuit && Bounds.Contains(tracked) : !pursuit || !running),
                        "Invalid movement distances or tracked destination.");
                    move.RestoreMovement(distances);
                }
                break;
            case ConsumeFoodActivity consume:
                var source = FindFood(consume.TargetId!.Value);
                Require(!running || active.HoldsFoodReservation && source is not null &&
                    animal!.Species.CompatibleFoodTypes.Contains(source.FoodType) &&
                    animal.Position.DistanceTo(source.Position) <= source.Config.InteractionRange &&
                    active.ElapsedSeconds + 1e-9 < source.Config.ConsumptionDurationSeconds,
                    "Invalid running meal or missing food reservation.");
                // AvailableFood already excludes the reserved unit. Restoring a meal must never call Start or TakeFood.
                consume.RestoreSource(source, active.HoldsFoodReservation);
                break;
            case GatherActivity gather:
                var plant = FindFood(gather.TargetId!.Value);
                var gatherDuration = animal!.Species.Human?.GatherDurationSeconds;
                Require(!running || active.HoldsFoodReservation && gatherDuration is not null &&
                    active.ElapsedSeconds + 1e-9 < gatherDuration && GatherActivity.CanGather(animal, plant) &&
                    animal.Inventory!.TryReserveSlot(plant!.FoodType), "Invalid running gather or missing capacity reservation.");
                gather.RestoreSource(plant, gatherDuration, active.HoldsFoodReservation);
                break;
            case ConsumeFromInventoryActivity carried:
                var food = FindStoredFood(carried.FoodType);
                Require(!running || active.HoldsFoodReservation && food is not null &&
                    active.ElapsedSeconds + 1e-9 < food.ConsumptionDurationSeconds &&
                    animal!.Species.CompatibleFoodTypes.Contains(carried.FoodType) &&
                    animal.Inventory!.TryReserveSlot(carried.FoodType), "Invalid running inventory meal or missing food reservation.");
                carried.RestoreFood(food, active.HoldsFoodReservation);
                break;
            case DrinkActivity drink:
                var water = FindWater(drink.TargetId!.Value);
                Require(!running || water is not null &&
                    animal!.Position.DistanceTo(water.Position) <= water.Config.InteractionRange &&
                    active.ElapsedSeconds + 1e-9 < water.Config.DrinkingDurationSeconds,
                    "Invalid running drinking activity or missing water source.");
                drink.RestoreSource(water);
                break;
            case GatherMaterialActivity gatherMaterial:
                var materialSource = FindMaterialSource(gatherMaterial.TargetId!.Value);
                var gatherSeconds = active.MaterialGatherDurationSeconds;
                Require(!running || active.HoldsResourceReservation && materialSource is not null &&
                    GatherMaterialActivity.CanGather(animal!, materialSource) && gatherSeconds is double seconds &&
                    (seconds == materialSource.Config.GatherDurationSeconds || materialSource.Config.Resource == FoodType.Wood &&
                        seconds == materialSource.Config.GatherDurationSeconds * .5) &&
                    active.ElapsedSeconds + 1e-9 < seconds && animal!.Inventory!.TryReserveSlot(materialSource.Config.Resource),
                    "Invalid running material gather or missing capacity reservation.");
                gatherMaterial.RestoreSource(materialSource, gatherSeconds, active.HoldsResourceReservation);
                break;
            case CraftActivity craft:
                Require(!running || active.HoldsResourceReservation && active.ElapsedSeconds + 1e-9 < craft.DurationSeconds &&
                    craft.RestoreReservation(animal!), "Invalid running crafting or missing input reservations.");
                break;
            case SowCropActivity sow:
                Require((!running || active.HoldsResourceReservation) && sow.RestorePlot(context!, active.HoldsResourceReservation, active.ElapsedSeconds, active.CommittedCropYield),
                    "Invalid running sowing or missing reservations.");
                break;
            case HarvestCropActivity harvest:
                Require((!running || active.HoldsResourceReservation) && harvest.RestorePlot(context!, active.HoldsResourceReservation, active.ElapsedSeconds),
                    "Invalid running harvest or missing reservations.");
                break;
            case BuildActivity build:
                // A later worker in the same execution boundary can finish this worker's project.
                Require(!running || active.ElapsedSeconds + 1e-9 < build.DurationSeconds &&
                    (FindProject(build.TargetId!.Value) is null || build.Valid(context!)),
                    "Invalid running construction work.");
                break;
            case RestInShelterActivity rest:
                Require(!running || active.ElapsedSeconds + 1e-9 < rest.DurationSeconds && rest.Valid(context!),
                    "Invalid running shelter rest.");
                break;
            case AttackActivity attack:
                var duration = animal!.Species.Predator?.AttackRecoverySeconds;
                Require(!running || duration is not null && active.ElapsedSeconds + 1e-9 < duration, "Invalid attack recovery.");
                attack.RestoreDuration(duration);
                break;
            case WaitActivity:
                Require(!running || active.ElapsedSeconds + 1e-9 < activity.DurationSeconds, "Invalid running wait.");
                break;
            default:
                Require(!running, "An instantaneous activity must finish at its start boundary.");
                break;
        }
        activity.Restore(active.Status, active.ElapsedSeconds, active.Reason);
        agent.Execution.Restore(plan.Status, plan.Reconsider || saved.ReissueDecision, activity, currentRequest, remaining);
    }

    private ActivityRequest<EcosystemActorContext> RestoreRequest(ActivityRequestCheckpoint? saved, Animal? animal) => saved switch
    {
        MoveToCheckpoint move when animal is not null && Enum.IsDefined(move.Mode) && Bounds.Contains(move.Destination) && Nonnegative(move.Range) &&
            (move.SourceId is null || ValidTargetId(move.SourceId.Value)) &&
            (move.PreyId is null || ValidTargetId(move.PreyId.Value) && move.SourceId is null && (move.Mode is MovementMode.Run or MovementMode.Forage)) =>
            new MoveToRequest(move.Destination, move.Mode, move.Range, move.SourceId, move.PreyId),
        ConsumeFoodCheckpoint meal when animal is not null && ValidTargetId(meal.SourceId) => new ConsumeFoodRequest(meal.SourceId),
        DrinkCheckpoint drink when animal is not null && ValidTargetId(drink.SourceId) => new DrinkRequest(drink.SourceId),
        AttackCheckpoint attack when animal is not null && ValidTargetId(attack.PreyId) => new AttackRequest(attack.PreyId),
        WaitCheckpoint wait when animal is not null && Nonnegative(wait.DurationSeconds) && !string.IsNullOrWhiteSpace(wait.Name) =>
            new WaitRequest(wait.DurationSeconds, wait.Name),
        GatherCheckpoint gather when animal?.Inventory is not null && ValidTargetId(gather.SourceId) => new GatherRequest(gather.SourceId),
        ConsumeFromInventoryCheckpoint consume when animal?.Inventory is not null && Enum.IsDefined(consume.FoodType) =>
            new ConsumeFromInventoryRequest(consume.FoodType),
        DepositCheckpoint deposit when animal?.Inventory is not null && ValidTargetId(deposit.TargetId) &&
            Enum.IsDefined(deposit.FoodType) && deposit.Quantity > 0 => new DepositRequest(deposit.TargetId, deposit.FoodType, deposit.Quantity),
        WithdrawCheckpoint withdraw when animal?.Inventory is not null && ValidTargetId(withdraw.TargetId) &&
            Enum.IsDefined(withdraw.FoodType) && withdraw.Quantity > 0 => new WithdrawRequest(withdraw.TargetId, withdraw.FoodType, withdraw.Quantity),
        GatherMaterialCheckpoint gather when animal?.Inventory is not null && ValidTargetId(gather.SourceId) =>
            new GatherMaterialRequest(gather.SourceId),
        CraftCheckpoint craft when animal?.Inventory is not null && Recipes.Find(craft.Recipe) is not null => new CraftRequest(craft.Recipe),
        StartConstructionCheckpoint start when animal?.Inventory is not null && ValidTargetId(start.SettlementId) && Enum.IsDefined(start.Result) =>
            new StartConstructionRequest(start.SettlementId, start.Result),
        SowCropCheckpoint sow when animal?.Inventory is not null && Config.Agriculture is not null && ValidTargetId(sow.PlotId) =>
            new SowCropRequest(sow.PlotId),
        HarvestCropCheckpoint harvest when animal?.Inventory is not null && Config.Agriculture is not null &&
            Enum.IsDefined(harvest.Resource) && ValidTargetId(harvest.PlotId) => new HarvestCropRequest(harvest.PlotId, harvest.Resource),
        DeliverMaterialCheckpoint deliver when animal?.Inventory is not null && ValidTargetId(deliver.ProjectId) &&
            deliver.Resource.IsMaterial() && deliver.Quantity > 0 => new DeliverMaterialRequest(deliver.ProjectId, deliver.Resource, deliver.Quantity),
        BuildCheckpoint build when animal?.Inventory is not null && ValidTargetId(build.ProjectId) &&
            Nonnegative(build.WorkSeconds) && build.WorkSeconds > 0 => new BuildRequest(build.ProjectId, build.WorkSeconds),
        EnterBurrowCheckpoint enter when animal?.Species.Name == BurrowConfig.ResidentSpecies && HasBurrow(enter.BurrowId) =>
            new EnterBurrowRequest(enter.BurrowId),
        LeaveBurrowCheckpoint when animal?.Species.Name == BurrowConfig.ResidentSpecies => new LeaveBurrowRequest(),
        EnterShelterCheckpoint enter when animal?.Inventory is not null && ValidTargetId(enter.ShelterId) => new EnterShelterRequest(enter.ShelterId),
        RestInShelterCheckpoint rest when animal?.Inventory is not null && ValidTargetId(rest.ShelterId) &&
            Nonnegative(rest.RestSeconds) && rest.RestSeconds > 0 => new RestInShelterRequest(rest.ShelterId, rest.RestSeconds),
        LeaveShelterCheckpoint when animal?.Inventory is not null => new LeaveShelterRequest(),
        SpawnAnimalCheckpoint when animal is null => new SpawnAnimalRequest(),
        _ => throw new InvalidDataException("Invalid or incompatible activity request.")
    };

    private bool ValidTargetId(int id) => id > 0 && id <= nextEntityId;
    private bool InPast(double value) => Nonnegative(value) && value <= Clock.SimulatedSeconds + 1e-9 * Math.Max(1, Clock.SimulatedSeconds);
    private bool AtOrAfterNow(double value) => Nonnegative(value) && value + 1e-9 >= Clock.SimulatedSeconds;
    private static bool Nonnegative(double value) => double.IsFinite(value) && value >= 0;

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}
