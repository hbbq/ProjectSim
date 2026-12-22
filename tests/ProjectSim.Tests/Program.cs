using System.Text.Json;
using ProjectSim.Ecosystem;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

var tests = new (string Name, Func<Task> Run)[] {
    ("Human spatial memory is learned locally and stale trips revalidate after restore", SpatialMemoryTests.AcquiresAndRevalidates),
    ("Markdown reports preserve gaps and revisions", ReviewReportsTests.GapsAndRevisions),
    ("Markdown intervals, credential filtering and consistent journal capture", ExportTests.Boundaries),
    ("Recovery review uses upgrade boundaries and deterministic cohort evidence", RecoveryReportTests.BoundariesAndEvidence),
    ("Individual registry persists deaths and follows the active journal lineage", IndividualRegistryTests.JournalIndex),
    ("Extra review sample survives restart without changing playback or cadence", ObservabilityTests.ReviewBoundary),
    ("Individual statistics accumulate simulated durations and survive migration and restore", ObservabilityTests.SimulatedDurationsAndRestore),
    ("Lifecycle records preserve identities and bounded diagnostics through death", ObservabilityTests.LifecycleAndBoundedDiagnostics),
    ("Individual consumption, transfers and daylight totals retain their dimensions", ObservabilityTests.ConsumptionTransfersAndDaylight),
    ("Attack diagnostics preserve rejection reasons and attacker identity", ObservabilityTests.AttackReasonsAndDeathIdentity),
    ("Historian aligns periods to simulated time and isolates stable timeline identities", HistorianTests.PeriodBoundaries),
    ("Historian dependencies cover daily, weekly and monthly boundaries exactly", HistorianTests.MonthlyCoverage),
    ("Historian generates dependencies before their parent and rejects manual bypass", HistorianTests.DependencyOrdering),
    ("Historian legacy backfill reservations leave room for their missing sources", HistorianTests.DeferredLegacyBackfill),
    ("Historian failed dependencies block only their parents and recover across restart", HistorianTests.FailedDependencyRecovery),
    ("Historian unavailable journal intervals waive dependencies with explicit coverage", HistorianTests.HistoricalGapCoverage),
    ("Historian controlled regeneration preserves report and source revisions", HistorianTests.ControlledRegeneration),
    ("Historian factual inputs distinguish missing values, sampled endpoints and counter resets", HistorianTests.FactualAggregation),
    ("Historian reports use the visible timeline and exclude abandoned history", HistorianTests.TimelineIsolation),
    ("Historian uses isolated structured Responses requests and sanitizes API failures", HistorianTests.ResponsesTransport),
    ("Historian persists reports, bounds retries and stays responsive during a slow request", HistorianTests.WorkerLifecycle),
    ("Historian missing credentials leaves completed periods available without API requests", HistorianTests.MissingCredentials),
    ("World time tracks simulated days and continuous lighting across phase boundaries", SettlementTests.ClockPhases),
    ("Spawn and reproduction assign home, and settlement references survive restore", SettlementTests.HomesAndPersistence),
    ("Settlement migration preserves living humans, activities and shared storage", SettlementMigrationTests.PreservesExistingWorld),
    ("ReturnHome retains its destination and yields to danger or urgent needs", HumanDailyBehaviorTests.ReturnAndInterruptions),
    ("Human daily weights and routine errands respond to darkness", HumanDailyBehaviorTests.DailyWeightsAndResources),
    ("Farm placement, bounded projects and seed storage use validated activities", FarmingTests.PlacementAndSeedStorage),
    ("Farming uses shared reserves, consolidates seeds and preserves grandfathered stock", FarmingTests.ReserveDemandAndAdmission),
    ("Sowing reservations survive contention, cancellation, death and restore", FarmingTests.SowingReservationsAndDeath),
    ("Simulated growth matures once, supports partial harvest and reuses plots", FarmingTests.GrowthHarvestAndReuse),
    ("Agriculture migration preserves identities, original resources and active reservations", FarmingTests.MigrationPreservesBoundary),
    ("Farming respects urgent needs, fleeing and ordinary leisure", FarmingTests.BehaviorPriorities),
    ("Ordinary asynchronous humans complete a cultivation cycle", FarmingTests.AutonomousCycle),
    ("Agricultural expansion preserves crop commitments and supports cooperative partial harvest", ExpansionTests.CropCommitmentsAndPlotTargets),
    ("Wells use cooperative construction, conserve materials and persist drinking by source", ExpansionTests.CooperativeWellAndDrinking),
    ("Material reservations, storage, crafting and death conserve resources", BuilderTests.MaterialsCraftingAndDeath),
    ("Construction work persists and shelter occupancy applies its resting benefit", BuilderTests.CooperativeConstructionAndShelter),
    ("Builder migration preserves reservations, world boundary and random sequences", BuilderTests.MigrationPreservesBoundary),
    ("Builders defer to urgent needs and stop routine work after daylight", BuilderBehaviorTests.PrioritiesAndDaylight),
    ("Ordinary asynchronous humans craft, build and use shelter", BuilderBehaviorTests.AutonomousBuilders),
    ("Builder decisions recover useful dropped tools and materials", BuilderBehaviorTests.DroppedToolsAndMaterials),
    ("Human introduction preserves existing world entities, activities and timelines", HumanMigrationTests.PreservesExistingWorld),
    ("Humans prioritize needs, carry food and stop gathering at their reserve", HumanBehaviorTests.NeedsAndReserves),
    ("Humans use designated storage knowledge and complete bounded storage errands", HumanBehaviorTests.StorageErrandsAndKnowledge),
    ("Human fleeing and predator prey compatibility are independently configured", HumanBehaviorTests.IndependentThreatRelationship),
    ("Asynchronous humans deliver surplus and return to leisure", HumanBehaviorTests.AsynchronousStorageExcursion),
    ("Gathering carries resources and inventory meals apply nutrition once", ResourceTests.GatheringAndConsumption),
    ("Gather contention reserves one unit and abort conserves resources through production", ResourceTests.ContentionAndCompensation),
    ("Inventory transfers validate quantity, distance, acceptance and total capacity", ResourceTests.TransfersAndCapacity),
    ("Gather reservations, carried meals and queued transfers survive checkpoint restore", ResourceTests.ReservedActivitiesPersist),
    ("Death refunds a reserved inventory meal into a persistent dropped container", ResourceTests.DeathPreservesCarriedResources),
    ("Death carcasses preserve species meat, cause modifiers and original identity", HydrationTests.DeathCarcasses),
    ("Water migration preserves world state, activities and asynchronous execution", HydrationTests.WaterMigration),
    ("Hydration charges basal use and actual movement distance", HydrationTests.ConsumptionAndMovement),
    ("Successful meals hydrate once and aborted meals refund without hydrating", HydrationTests.MealsAndAbort),
    ("Drinking validates boundaries and active drinks survive restore", HydrationTests.DrinkingAndPersistence),
    ("Dehydration cancels meals, creates carcasses and preserves death statistics", HydrationTests.DehydrationAndOffspring),
    ("Limited water perception, searching and normalized need urgency", HydrationTests.PerceptionSearchAndUrgency),
    ("Fleeing interrupts drinking without granting hydration", HydrationTests.FleeInterruptsDrinking),
    ("Threat proximity influences travel unless a resource need is critical", ThreatAssessmentTests.AvoidanceAndCriticalNeed),
    ("Only immediate danger interrupts a human drink", ThreatAssessmentTests.ThreatInterruptions),
    ("Animal observations respect perception and hungry animals search", PredatorTests.PerceptionAndSearch),
    ("Predator hunger gates hunting and carcasses take priority", PredatorTests.HungerAndScavengingPriority),
    ("Pursuit follows moving prey and stops after detection loss", PredatorTests.PursuitAndLoss),
    ("Attack boundaries and outcomes survive restore", PredatorTests.AttackOutcomesAndRestore),
    ("Fleeing interrupts meals and compensates reservations", PredatorTests.FleeInterruptsMeal),
    ("Prey retain escapes after detection loss and preserve observed threat memory", PredatorTests.PersistentEscape),
    ("Predator excursions retain legs across restore and allow hunger interruption", PredatorTests.WanderExcursions),
    ("Opportunistic scavenging has an independent threshold and retains suitable plans", PredatorTests.OpportunisticScavenging),
    ("Carcass meals, compensation and decay survive restore", PredatorTests.CarcassReservationsAndDecay),
    ("Predator spawner introduces an asynchronous animal", PredatorTests.PredatorSpawner),
    ("Predator migration preserves existing entities, physiology and plans", PredatorTests.IntroductionPreservesExistingState),
    ("Activity terminal effects happen once", Lifecycle),
    ("Movement persists and charges actual distance", Movement),
    ("Burrow escape, predator protection, residence needs and exit", BurrowTests.EscapeAndAttackProtection),
    ("Burrow migration appends eight empty refuges", BurrowTests.MigrationIntroducesEmptyBurrows),
    ("Burrow physical entry, capacity, memory and occupancy cleanup", BurrowTests.CapacityMemoryAndRemoval),
    ("Endurance sprint, exhaustion and recovery survive a checkpoint", EnduranceTests.ConsumptionAndRestore),
    ("Fleeing and pursuit exhaust independently during an active chase", EnduranceTests.FleeAndPursuit),
    ("Movement modes apply speed and actual-distance energy multipliers", MovementModeTests.DistanceAndEnergy),
    ("Movement configuration preserves sampled base characteristics", MovementModeTests.IndividualCharacteristics),
    ("Movement modes and activity progress survive checkpoints", MovementModeTests.Checkpoint),
    ("Food compatibility and nearest compatible foraging", Compatibility),
    ("Foragers keep moving until a closer source becomes available", ForagingRetargets),
    ("Foragers search after depletion and retarget detected food when it returns", ForagingDepletion),
    ("Foragers keep resting until hungry", ForagingRest),
    ("A delayed foraging replacement preserves a meal started in the meantime", ForagingDelayedReplacement),
    ("Seeded weighted selections and bounded wander destinations", BehaviorTests.SelectionAndWander),
    ("Social behavior updates eligible neighbors and retains suitable movement", BehaviorTests.SocialBehavior),
    ("Behavior state and duration survive a checkpoint round trip", BehaviorTests.Checkpoint),
    ("Directional searches retain headings, turn inward and stop for resources", BehaviorTests.DirectionalSearch),
    ("Seeded escape variation retains suitable destinations", BehaviorTests.VariedEscape),
    ("Consumption reserves once and feeds on completion", Consumption),
    ("Abort refunds food within capacity", AbortConsumption),
    ("Plans advance automatically and discard failed tails", Plans),
    ("Death cancels decisions, refunds food and removes active processing", Death),
    ("Aging reaches lifespan before activity completion or reproduction", Aging),
    ("Reproduction eligibility, energy, unique newborns and birth boundary", Reproduction),
    ("Population safety limit blocks births without charging energy", PopulationLimit),
    ("Recovery spawners validate regions, persist deferrals and preserve A costs", SpawnerSpecifications.Recovery),
    ("Spawners follow the interval, revalidate globally and preserve the newborn boundary", SpawnerSpecifications.Revalidation),
    ("Spawner placement is seeded and bounded, and respects the population limit", SpawnerSpecifications.PlacementAndLimit),
    ("Spawner cooldown persists, applies at zero population and cannot accumulate missed spawns", SpawnerSpecifications.CooldownAndRestore),
    ("A timed-out Forever computation cannot overlap its retry or block cancellation", SpawnerSpecifications.AsyncTimeout),
    ("Seeded contention varies winners and remains reproducible", Contention),
    ("Decision intervals use simulated time", Intervals),
    ("Scheduled decisions retain target boundary for late results", Scheduled),
    ("Async decisions allow activity progress and reject stale results", Asynchronous),
    ("Controller faults release barriers and retain running plans", Failures),
    ("Deterministic modes ignore computation completion order", Determinism),
    ("Individual variation stays seeded and within configured bounds", Variation),
    ("Production and history use simulated time and bounded storage", ProductionAndHistory),
    ("Configuration rejects invalid energy and bounds", Validation),
    ("Checkpoints preserve movement, reserved meals, RNG and reproduction", CheckpointTests.RoundTrip),
    ("Forever controllers cannot stall ticks and pending decisions are reissued", CheckpointTests.PendingAndAsynchronousProgress),
    ("Food production upgrade preserves world state and existing deadlines", FoodProductionTests.UpgradePreservesWorld),
    ("Single step remains pending without blocking controls", Session)
};
var failures = 0;
foreach (var (name, run) in tests)
{
    try { await run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex}"); }
}
Console.WriteLine($"{tests.Length - failures}/{tests.Length} tests passed.");
return failures == 0 ? 0 : 1;

