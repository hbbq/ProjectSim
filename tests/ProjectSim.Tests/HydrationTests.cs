using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;
using ProjectSim.Mechanisms;

internal static class HydrationTests
{
    private static SpeciesDefinition Species() => new()
    {
        InitialPopulation = 1, InitialSatiety = 80, MaxSatiety = 100, HungerThreshold = 60,
        MovementSpeed = 2, BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0,
        ReproductionEnabled = false, DecisionIntervalSeconds = .5, MaximumLifespanSeconds = 10000,
        Hydration = new() { InitialHydration = 80, BasalWaterPerSecond = 0, WaterPerMeter = 0 }
    };

    private static EcosystemConfig Config() => new()
    {
        Width = 30, Height = 20, TickSeconds = .5, IndividualVariation = 0, Sources = [],
        Species = [Species()], WaterSources = [new() { Position = new(1,1) }]
    };

    public static async Task ConsumptionAndMovement()
    {
        using var world = new EcosystemSimulation(Config() with { Species = [Species() with
        {
            DecisionIntervalSeconds = 100,
            Hydration = Species().Hydration with { BasalWaterPerSecond = 2, WaterPerMeter = 3 }
        }] }, [new(1,1)]);
        var animal = world.Animals.Single();
        world.AssignPlan(animal.Id, new MoveToRequest(new(11,1), MovementMode.Run));
        await world.StepAsync();
        Near(2.5, animal.Position.X);
        Near(80 - 1 - 1.5 * 3 * 1.5, animal.Hydration);
        var reserve = animal.Hydration;
        world.AssignPlan(animal.Id, new MoveToRequest(new(2.6,1), MovementMode.Flee));
        await world.StepAsync();
        Near(2.6, animal.Position.X);
        Near(reserve - 1 - .1 * 3 * 2, animal.Hydration);
        Near(80, animal.Satiety);
        var snapshot = world.Observe().Animals.Single();
        Near(animal.Hydration, snapshot.Hydration);
        Equal(animal.Species.Hydration, snapshot.HydrationSettings);
    }

    public static async Task MealsAndAbort()
    {
        foreach (var (type, hydration) in new[] { (FoodType.Apple, 8d), (FoodType.Berry, 12d) })
        {
            var config = Config() with
            {
                Species = [Species() with { CompatibleFoodTypes = [type], DecisionIntervalSeconds = 100 }],
                Sources = [new()
                {
                    Kind = type == FoodType.Apple ? FoodSourceKind.AppleTree : FoodSourceKind.BerryBush,
                    FoodType = type, Position = new(1,1), InitialFood = 1, Capacity = 1,
                    ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = 2,
                    EnergyPerUnit = 10, HydrationPerUnit = hydration
                }]
            };
            using var world = new EcosystemSimulation(config, [new(1,1)]);
            var animal = world.Animals.Single();
            world.AssignPlan(animal.Id, new ConsumeFoodRequest(world.Sources.Single().Id));
            await world.StepAsync();
            Near(80, animal.Hydration);
            Near(80, animal.Satiety);
            Equal(0, world.Sources.Single().Food);
            world.AbortPlan(animal.Id);
            world.AbortPlan(animal.Id);
            Near(80, animal.Hydration);
            Equal(1, world.Sources.Single().Food);
            world.AssignPlan(animal.Id, new ConsumeFoodRequest(world.Sources.Single().Id), new WaitRequest(100));
            await Steps(world, 4);
            Near(80 + hydration, animal.Hydration);
            Near(90, animal.Satiety);
            await world.StepAsync();
            Near(80 + hydration, animal.Hydration);
            Equal(0, world.Sources.Single().Food);
        }
    }

    public static async Task DrinkingAndPersistence()
    {
        using var world = new EcosystemSimulation(Config() with { Species = [Species() with { DecisionIntervalSeconds = 100 }] }, [new(1,1)]);
        var animal = world.Animals.Single();
        world.AssignPlan(animal.Id, new DrinkRequest(int.MaxValue));
        await world.StepAsync();
        Equal("Failed", State(world, animal.Id).PlanStatus);
        Near(80, animal.Hydration);
        var source = world.WaterSources.Single();
        world.AssignPlan(animal.Id, new DrinkRequest(source.Id), new WaitRequest(100));
        await world.StepAsync();
        Near(80, animal.Hydration);
        var save = RoundTrip(world.CaptureCheckpoint());
        using var restored = EcosystemSimulation.RestoreCheckpoint(save);
        Equal(source.Id, restored.WaterSources.Single().Id);
        Equal(source.Position, restored.WaterSources.Single().Position);
        Near(80, restored.Animals.Single().Hydration);
        Equal("Drink", State(restored, animal.Id).CurrentActivity!.Name);
        Near(.5, State(restored, animal.Id).CurrentActivity!.ElapsedSeconds);
        Near(8, restored.WaterSources.Single().Config.DrinkingDurationSeconds);
        Near(100, restored.WaterSources.Single().Config.HydrationPerDrink);
        await Steps(restored, 14);
        Near(80, restored.Animals.Single().Hydration);
        Equal(0L, restored.Statistics.CompletedDrinks);
        await restored.StepAsync();
        Near(100, restored.Animals.Single().Hydration);
        Equal(1L, restored.Statistics.CompletedDrinks);
        await restored.StepAsync();
        Near(100, restored.Animals.Single().Hydration);
        Equal(1L, restored.Statistics.CompletedDrinks);

        using var outOfRange = new EcosystemSimulation(Config(), [new(10,1)]);
        var distant = outOfRange.Animals.Single();
        outOfRange.AssignPlan(distant.Id, new DrinkRequest(outOfRange.WaterSources.Single().Id));
        await outOfRange.StepAsync();
        Equal("Failed", State(outOfRange, distant.Id).PlanStatus);
        Near(80, distant.Hydration);

        // The completion boundary rechecks eligibility and range even after a valid start.
        var context = new EcosystemActorContext(world, animal);
        var drink = new DrinkActivity(source.Id);
        drink.Start(context);
        var move = new MoveToActivity(new MoveToRequest(new(10,1), MovementMode.Forage));
        move.Start(context);
        move.Tick(context, 4);
        drink.Tick(context, 8);
        Equal(ActivityStatus.Failed, drink.Status);
        Near(80, animal.Hydration);
        Equal(0L, world.Statistics.CompletedDrinks);
        var ineligible = new DrinkActivity(source.Id);
        ineligible.Start(new(world, source));
        Equal(ActivityStatus.Failed, ineligible.Status);
    }

    public static async Task DehydrationAndOffspring()
    {
        var config = Config() with
        {
            Carcass = new(),
            Sources = [new() { Position = new(1,1), InitialFood = 1, ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = 10 }],
            Species = [Species() with { DecisionIntervalSeconds = 100, Hydration = Species().Hydration with { InitialHydration = .5, BasalWaterPerSecond = 2 } }]
        };
        using var world = new EcosystemSimulation(config, [new(1,1)]);
        var id = world.Animals.Single().Id;
        world.AssignPlan(id, new ConsumeFoodRequest(world.Sources.Single().Id));
        await world.StepAsync();
        Equal(0, world.LivingAnimals);
        Equal(1, world.Statistics.DehydrationDeaths);
        Equal(1, world.DeadAnimals);
        Equal(1, world.Carcasses.Count);
        Equal(1, world.Sources.Single().Food);
        var dead = State(world, id);
        Near(0, dead.Hydration);
        Equal<DeathCause?>(DeathCause.Dehydration, dead.DeathCause);
        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
        Equal(1, restored.Statistics.DehydrationDeaths);
        Equal(1, restored.Carcasses.Count);

        using var reproducing = new EcosystemSimulation(Config() with { Species = [Species() with
        {
            ReproductionEnabled = true, MinimumReproductiveAgeSeconds = .5, ReproductionCooldownSeconds = 50,
            ReproductionSatietyThreshold = 70, ReproductionEnergyCost = 30, OffspringInitialSatiety = 25,
            Hydration = Species().Hydration with { OffspringInitialHydration = 37 }
        }] }, [new(1,1)]);
        reproducing.AssignPlan(reproducing.Animals.Single().Id, new WaitRequest(100));
        await reproducing.StepAsync();
        Near(37, reproducing.Animals.Single(a => a.Origin == AnimalOrigin.NaturalBirth).Hydration);
    }