static SpeciesDefinition Species() => new() {
    Name = "Test species", InitialPopulation = 1, InitialSatiety = 50, MaxSatiety = 100,
    HungerThreshold = 75, MovementSpeed = 2, BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0,
    MaximumLifespanSeconds = 10000, ReproductionEnabled = false, DecisionIntervalSeconds = 100
};
static FoodSourceConfig Food() => new() {
    Position = new(1, 1), InitialFood = 1, Capacity = 2, ProductionIntervalSeconds = 1000,
    ProductionVariationSeconds = 0, EnergyPerUnit = 20, ConsumptionDurationSeconds = 2
};
static EcosystemConfig Config() => new() {
    Species = [Species()], Sources = [], TickSeconds = .5, IndividualVariation = 0,
    HistoryIntervalSeconds = .5
};
static EcosystemSimulation World(EcosystemConfig config, bool automate = false)
{
    var count = config.Species.Sum(s => s.InitialPopulation);
    var world = new EcosystemSimulation(config, Enumerable.Repeat(new Position(1, 1), count).ToArray());
    if (!automate)
        foreach (var animal in world.Animals)
            world.SetController(animal.Id, new Controller((_, _) => ValueTask.FromResult(Decision<EcosystemActorContext>.Keep())));
    return world;
}
static async Task Steps(EcosystemSimulation world, int count) { for (var i = 0; i < count; i++) await world.StepAsync(); }
static AnimalState Actor(EcosystemSimulation world, int id) => world.Observe().Animals.Concat(world.HistoricAnimals).Single(a => a.Id == id);
static void Check(bool value, string message = "Assertion failed") { if (!value) throw new InvalidOperationException(message); }
static void Equal<T>(T expected, T actual) => Check(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected {expected}, got {actual}");
static void Near(double expected, double actual) => Check(double.IsFinite(actual) && Math.Abs(expected - actual) < 1e-8, $"Expected {expected:R}, got {actual:R}");
static void Reject(Action action) { try { action(); } catch (ArgumentException) { return; } throw new Exception("Expected rejection"); }
static async Task Ready(EcosystemSimulation world, int id)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
    while (!Actor(world, id).DecisionReady) await Task.Delay(1, timeout.Token);
}