    public static async Task PerceptionSearchAndUrgency()
    {
        using var searching = new EcosystemSimulation(Config() with
        {
            WaterSources = [new() { Position = new(25,15) }],
            Species = [Species() with { Hydration = Species().Hydration with { InitialHydration = 20, DetectionRange = 1 } }]
        }, [new(1,1)]);
        var animal = searching.Animals.Single();
        Equal(0, searching.ObserveForAnimal(animal.Id).WaterSources.Count);
        Equal(1, searching.Observe().WaterSources.Count);
        await searching.StepAsync();
        var first = State(searching, animal.Id);
        Equal(AnimalBehavior.SearchForWater, first.Behavior);
        Equal("MoveTo", first.Activity);
        Equal(MovementMode.Forage, first.CurrentActivity!.MovementMode);
        Check(first.TargetSourceId is null, "Search exposed a hidden water identity");
        await searching.StepAsync();
        var next = State(searching, animal.Id);
        Equal(first.BehaviorDestination, next.BehaviorDestination);
        Check(next.Position != first.Position && next.CurrentActivity!.ElapsedSeconds > first.CurrentActivity.ElapsedSeconds,
            "Water search should retain movement progress across decisions");
        using var searchRestored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(searching.CaptureCheckpoint()));
        Equal(next.BehaviorDestination, State(searchRestored, animal.Id).BehaviorDestination);
        Equal(AnimalBehavior.SearchForWater, State(searchRestored, animal.Id).Behavior);

        foreach (var (satiety, hydration, expected) in new[]
        {
            (40d, 10d, AnimalBehavior.SeekWater), (10d, 30d, AnimalBehavior.Forage),
            (80d, 10d, AnimalBehavior.SeekWater)
        })
        {
            using var world = new EcosystemSimulation(Config() with
            {
                Sources = [new() { Position = new(1,1), InitialFood = 2, ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = 4 }],
                Species = [Species() with { InitialSatiety = satiety, Hydration = Species().Hydration with { InitialHydration = hydration } }]
            }, [new(1,1)]);
            var subject = world.Animals.Single();
            var observation = world.ObserveForAnimal(subject.Id);
            Equal(1, observation.WaterSources.Count);
            Check(observation.Animals.Single().DetectedEntities!.Any(d => d.Kind == DetectionKind.WaterSource), "Water detection absent");
            await world.StepAsync();
            Equal(expected, State(world, subject.Id).Behavior);
            Equal(expected == AnimalBehavior.SeekWater ? "Drink" : "ConsumeFood", State(world, subject.Id).Activity);
            await world.StepAsync();
            Near(1, State(world, subject.Id).CurrentActivity!.ElapsedSeconds);
        }
    }

    public static async Task FleeInterruptsDrinking()
    {
        var predator = PredatorSettings.SpeciesC with
        {
            InitialPopulation = 1, InitialSatiety = 250, MovementSpeed = 20, BasalEnergyPerSecond = 0,
            MovementEnergyPerMeter = 0, ReproductionEnabled = false, DecisionIntervalSeconds = 100,
            Hydration = Species().Hydration,
            Predator = PredatorSettings.SpeciesC.Predator! with { PreySpecies = Array.AsReadOnly(new[] { "Species A" }) }
        };
        using var world = new EcosystemSimulation(Config() with
        {
            Carcass = new(), WaterSources = [new() { Position = new(1,1), DrinkingDurationSeconds = 10 }],
            Species = [Species() with { Hydration = Species().Hydration with { InitialHydration = 10 } }, predator]
        }, [new(1,1), new(15,1)]);
        var prey = world.Animals[0].Id;
        var hunter = world.Animals[1].Id;
        world.AssignPlan(hunter, new WaitRequest(100));
        await world.StepAsync();
        Equal("Drink", State(world, prey).Activity);
        world.AssignPlan(hunter, new MoveToRequest(new(4,1), MovementMode.Forage));
        await Steps(world, 2);
        Equal(AnimalBehavior.Flee, State(world, prey).Behavior);
        Equal(MovementMode.Flee, State(world, prey).CurrentActivity!.MovementMode);
        Near(10, State(world, prey).Hydration);
        Equal(0L, world.Statistics.CompletedDrinks);
    }

    public static async Task DeathCarcasses()
    {
        foreach (var (cause, expectedFood) in new[]
        {
            (DeathCause.Starvation, 5), (DeathCause.Dehydration, 9), (DeathCause.OldAge, 9)
        })
        {
            var species = Species() with
            {
                DecisionIntervalSeconds = 100, CarcassMeatUnits = 12,
                InitialSatiety = cause == DeathCause.Starvation ? .5 : 80,
                BasalEnergyPerSecond = cause == DeathCause.Starvation ? 2 : 0,
                MaximumLifespanSeconds = cause == DeathCause.OldAge ? .5 : 10000,
                Hydration = Species().Hydration with
                {
                    InitialHydration = cause == DeathCause.Dehydration ? .5 : 80,
                    BasalWaterPerSecond = cause == DeathCause.Dehydration ? 2 : 0
                }
            };
            using var world = new EcosystemSimulation(Config() with
            {
                Species = [species],
                Sources = [new() { Position = new(1,1), InitialFood = 1, ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = 10 }]
            }, [new(1,1)]);
            var animal = world.Animals.Single();
            world.AssignPlan(animal.Id, new ConsumeFoodRequest(world.Sources.Single().Id));
            await world.StepAsync();
            var carcass = world.Carcasses.Single();
            Equal<int?>(animal.Id, carcass.AnimalId);
            Equal(species.Name, carcass.Species);
            Equal<DeathCause?>(cause, carcass.DeathCause);
            Equal(expectedFood, carcass.Food);
            Equal(expectedFood, carcass.Capacity);
            Equal(animal.Position, carcass.Position);
            Equal(1, world.DeadAnimals);
            Equal(1, world.Sources.Single().Food);
            Check(world.Animals.All(a => a.Id != animal.Id), "Dead animal remains in active collection");
            Check(world.Observe().Animals.All(a => a.Id != animal.Id), "Detailed observation renders a dead animal");
            Check(world.ObserveLiving().Animals.All(a => a.Id != animal.Id), "Aquarium observation renders a dead animal");
            var visible = world.Observe().Sources.Single(s => s.Id == carcass.Id);
            Equal<int?>(animal.Id, visible.AnimalId);
            Equal(species.Name, visible.Species);
            Equal<DeathCause?>(cause, visible.DeathCause);
            await Steps(world, 3);
            Equal(1, world.Carcasses.Count);
            Equal(1, world.DeadAnimals);
            using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
            Equal(carcass.Id, restored.Carcasses.Single().Id);
            Equal<int?>(animal.Id, restored.Carcasses.Single().AnimalId);
            Equal<DeathCause?>(cause, restored.Carcasses.Single().DeathCause);
        }

        using var modified = new EcosystemSimulation(Config() with
        {
            Carcass = new() { OldAgeMeatMultiplier = .5 },
            Species = [Species() with { MaximumLifespanSeconds = .5, CarcassMeatUnits = 10 }]
        }, [new(1,1)]);
        await modified.StepAsync();
        Equal(5, modified.Carcasses.Single().Food);
    }
    public static async Task WaterMigration()
    {
        var config = Config() with
        {
            Width = 64, Height = 48, WaterSources = [],
            DecisionPolicy = DecisionTimingPolicy.Asynchronous, RequireAsynchronousDecisions = true,
            Species = [Species() with { InitialPopulation = 2, DecisionIntervalSeconds = 100 },
                Species() with { Name = "Species B", DecisionIntervalSeconds = 100 },
                PredatorSettings.SpeciesC with { InitialPopulation = 1, DecisionIntervalSeconds = 100 }],
            Sources = [new() { Position = new(1,1), InitialFood = 2, ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = 10 }],
            Spawners = [new() { Species = "Species A", Position = new(8,8), MinimumPopulation = 1 }],
            Carcass = new()
        };
        using var original = new EcosystemSimulation(config, [new(1,1),new(3,1),new(10,10),new(20,20)]);
        var saved = original.CaptureCheckpoint();
        var dyingId = original.Animals[1].Id;
        saved = saved with { Animals = saved.Animals.Select(a => a.Id == dyingId ? a with { Satiety = .5, BasalEnergyPerSecond = 2 } : a).ToArray() };
        using var world = EcosystemSimulation.RestoreCheckpoint(RoundTrip(saved));
        var eater = world.Animals[0].Id;
        var walker = world.Animals[2].Id;
        world.AssignPlan(eater, new ConsumeFoodRequest(world.Sources[0].Id));
        world.AssignPlan(dyingId, new WaitRequest(100));
        world.AssignPlan(walker, new MoveToRequest(new(15,10), MovementMode.Wander));
        world.AssignPlan(world.Animals[3].Id, new WaitRequest(100));
        await world.StepAsync();
        var before = RoundTrip(world.CaptureCheckpoint());
        var after = ForeverWorldWater.Introduce(before).Checkpoint;
        Equal(before.Tick, after.Tick);
        Equal(before.SimulatedSeconds, after.SimulatedSeconds);
        Equal(before.WorldRandomState, after.WorldRandomState);
        Equal(before.ExecutionRandomState, after.ExecutionRandomState);
        Equal(before.NextHistoryAt, after.NextHistoryAt);
        Equal(before.LastAllocatedEntityId + 4, after.LastAllocatedEntityId);
        Check(before.Sources.SequenceEqual(after.Sources), "Water migration changed plant stock or deadlines");
        Check(before.Spawners.SequenceEqual(after.Spawners), "Water migration changed spawners");
        Check(before.Carcasses!.SequenceEqual(after.Carcasses!), "Water migration changed carcasses");
        Check(before.History.SequenceEqual(after.History) && before.Events.SequenceEqual(after.Events), "Water migration changed retained history");
        foreach (var animal in before.Animals)
        {
            var migrated = after.Animals.Single(a => a.Id == animal.Id);
            Equal(animal, migrated with { Hydration = animal.Hydration });
            Near(100, migrated.Hydration);
        }
        foreach (var species in before.Config.Species)
        {
            var migrated = after.Config.Species.Single(s => s.Name == species.Name);
            Equal(species, migrated with { Hydration = species.Hydration, MovementModes = species.MovementModes });
        }
        Check(after.WaterSources!.Select(w => w.Id).SequenceEqual(Enumerable.Range(before.LastAllocatedEntityId + 1, 4)),
            "Water migration must allocate unique identities after all existing entities");
        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(after));
        Equal(4, restored.WaterSources.Count);
        Equal(DecisionTimingPolicy.Asynchronous, restored.Actor(eater).Settings.Policy);
        Equal(true, restored.Config.RequireAsynchronousDecisions);
        Equal("ConsumeFood", State(restored, eater).Activity);
        Near(.5, State(restored, eater).CurrentActivity!.ElapsedSeconds);
        Equal("MoveTo", State(restored, walker).Activity);
        Near(.5, State(restored, walker).CurrentActivity!.ElapsedSeconds);
        await restored.StepAsync();
        Equal(before.Tick + 1, restored.Clock.Tick);
    }
    private static EcosystemCheckpoint RoundTrip(EcosystemCheckpoint state)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        return JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(state, options), options)!;
    }
    private static AnimalState State(EcosystemSimulation world, int id) => world.Observe().Animals.Concat(world.HistoricAnimals).Single(a => a.Id == id);
    private static async Task Steps(EcosystemSimulation world, int count) { for (var i = 0; i < count; i++) await world.StepAsync(); }
    private static void Equal<T>(T expected, T actual) => Check(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected {expected}, got {actual}");
    private static void Near(double expected, double actual) => Check(double.IsFinite(actual) && Math.Abs(expected - actual) < 1e-8, $"Expected {expected}, got {actual}");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