static Task Lifecycle()
{
    var counters = new Counters(); var activity = new Probe(counters, false);
    activity.Start(counters); activity.Start(counters); activity.Tick(counters, 1); activity.Tick(counters, 1); activity.Abort(counters, "late");
    Equal(1, counters.Starts); Equal(1, counters.Completes); Equal(0, counters.Aborts);
    var interrupted = new Probe(counters, true); interrupted.Start(counters); interrupted.Abort(counters, "stop"); interrupted.Abort(counters, "again");
    Equal(1, counters.Aborts); Equal(ActivityStatus.Aborted, interrupted.Status);
    return Task.CompletedTask;
}
static async Task Movement()
{
    using var world = World(Config() with { TickSeconds = .25, Species = [Species() with {
        InitialSatiety = 80, BasalEnergyPerSecond = 1, MovementEnergyPerMeter = 2 }] });
    var id = world.Animals.Single().Id; var calls = 0;
    world.SetController(id, new Controller((_, _) => { calls++; return ValueTask.FromResult(Decision<EcosystemActorContext>.Replace(new MoveToRequest(new(5, 1),MovementMode.Forage))); }));
    await Steps(world, 4); Near(3, world.Animals.Single().Position.X); Near(75, world.Animals.Single().Satiety);
    Equal(1, calls); Near(1, Actor(world, id).CurrentActivity!.ElapsedSeconds); Near(.5, Actor(world, id).CurrentActivity!.Progress!.Value);
    await Steps(world, 4); Near(5, world.Animals.Single().Position.X); Near(70, world.Animals.Single().Satiety); Equal(1, calls);
}
static async Task Compatibility()
{
    var berry = Food() with { Kind = FoodSourceKind.BerryBush, FoodType = FoodType.Berry };
    using var rejected = World(Config() with { Sources = [berry] });
    var id = rejected.Animals.Single().Id; rejected.AssignPlan(id, new ConsumeFoodRequest(rejected.Sources[0].Id));
    await rejected.StepAsync(); Equal(1, rejected.Sources[0].Food); Near(50, rejected.Animals.Single().Satiety); Equal("Failed", Actor(rejected, id).PlanStatus);
    using var foraging = World(Config() with { Sources = [berry, Food() with { Position = new(4, 1) }],
        Species = [Species() with { DecisionIntervalSeconds = 1 }] }, automate: true);
    await foraging.StepAsync(); var state = Actor(foraging, foraging.Animals.Single().Id);
    Equal("MoveTo", state.CurrentActivity!.Name); Equal(foraging.Sources[1].Id, state.CurrentActivity.TargetId);
    using var omnivore = World(Config() with { Sources = [berry], Species = [Species() with { CompatibleFoodTypes = [FoodType.Apple, FoodType.Berry] }] });
    omnivore.AssignPlan(omnivore.Animals.Single().Id, new ConsumeFoodRequest(omnivore.Sources[0].Id)); await Steps(omnivore, 4);
    Near(70, omnivore.Animals.Single().Satiety); Equal(0, omnivore.Sources[0].Food);
}
static async Task ForagingRetargets()
{
    using var world = World(Config() with {
        Sources = [Food() with { Position = new(9, 1) }, Food() with { Position = new(2, 1), InitialFood = 0, ProductionIntervalSeconds = 1.5 }],
        Species = [Species() with { DecisionIntervalSeconds = 1 }]
    }, automate: true);
    var id = world.Animals.Single().Id;
    await Steps(world, 3);
    var state = Actor(world, id);
    Equal(world.Sources[0].Id, state.TargetSourceId);
    Near(1.5, state.CurrentActivity!.ElapsedSeconds);
    Equal(2L, state.DecisionRequests);
    await world.StepAsync();
    state = Actor(world, id);
    Equal(world.Sources[0].Id, state.TargetSourceId);
    Equal(2L, state.DecisionRequests);
    Near(5, state.X);
    await world.StepAsync();
    state = Actor(world, id);
    Equal(world.Sources[1].Id, state.TargetSourceId);
    Near(4, state.X);
}
static async Task ForagingDepletion()
{
    using var world = new EcosystemSimulation(Config() with {
        Sources = [Food() with { Position = new(5, 1), ProductionIntervalSeconds = 4 }],
        Species = [Species() with { InitialPopulation = 2, InitialSatiety = 60, DecisionIntervalSeconds = 1, Perception = new() { PlantFood = 40 } }],
        WaitDurationSeconds = 10
    }, [new(3, 1), new(1, 1)]);
    var (eater, walker) = (world.Animals[0].Id, world.Animals[1].Id);
    await Steps(world, 2);
    Equal(0, world.Sources[0].Food);
    Equal("ConsumeFood", Actor(world, eater).Activity);
    Equal(world.Sources[0].Id, Actor(world, walker).TargetSourceId);
    Equal("MoveTo", Actor(world, walker).Activity);

    await world.StepAsync();
    var searching = Actor(world, walker);
    Equal("MoveTo", searching.Activity);
    Equal(AnimalBehavior.SearchForFood, searching.Behavior);
    Equal<int?>(null, searching.TargetSourceId);
    Check(searching.Position != new Position(3, 1), "Depleted-food search should move");
    Near(1, Actor(world, eater).CurrentActivity!.ElapsedSeconds);

    await Steps(world, 5);
    Near(80, Actor(world, eater).Satiety);
    Equal(1, world.Sources[0].Food);
    for (var step = 0; step < 4 && Actor(world, walker).Behavior == AnimalBehavior.SearchForFood; step++) await world.StepAsync();
    var moving = Actor(world, walker);
    Equal(AnimalBehavior.Forage, moving.Behavior);
    Equal(world.Sources[0].Id, moving.TargetSourceId);
    Check(moving.Activity is "MoveTo" or "ConsumeFood", "Detected replenished food should replace search");
}
static async Task ForagingRest()
{
    using var world = World(Config() with {
        Sources = [Food()],
        Species = [Species() with { InitialSatiety = 77, BasalEnergyPerSecond = 2, DecisionIntervalSeconds = 1,
            Behavior = new() { RestWeight = 1, WanderWeight = 0, SocializeWeight = 0, MinRestSeconds = 10, MaxRestSeconds = 10 } }]
    }, automate: true);
    var id = world.Animals.Single().Id;
    await Steps(world, 4);
    var state = Actor(world, id);
    Equal("Rest", state.Activity);
    Equal(AnimalBehavior.Rest, state.Behavior);
    Near(2, state.CurrentActivity!.ElapsedSeconds);
    await world.StepAsync();
    Equal("ConsumeFood", Actor(world, id).Activity);
    Equal(AnimalBehavior.Forage, Actor(world, id).Behavior);
}
static async Task ForagingDelayedReplacement()
{
    using var world = World(Config() with {
        DecisionPolicy = DecisionTimingPolicy.Scheduled, DecisionLatencySeconds = 1.5,
        Sources = [Food() with { Position = new(5, 1) }, Food() with { Position = new(2, 1), InitialFood = 0, ProductionIntervalSeconds = 2 }],
        Species = [Species() with { DecisionIntervalSeconds = 1 }]
    }, automate: true);
    var id = world.Animals.Single().Id;
    await Steps(world, 7);
    var state = Actor(world, id);
    Equal("ConsumeFood", state.Activity);
    Near(2, state.DecisionRequestedAt!.Value);
    Near(3.5, state.DecisionApplyAt!.Value);
    await world.StepAsync();
    state = Actor(world, id);
    Near(3.5, state.LastDecisionAppliedAt!.Value);
    Equal("ConsumeFood", state.Activity);
    Equal(world.Sources[0].Id, state.TargetSourceId);
    Near(1, state.CurrentActivity!.ElapsedSeconds);
    Equal(0, world.Sources[0].Food);
    await Steps(world, 2);
    Near(70, Actor(world, id).Satiety);
}
static async Task Consumption()
{
    using var world = World(Config() with { Sources = [Food()], Species = [Species() with { BasalEnergyPerSecond = 1 }] });
    var id = world.Animals.Single().Id; world.AssignPlan(id, new ConsumeFoodRequest(world.Sources[0].Id));
    await world.StepAsync(); Equal(0, world.Sources[0].Food); Near(49.5, world.Animals.Single().Satiety);
    await Steps(world, 2); Near(48.5, world.Animals.Single().Satiety); await world.StepAsync(); Near(68, world.Animals.Single().Satiety);
    await world.StepAsync(); Near(67.5, world.Animals.Single().Satiety);
    using var instant = World(Config() with { Sources = [Food() with { ConsumptionDurationSeconds = 0 }] });
    instant.AssignPlan(instant.Animals.Single().Id, new ConsumeFoodRequest(instant.Sources[0].Id)); await Steps(instant, 2);
    Near(70, instant.Animals.Single().Satiety); Equal(0, instant.Sources[0].Food);
}
static async Task AbortConsumption()
{
    using var world = World(Config() with { Sources = [Food()] }); var id = world.Animals.Single().Id;
    world.AssignPlan(id, new ConsumeFoodRequest(world.Sources[0].Id)); await world.StepAsync(); world.AbortPlan(id); world.AbortPlan(id);
    Equal(1, world.Sources[0].Food); Near(50, world.Animals.Single().Satiety);
    using var full = World(Config() with { Sources = [Food() with { Capacity = 1, ProductionIntervalSeconds = .5 }] });
    id = full.Animals.Single().Id; full.AssignPlan(id, new ConsumeFoodRequest(full.Sources[0].Id)); await full.StepAsync(); full.RemoveAnimal(id);
    Equal(1, full.Sources[0].Food); Equal(0, full.Animals.Count); await full.StepAsync(); Equal(0, full.LivingAnimals);
}
static async Task Plans()
{
    using var world = World(Config() with { TickSeconds = 1, Sources = [Food() with { Position = new(4, 1) }], Species = [Species() with { MovementSpeed = 1 }] });
    var id = world.Animals.Single().Id; var calls = 0;
    world.SetController(id, new Controller((_, _) => { calls++; return ValueTask.FromResult(calls == 1
        ? Decision<EcosystemActorContext>.Replace(new MoveToRequest(new(4, 1),MovementMode.Forage), new ConsumeFoodRequest(world.Sources[0].Id), new WaitRequest(1))
        : Decision<EcosystemActorContext>.Keep()); }));
    await Steps(world, 6); Near(4, world.Animals.Single().Position.X); Near(70, world.Animals.Single().Satiety); Equal(1, calls); Equal("Completed", Actor(world, id).PlanStatus);
    using var failed = World(Config() with { Sources = [Food() with { InitialFood = 0 }] }); id = failed.Animals.Single().Id;
    failed.AssignPlan(id, new ConsumeFoodRequest(failed.Sources[0].Id), new WaitRequest(20)); await failed.StepAsync();
    Equal("Failed", Actor(failed, id).PlanStatus); Equal(0, Actor(failed, id).RemainingPlan.Count);
}
static async Task Death()
{
    using var world = World(Config() with { DecisionPolicy = DecisionTimingPolicy.Asynchronous, Sources = [Food()],
        Species = [Species() with { InitialSatiety = 1, BasalEnergyPerSecond = 2 }] });
    var id = world.Animals.Single().Id; world.AssignPlan(id, new ConsumeFoodRequest(world.Sources[0].Id));
    var gate = new Gate(); world.SetController(id, gate); var agent = world.Actor(id); await world.StepAsync();
    Equal(0, world.LivingAnimals); Equal(0, world.Animals.Count); Equal(1, world.Sources[0].Food);
    Check(!agent.DecisionPending); Equal(PlanStatus.Aborted, agent.Execution.Status); Check(gate.Token.IsCancellationRequested);
    Equal("Starvation", Actor(world, id).DeathCause!.ToString());
    gate.Result.SetResult(Decision<EcosystemActorContext>.Replace(new WaitRequest(100))); await Steps(world, 20);
    Equal(0, world.LivingAnimals); Equal(0L, agent.ResultsApplied); Check(!Actor(world, id).HasPlan);
}
static async Task Aging()
{
    using var world = World(Config() with { Sources = [Food()], Species = [Species() with {
        MaximumLifespanSeconds = 1, ReproductionEnabled = true, MinimumReproductiveAgeSeconds = 1,
        InitialSatiety = 90, ReproductionSatietyThreshold = 60 }] });
    var id = world.Animals.Single().Id; world.AssignPlan(id, new ConsumeFoodRequest(world.Sources[0].Id)); await Steps(world, 2);
    Equal(0, world.LivingAnimals); Near(1, Actor(world, id).AgeSeconds); Equal("OldAge", Actor(world, id).DeathCause!.ToString());
    Equal(1, world.Sources[0].Food); Equal(0, world.Observe().Animals.Count); await Steps(world, 10); Near(1, Actor(world, id).AgeSeconds);
}
static async Task Reproduction()
{
    var species = Species() with { ReproductionEnabled = true, MinimumReproductiveAgeSeconds = 1,
        ReproductionCooldownSeconds = 1, ReproductionSatietyThreshold = 60, InitialSatiety = 90,
        ReproductionEnergyCost = 30, OffspringInitialSatiety = 25 };
    using var world = World(Config() with { Species = [species] }); var parentId = world.Animals.Single().Id;
    await world.StepAsync(); Equal(1, world.LivingAnimals); await world.StepAsync(); Equal(2, world.LivingAnimals);
    var newborn = world.Animals.Single(a => a.Id != parentId); var childId = newborn.Id;
    Near(0, Actor(world, childId).AgeSeconds); Near(25, newborn.Satiety); Near(60, world.Animals.Single(a => a.Id == parentId).Satiety);
    Check(world.Bounds.Contains(newborn.Position)); Check(newborn.Position.DistanceTo(world.Animals.Single(a => a.Id == parentId).Position) <= 2);
    Equal(species.Name, Actor(world, childId).Species); Equal(0L, Actor(world, childId).DecisionRequests); Check(!Actor(world, childId).HasPlan);
    Near(1, Actor(world, parentId).ReproductionCooldownRemaining); await Steps(world, 4); Equal(2, world.LivingAnimals);
    Equal(2, world.Observe().Animals.Select(a => a.Id).Distinct().Count());
    using var immature = World(Config() with { Species = [species with { MinimumReproductiveAgeSeconds = 10 }] }); await Steps(immature, 4); Equal(1, immature.LivingAnimals);
    using var threshold = World(Config() with { Species = [species with { InitialSatiety = 60 }] }); await Steps(threshold, 4); Equal(1, threshold.LivingAnimals);
    using var noEnergy = World(Config() with { Species = [species with { InitialSatiety = 20, ReproductionSatietyThreshold = 10 }] }); await Steps(noEnergy, 4); Equal(1, noEnergy.LivingAnimals);
    using var replacement = World(Config() with { Species = [species with { ReproductionSatietyThreshold = 20 }] });
    parentId = replacement.Animals.Single().Id; await Steps(replacement, 2);
    var removedId = replacement.Animals.Single(a => a.Id != parentId).Id; replacement.RemoveAnimal(removedId);
    await Steps(replacement, 2); Equal(2, replacement.LivingAnimals);
    Check(replacement.Animals.Single(a => a.Id != parentId).Id > removedId);
    using var fullCost = World(Config() with { Species = [species with {
        InitialSatiety = 30, ReproductionSatietyThreshold = 20 }] });
    parentId = fullCost.Animals.Single().Id; await Steps(fullCost, 2);
    Equal(1, fullCost.LivingAnimals); Equal(1, fullCost.TotalBirths); Equal(1, fullCost.DeadAnimals);
    Near(25, fullCost.Animals.Single().Satiety); Near(0, Actor(fullCost, parentId).Satiety);
    Equal("Starvation", Actor(fullCost, parentId).DeathCause!.ToString());
}
static async Task PopulationLimit()
{
    using var world = World(Config() with { PopulationLimit = 2, Species = [Species() with {
        InitialPopulation = 2, InitialSatiety = 90, ReproductionEnabled = true, MinimumReproductiveAgeSeconds = 0,
        ReproductionSatietyThreshold = 60 }] });
    Check(world.PopulationLimitReached); Equal(0L, world.PopulationLimitBlocks);
    await Steps(world, 3); Equal(2, world.LivingAnimals); Equal(6L, world.PopulationLimitBlocks);
    foreach (var animal in world.Animals) Near(90, animal.Satiety);
}
static async Task Contention()
{
    async Task<int> Winner(int seed)
    {
        using var world = World(Config() with { Seed = seed, Sources = [Food()], Species = [Species() with { InitialPopulation = 2 }] });
        foreach (var animal in world.Animals) world.AssignPlan(animal.Id, new ConsumeFoodRequest(world.Sources[0].Id));
        await world.StepAsync(); Equal(0, world.Sources[0].Food);
        var winner = world.Observe().Animals.Single(a => a.CurrentActivity!.Status == "Running").Id;
        await Steps(world, 3); Equal(1, world.Animals.Count(a => a.Satiety == 70)); Equal(1, world.Animals.Count(a => a.Satiety == 50));
        return winner;
    }
    var winners = new HashSet<int>();
    for (var seed = 0; seed < 12; seed++) { var winner = await Winner(seed); Equal(winner, await Winner(seed)); winners.Add(winner); }
    Equal(2, winners.Count);
}
static async Task Intervals()
{
    foreach (var dt in new[] { .1, .25 })
    {
        using var world = World(Config() with { TickSeconds = dt, Species = [Species() with { DecisionIntervalSeconds = 1 }] });
        var id = world.Animals.Single().Id; var calls = 0; world.AssignPlan(id, new WaitRequest(100));
        world.SetController(id, new Controller((_, _) => { calls++; return ValueTask.FromResult(Decision<EcosystemActorContext>.Keep()); }));
        await Steps(world, (int)(3 / dt) + 1); Equal(4, calls);
    }
}
static async Task Scheduled()
{
    async Task<double> Run(bool early)
    {
        using var world = World(Config() with { TickSeconds = .1, DecisionPolicy = DecisionTimingPolicy.Scheduled, DecisionLatencySeconds = .4 });
        var id = world.Animals.Single().Id; world.AssignPlan(id, new WaitRequest(100)); await Steps(world, 2);
        var gate = new Gate(); world.SetController(id, gate); Check(world.TryStep());
        if (early) gate.Result.SetResult(Decision<EcosystemActorContext>.Keep());
        while (world.Clock.Tick < 6) Check(world.TryStep()); Near(.6, Actor(world, id).DecisionApplyAt!.Value);
        if (!early) { Check(!world.TryStep()); Equal(6L, world.Clock.Tick); gate.Result.SetResult(Decision<EcosystemActorContext>.Keep()); }
        await world.StepAsync(); Near(.6, Actor(world, id).LastDecisionAppliedAt!.Value); return world.Animals.Single().Satiety;
    }
    Near(await Run(true), await Run(false));
}
static async Task Asynchronous()
{
    using var world = World(Config() with { TickSeconds = 1, DecisionPolicy = DecisionTimingPolicy.Asynchronous,
        Species = [Species() with { BasalEnergyPerSecond = 1 }] });
    var id = world.Animals.Single().Id; world.AssignPlan(id, new WaitRequest(100)); var gate = new Gate(); world.SetController(id, gate);
    await Steps(world, 5); Equal(5L, world.Clock.Tick); Near(45, world.Animals.Single().Satiety); Near(5, Actor(world, id).CurrentActivity!.ElapsedSeconds); Equal(1, gate.Calls);
    gate.Result.SetResult(Decision<EcosystemActorContext>.Keep()); await Ready(world, id); await world.StepAsync(); Near(5, Actor(world, id).LastDecisionAppliedAt!.Value);
    var stale = new Gate(); world.SetController(id, stale); await world.StepAsync(); world.AssignPlan(id, new WaitRequest(42));
    stale.Result.SetResult(Decision<EcosystemActorContext>.Replace(new MoveToRequest(new(20, 1),MovementMode.Forage))); await world.StepAsync();
    Equal("Wait", Actor(world, id).CurrentActivity!.Name); Near(42, Actor(world, id).CurrentActivity!.DurationSeconds!.Value);
}
static string Snapshot(EcosystemSimulation world) => JsonSerializer.Serialize(new {
    world.Clock.Tick, Sources = world.Observe().Sources,
    Animals = world.Observe().Animals.Select(a => new { a.Id, a.X, a.Y, a.Satiety, a.AgeSeconds, a.IsAlive, a.DeathCause,
        a.CurrentActivity, a.RemainingPlan, a.PlanStatus, a.DecisionRequests, a.DecisionsApplied, a.LastDecisionAppliedAt })
});
static async Task Failures()
{
    using var immediate = World(Config() with { Species = [Species() with { DecisionIntervalSeconds = 2 }] });
    var id = immediate.Animals.Single().Id; immediate.AssignPlan(id, new WaitRequest(20)); var calls = 0;
    immediate.SetController(id, new Controller((_, _) => { calls++; throw new InvalidOperationException("failed immediately"); }));
    await Steps(immediate, 3); Equal(1, calls); Check(Actor(immediate, id).DecisionError is not null); Near(1.5, Actor(immediate, id).CurrentActivity!.ElapsedSeconds);
    using var delayed = World(Config()); id = delayed.Animals.Single().Id; delayed.AssignPlan(id, new WaitRequest(20));
    var gate = new Gate(); delayed.SetController(id, gate); Check(!delayed.TryStep());
    gate.Result.SetException(new Exception("failed asynchronously")); await delayed.StepAsync();
    Check(!delayed.IsWaitingForDecisions); Check(Actor(delayed, id).HasPlan);
    using var cancelled = World(Config()); id = cancelled.Animals.Single().Id;
    cancelled.SetController(id, new Controller((_, _) => new(Task.FromCanceled<Decision<EcosystemActorContext>>(new CancellationToken(true)))));
    await cancelled.StepAsync(); Check(!cancelled.IsWaitingForDecisions); Check(Actor(cancelled, id).DecisionError is not null);
}
static async Task Determinism()
{
    foreach (var policy in new[] { DecisionTimingPolicy.Synchronous, DecisionTimingPolicy.Scheduled })
    {
        var config = Config() with { TickSeconds = .2, DecisionPolicy = policy, DecisionLatencySeconds = .6, IndividualVariation = .1,
            Sources = [Food() with { ProductionIntervalSeconds = 1, ProductionVariationSeconds = .4 }],
            Species = [Species() with { InitialPopulation = 3, MaximumLifespanSeconds = 8, InitialSatiety = 90,
                ReproductionEnabled = true, MinimumReproductiveAgeSeconds = 1, ReproductionCooldownSeconds = 2, ReproductionSatietyThreshold = 60 }] };
        using var fast = World(config, automate: true); using var delayed = World(config, automate: true);
        foreach (var animal in delayed.Animals) delayed.SetController(animal.Id, new YieldingController());
        for (var i = 0; i < 80; i++) { await fast.StepAsync(); await delayed.StepAsync(); Equal(Snapshot(fast), Snapshot(delayed)); }
    }
}
static Task Variation()
{
    var species = Species() with { InitialPopulation = 8, BasalEnergyPerSecond = 2, MaximumLifespanSeconds = 100 };
    var config = Config() with { Species = [species], IndividualVariation = .1 };
    using var first = World(config); using var second = World(config);
    Equal(JsonSerializer.Serialize(first.Observe().Animals), JsonSerializer.Serialize(second.Observe().Animals));
    foreach (var animal in first.Animals)
    {
        Check(animal.Speed >= species.MovementSpeed * .9 && animal.Speed <= species.MovementSpeed * 1.1);
        Check(animal.BasalEnergyPerSecond >= 1.8 && animal.BasalEnergyPerSecond <= 2.2);
        Check(animal.MaximumLifespanSeconds >= 90 && animal.MaximumLifespanSeconds <= 110);
    }
    Check(first.Animals.Select(a => a.Speed).Distinct().Count() > 1);
    using var disabled = World(config with { IndividualVariation = 0 });
    foreach (var animal in disabled.Animals) Near(species.MovementSpeed, animal.Speed);
    return Task.CompletedTask;
}
static async Task ProductionAndHistory()
{
    using var world = World(Config() with { TickSeconds = .25, HistoryIntervalSeconds = 1, HistoryCapacity = 3,
        Species = [Species() with { InitialPopulation = 0 }], Sources = [Food() with { InitialFood = 0, ProductionIntervalSeconds = .75 }] });
    await Steps(world, 2); Equal(0, world.Sources[0].Food); await world.StepAsync(); Equal(1, world.Sources[0].Food);
    await Steps(world, 13); Equal(2, world.Sources[0].Food); Check(world.Sources[0].NextProductionAt > world.Clock.SimulatedSeconds);
    Equal(3, world.History.Count); Near(2, world.History[0].SimulatedSeconds); Near(4, world.History[^1].SimulatedSeconds);
}
static Task Validation()
{
    Reject(() => new EcosystemSimulation(Config() with { TickSeconds = 0 }));
    Reject(() => new EcosystemSimulation(Config() with { Species = [Species() with { ReproductionEnergyCost = 20, OffspringInitialSatiety = 25 }] }));
    Reject(() => new EcosystemSimulation(Config() with { Sources = [Food() with { Position = new(-1, 0) }] }));
    Reject(() => new EcosystemSimulation(Config() with { Sources = [Food() with { ProductionVariationSeconds = 1000 }] }));
    Reject(() => new EcosystemSimulation(Config() with { PopulationLimit = 1, Species = [Species() with { InitialPopulation = 2 }] }));
    Reject(() => new EcosystemSimulation(Config() with { Species = [Species() with { DecisionIntervalSeconds = double.NaN }] }));
    return Task.CompletedTask;
}
static async Task Session()
{
    using var session = new SimulationSession<EcosystemSimulation>(() => World(Config())); var old = session.Simulation;
    var id = old.Animals.Single().Id; var gate = new Gate(); old.SetController(id, gate); session.Step();
    Check(session.StepPending && !session.IsRunning); Equal(0L, old.Clock.Tick); Check(!session.Pump()); Equal(1, gate.Calls);
    gate.Result.SetResult(Decision<EcosystemActorContext>.Keep()); await Ready(old, id); Check(session.Pump()); Check(!session.StepPending); Equal(1L, old.Clock.Tick);
    var obsolete = new Gate(); old.SetController(id, obsolete); session.Step(); var generation = old.Generation; session.Reset();
    Check(session.Simulation.Generation != generation); Check(obsolete.Token.IsCancellationRequested);
    obsolete.Result.SetResult(Decision<EcosystemActorContext>.Replace(new WaitRequest(30))); await Task.Yield(); Equal(0L, session.Simulation.Clock.Tick);
    session.Pause(); Check(!session.Pump()); Reject(() => session.SetSpeed(double.NaN));
}
sealed class Controller(Func<WorldObservation, DecisionRequestInfo, ValueTask<Decision<EcosystemActorContext>>> decide) : IController<WorldObservation, EcosystemActorContext>
{
    public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request, CancellationToken token) => decide(observation, request);
}
sealed class Gate : IController<WorldObservation, EcosystemActorContext>
{
    public TaskCompletionSource<Decision<EcosystemActorContext>> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Calls { get; private set; }
    public CancellationToken Token { get; private set; }
    public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request, CancellationToken token)
    {
        Calls++; Token = token; return Calls == 1 ? new(Result.Task) : ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());
    }
}
sealed class YieldingController : IController<WorldObservation, EcosystemActorContext>
{
    private readonly ForagingController inner = new();
    public async ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request, CancellationToken token)
    {
        await Task.Yield(); return await inner.DecideAsync(observation, request, token);
    }
}
sealed class Counters { public int Starts, Completes, Aborts; }
sealed class Probe(Counters counters, bool continueRunning) : Activity<Counters>("Probe")
{
    protected override ActivityOutcome OnStart(Counters context) { counters.Starts++; return ActivityOutcome.Continue; }
    protected override ActivityOutcome OnTick(Counters context, double seconds) => continueRunning ? ActivityOutcome.Continue : ActivityOutcome.Complete;
    protected override void OnComplete(Counters context) => counters.Completes++;
    protected override void OnAbort(Counters context) => counters.Aborts++;
}
