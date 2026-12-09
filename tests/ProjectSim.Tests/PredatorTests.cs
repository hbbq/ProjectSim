using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;
using ProjectSim.Experiments;

internal static class PredatorTests
{
    private static SpeciesDefinition Prey(int count = 1) => new()
    {
        InitialPopulation = count, InitialSatiety = 80, MaxSatiety = 100, HungerThreshold = 60,
        MovementSpeed = 1, BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0,
        MaximumLifespanSeconds = 10000, ReproductionEnabled = false, DecisionIntervalSeconds = .5
    };

    private static SpeciesDefinition Predator(double probability = 1) => PredatorSettings.SpeciesC with
    {
        InitialPopulation = 1, InitialSatiety = 100, BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0,
        ReproductionEnabled = false, DecisionIntervalSeconds = .5,
        Predator = new() { PreySpecies = Array.AsReadOnly(new[] { "Species A" }), AttackSuccessProbability = probability }
    };

    private static EcosystemConfig Config(params SpeciesDefinition[] species) => new()
    {
        Experiment = ExperimentKind.AppleWorld, Width = 30, Height = 20, TickSeconds = .5,
        IndividualVariation = 0, Sources = [], Species = species, Carcass = new()
    };

    public static async Task PerceptionAndSearch()
    {
        var observer = new RecordingController();
        var prey = Prey(3) with { Perception = new() { PlantFood = 3, SameSpecies = 2, Predators = 4 } };
        using var world = new EcosystemSimulation(Config(prey, Predator()) with
        {
            Sources = [new() { Position = new(3, 1), ProductionIntervalSeconds = 1000 },
                new() { Position = new(9, 1), ProductionIntervalSeconds = 1000 }]
        }, [new(1,1), new(3,1), new(8,1), new(5,1)]);
        var subject = world.Animals[0].Id;
        world.SetController(subject, observer);
        await world.StepAsync();
        var seen = observer.Last!;
        Check(seen.Sources.Select(s => s.Id).SequenceEqual(new[] { world.Sources[0].Id }), "Plant perception leaked distant food");
        Check(seen.Animals.Select(a => a.Id).Order().SequenceEqual(new[] { subject, world.Animals[1].Id, world.Animals[3].Id }.Order()),
            "Animal perception must include self, nearby conspecific and detected predator only");
        var heldPosition = seen.Animals.Single(a => a.Id == subject).Position;
        world.AssignPlan(subject, new MoveToRequest(new(10, 1), MovementMode.Forage));
        await world.StepAsync();
        Equal(heldPosition, seen.Animals.Single(a => a.Id == subject).Position);
        Equal(4, world.Observe().Animals.Count);
        Equal(2, world.Observe().Sources.Count);

        using var searching = new EcosystemSimulation(Config(Prey() with
        {
            InitialSatiety = 30, Perception = new() { PlantFood = 1 }
        }) with { Sources = [new() { Position = new(25, 15), ProductionIntervalSeconds = 1000 }] }, [new(1,1)]);
        await searching.StepAsync();
        var first = State(searching, searching.Animals[0].Id);
        Equal(AnimalBehavior.SearchForFood, first.Behavior);
        Equal("MoveTo", first.Activity);
        Check(first.TargetSourceId is null, "Search gained a hidden food target");
        await searching.StepAsync();
        var continued = State(searching, first.Id);
        Equal(first.BehaviorDestination, continued.BehaviorDestination);
        using var searchRestored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(searching.CaptureCheckpoint()));
        Equal(AnimalBehavior.SearchForFood, State(searchRestored, first.Id).Behavior);
        Equal(continued.BehaviorDestination, State(searchRestored, first.Id).BehaviorDestination);
        Check(continued.Position != first.Position && continued.CurrentActivity!.ElapsedSeconds > first.CurrentActivity!.ElapsedSeconds,
            "Search should retain and advance its movement at decision opportunities");
    }

    public static async Task HungerAndScavengingPriority()
    {
        using var satiated = new EcosystemSimulation(Config(Prey(), Predator() with { InitialSatiety = 250 }), [new(2,1), new(1,1)]);
        var prey = satiated.Animals[0].Id;
        var predator = satiated.Animals[1].Id;
        satiated.AssignPlan(prey, new WaitRequest(100));
        await Steps(satiated, 12);
        Check(State(satiated, prey).IsAlive, "Satiated predator attacked nearby prey");
        Check(State(satiated, predator).Behavior is AnimalBehavior.Rest or AnimalBehavior.Wander,
            "Satiated predator should rest or wander");
        Equal(0L, satiated.Statistics.SuccessfulAttacks);

        using var scavenging = new EcosystemSimulation(Config(Prey(2), Predator()), [new(1,1), new(4,1), new(1,1)]);
        var starving = scavenging.Animals[0].Id;
        var hunter = scavenging.Animals[2].Id;
        var save = scavenging.CaptureCheckpoint();
        save = save with { Animals = save.Animals.Select(a => a.Id == starving ? a with { Satiety = .5, BasalEnergyPerSecond = 2 } : a).ToArray() };
        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(save));
        restored.AssignPlan(restored.Animals[1].Id, new WaitRequest(100));
        restored.AssignPlan(hunter, new WaitRequest(.5));
        await Steps(restored, 2);
        Equal(AnimalBehavior.Scavenge, State(restored, hunter).Behavior);
        Equal("ConsumeFood", State(restored, hunter).Activity);
        Equal(restored.Carcasses.Single().Id, State(restored, hunter).CurrentActivity!.TargetId);

        using var searching = new EcosystemSimulation(Config(Prey(0), Predator()), [new(1,1)]);
        await searching.StepAsync();
        Equal(AnimalBehavior.SearchForFood, State(searching, searching.Animals[0].Id).Behavior);
    }
    public static async Task PursuitAndLoss()
    {
        using var world = new EcosystemSimulation(Config(Prey() with { DecisionIntervalSeconds = 100 }, Predator() with
        {
            DecisionIntervalSeconds = 100, Predator = Predator().Predator! with { AttackRange = .1 }
        }), [new(5,1), new(1,1)]);
        var prey = world.Animals[0].Id;
        var predator = world.Animals[1].Id;
        world.AssignPlan(prey, new MoveToRequest(new(5,10), MovementMode.Forage));
        world.AssignPlan(predator, new MoveToRequest(new(5,1), MovementMode.Run, .1, PreyId: prey), new AttackRequest(prey));
        await Steps(world, 3);
        Check(State(world, predator).Y > 1, "Pursuit did not follow the prey's changing position");
        Equal(prey, State(world, predator).CurrentActivity!.TargetId);
        var before = State(world, predator);
        Check(before.CurrentActivity!.ElapsedSeconds >= 1.5, "Pursuit progress was replaced");

        // Move the prey beyond the predator's range within one tick, then check the next movement boundary.
        world.AssignPlan(prey, new MoveToRequest(new(30,20), MovementMode.Flee));
        var checkpoint = world.CaptureCheckpoint();
        checkpoint = checkpoint with { Animals = checkpoint.Animals.Select(a => a.Id == prey ? a with { Speed = 100 } : a).ToArray() };
        using var escaping = EcosystemSimulation.RestoreCheckpoint(RoundTrip(checkpoint));
        await escaping.StepAsync();
        Equal("Failed", State(escaping, predator).PlanStatus);
        Check(State(escaping, predator).CurrentActivity!.Destination is null, "Lost prey position leaked through pursuit");
        await escaping.StepAsync();
        Equal(AnimalBehavior.SearchForFood, State(escaping, predator).Behavior);
        Check(State(escaping, predator).CurrentActivity!.TargetId != prey, "Search retained the hidden prey target");
        Equal(MovementMode.Forage, State(escaping, predator).CurrentActivity!.MovementMode);
        Check(State(escaping, prey).IsAlive, "Loss of detection killed the target");

        using var hunting = new EcosystemSimulation(Config(Prey() with { DecisionIntervalSeconds = 100 }, Predator()), [new(8,1), new(1,1)]);
        var movingPrey = hunting.Animals[0].Id;
        var hunter = hunting.Animals[1].Id;
        hunting.AssignPlan(movingPrey, new MoveToRequest(new(8,10), MovementMode.Forage));
        await Steps(hunting, 3);
        var hunt = State(hunting, hunter);
        Equal(AnimalBehavior.Hunt, hunt.Behavior);
        Equal(movingPrey, hunt.BehaviorTargetId);
        Near(1.5, hunt.CurrentActivity!.ElapsedSeconds);
        using var huntRestored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(hunting.CaptureCheckpoint()));
        Equal(AnimalBehavior.Hunt, State(huntRestored, hunter).Behavior);
        Equal(movingPrey, State(huntRestored, hunter).BehaviorTargetId);
        Near(1.5, State(huntRestored, hunter).CurrentActivity!.ElapsedSeconds);
        await huntRestored.StepAsync();
        Near(2, State(huntRestored, hunter).CurrentActivity!.ElapsedSeconds);
        for (var step = 0; step < 20 && huntRestored.Statistics.SuccessfulAttacks == 0; step++)
            await huntRestored.StepAsync();
        Equal(1L, huntRestored.Statistics.SuccessfulAttacks);
        Equal("Attack", State(huntRestored, hunter).Activity);
        Check(huntRestored.Carcasses.Single().Position.Y > 1, "The hunt never caught the moving prey");
    }

    public static async Task AttackOutcomesAndRestore()
    {
        foreach (var probability in new[] { 0d, 1d })
        {
            using var world = new EcosystemSimulation(Config(Prey(2) with
            {
                DecisionIntervalSeconds = 100, CarcassMeatUnits = 12
            }, Predator(probability)) with { DecisionPolicy = DecisionTimingPolicy.Asynchronous },
                [new(1.5,1), new(1,1.5), new(1,1)]);
            var prey = world.Animals[0].Id;
            var alternate = world.Animals[1].Id;
            var predator = world.Animals[2].Id;
            world.AssignPlan(prey, new MoveToRequest(new(25,1), MovementMode.Forage));
            world.AssignPlan(alternate, new WaitRequest(100));
            world.AssignPlan(predator, new AttackRequest(prey));
            await world.StepAsync();
            Equal("Attack", State(world, predator).Activity);
            var attack = State(world, predator).CurrentActivity!;
            Near(.5, attack.ElapsedSeconds);
            Near(2, attack.DurationSeconds!.Value);
            Equal(probability == 1, !State(world, prey).IsAlive);
            if (probability == 1) Equal(DeathCause.Predation, State(world, prey).DeathCause);
            using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
            Equal(attack, State(restored, predator).CurrentActivity);
            restored.AssignPlan(predator, new AttackRequest(alternate));
            restored.AbortPlan(predator);
            var results = State(restored, predator).DecisionsApplied;
            restored.SetController(predator, new RepeatedAttackController(alternate));
            await Steps(restored, 2);
            var recovering = State(restored, predator);
            Check(recovering.DecisionsApplied > results, "Asynchronous replacement did not reach the simulation");
            Equal("Attack", recovering.Activity);
            Equal<int?>(prey, recovering.CurrentActivity!.TargetId);
            Near(1.5, recovering.CurrentActivity.ElapsedSeconds);
            Check(State(restored, alternate).IsAlive, "Another attack bypassed recovery");
            await restored.StepAsync();
            Equal("Completed", State(restored, predator).CurrentActivity!.Status);
            Near(100, State(restored, predator).Satiety);
            Equal(probability == 1 ? 1L : 0L, restored.Statistics.SuccessfulAttacks);
            Equal(probability == 0 ? 1L : 0L, restored.Statistics.FailedAttacks);
            Equal(probability == 0 ? 1L : 0L, restored.Statistics.AttackProbabilityFailures);
            Equal(0L, restored.Statistics.AttackEligibilityFailures);
            Equal(probability == 1 ? 1 : 0, restored.Carcasses.Count);
            if (probability == 1)
            {
                Equal(new Position(1.5,1), restored.Carcasses[0].Position);
                Equal(1, restored.Statistics.PredationDeaths);
                Equal(12, restored.Carcasses[0].Food);
                Equal<int?>(prey, restored.Carcasses[0].AnimalId);
                Equal("Species A", restored.Carcasses[0].Species);
                Equal<DeathCause?>(DeathCause.Predation, restored.Carcasses[0].DeathCause);
                Check(restored.Observe().Animals.All(a => a.Id != prey), "Dead prey remains visible");
                Check(restored.ObserveLiving().Animals.All(a => a.Id != prey), "Dead prey remains in Aquarium observation");
                Equal(1, restored.Carcasses.Count);
            }
            else
            {
                Check(State(restored, prey).Position.DistanceTo(State(restored, predator).Position) > 1,
                    "Missed prey did not move out of range during recovery");
            }
            await restored.StepAsync();
            Equal(probability == 0, State(restored, alternate).IsAlive);
            Equal(probability == 1 ? 2L : 0L, restored.Statistics.SuccessfulAttacks);
            Equal(probability == 0 ? 2L : 0L, restored.Statistics.AttackProbabilityFailures);
        }

        using var invalidated = new EcosystemSimulation(Config(Prey() with { DecisionIntervalSeconds = 100 },
            Predator() with { DecisionIntervalSeconds = 100 }), [new(2.5,1), new(1,1)]);
        var outOfRangePrey = invalidated.Animals[0].Id;
        var attacker = invalidated.Animals[1].Id;
        invalidated.AssignPlan(outOfRangePrey, new WaitRequest(100));
        invalidated.AssignPlan(attacker, new AttackRequest(outOfRangePrey));
        var rngBefore = invalidated.CaptureCheckpoint().ExecutionRandomState;
        await invalidated.StepAsync();
        Check(State(invalidated, outOfRangePrey).IsAlive, "Out-of-range attack killed prey");
        Equal("Failed", State(invalidated, attacker).CurrentActivity!.Status);
        Equal(0L, invalidated.Statistics.SuccessfulAttacks);
        Equal(1L, invalidated.Statistics.FailedAttacks);
        Equal(1L, invalidated.Statistics.AttackEligibilityFailures);
        Equal(0L, invalidated.Statistics.AttackProbabilityFailures);
        Equal(rngBefore, invalidated.CaptureCheckpoint().ExecutionRandomState);

        invalidated.AssignPlan(outOfRangePrey, new AttackRequest(attacker));
        await invalidated.StepAsync();
        using var invalidRestored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(invalidated.CaptureCheckpoint()));
        Equal(2L, invalidRestored.Statistics.AttackEligibilityFailures);
        Equal("Failed", State(invalidRestored, outOfRangePrey).CurrentActivity!.Status);
    }

    public static async Task FleeInterruptsMeal()
    {
        using var world = new EcosystemSimulation(Config(Prey() with { InitialSatiety = 30 }, Predator() with
        {
            InitialSatiety = 250, MovementSpeed = 20
        }) with { Sources = [new() { Position = new(1,1), InitialFood = 1, ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = 10 }] },
            [new(1,1), new(15,1)]);
        var prey = world.Animals[0].Id;
        var predator = world.Animals[1].Id;
        world.AssignPlan(predator, new WaitRequest(100));
        await world.StepAsync();
        Equal("ConsumeFood", State(world, prey).Activity);
        Equal(0, world.Sources[0].Food);
        world.AssignPlan(predator, new MoveToRequest(new(4,1), MovementMode.Forage));
        await Steps(world, 2);
        var fleeing = State(world, prey);
        Equal(AnimalBehavior.Flee, fleeing.Behavior);
        Equal(MovementMode.Flee, fleeing.CurrentActivity!.MovementMode);
        Equal(1, world.Sources[0].Food);
        Near(30, fleeing.Satiety);
        Check(world.Bounds.Contains(fleeing.BehaviorDestination!.Value) && fleeing.Position.DistanceTo(fleeing.BehaviorDestination.Value) > 0,
            "Flee at the world boundary needs a meaningful bounded destination");
        Equal(0L, world.Statistics.SuccessfulAttacks);
        using var fleeRestored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
        Equal(AnimalBehavior.Flee, State(fleeRestored, prey).Behavior);
        Equal(fleeing.BehaviorDestination, State(fleeRestored, prey).BehaviorDestination);
        fleeRestored.RemoveAnimal(predator);
        await fleeRestored.StepAsync();
        Equal(AnimalBehavior.Flee, State(fleeRestored, prey).Behavior);
        await Steps(fleeRestored, 80);
        Check(State(fleeRestored, prey).Behavior != AnimalBehavior.Flee, "Prey did not resume ordinary behavior after completing its escape");
    }

    public static async Task PersistentEscape()
    {
        var preySettings = Prey() with
        {
            InitialSatiety = 30,
            Behavior = new() { FleeDistance = 18, MinFleeSeconds = 10 }
        };
        using var world = new EcosystemSimulation(Config(preySettings, Predator() with
        {
            InitialSatiety = 250, DecisionIntervalSeconds = 1000
        }) with
        {
            Width = 64, Height = 48,
            Sources = [new() { Position = new(14,24), InitialFood = 4, ProductionIntervalSeconds = 1000 }]
        }, [new(16,24), new(12,24)]);
        var prey = world.Animals[0].Id;
        var predator = world.Animals[1].Id;
        world.AssignPlan(predator, new WaitRequest(1000));
        await world.StepAsync();
        var initial = State(world, prey);
        Equal(AnimalBehavior.Flee, initial.Behavior);
        Check(initial.BehaviorDestination!.Value.DistanceTo(new(12,24)) >= 18 - 1e-8,
            "Escape destination needs the configured clearance beyond detection range");
        while (world.Clock.SimulatedSeconds < 8 && State(world, prey).Position.DistanceTo(new(12,24)) <= 9)
            await world.StepAsync();
        var outOfSight = State(world, prey);
        Check(outOfSight.Position.DistanceTo(new(12,24)) > 9, "Scenario did not leave predator perception");
        Equal(AnimalBehavior.Flee, outOfSight.Behavior);
        var saved = RoundTrip(world.CaptureCheckpoint());
        using var restored = EcosystemSimulation.RestoreCheckpoint(saved);
        Equal(outOfSight.FleeUntil, State(restored, prey).FleeUntil);
        Equal(outOfSight.LastThreatPosition, State(restored, prey).LastThreatPosition);
        Equal(outOfSight.BehaviorDestination, State(restored, prey).BehaviorDestination);
        // Move only the hidden predator in a second restored copy. The escape proposal must stay identical.
        using var hiddenMoved = EcosystemSimulation.RestoreCheckpoint(saved with
        {
            Animals = saved.Animals.Select(a => a.Id == predator ? a with { Position = new(2,2) } : a).ToArray()
        });
        await restored.StepAsync();
        using var newlyThreatened = EcosystemSimulation.RestoreCheckpoint(saved with
        {
            Animals = saved.Animals.Select(a => a.Id == predator
                ? a with { Position = new(outOfSight.X+2,outOfSight.Y) } : a).ToArray()
        });
        await newlyThreatened.StepAsync();
        Check(State(newlyThreatened, prey).BehaviorDestination != outOfSight.BehaviorDestination,
            "A newly detected threat did not reconsider the escape destination");
        Check(world.Bounds.Contains(State(newlyThreatened, prey).BehaviorDestination!.Value),
            "Reconsidered escape left world bounds");
        await hiddenMoved.StepAsync();
        Equal(State(restored, prey).BehaviorDestination, State(hiddenMoved, prey).BehaviorDestination);
        Equal(State(restored, prey).LastThreatPosition, State(hiddenMoved, prey).LastThreatPosition);
        var previousX = outOfSight.X;
        while (restored.Clock.SimulatedSeconds < 10)
        {
            var state = State(restored, prey);
            Equal(AnimalBehavior.Flee, state.Behavior);
            Check(state.X >= previousX, "Prey reversed toward nearby food as soon as the predator disappeared");
            previousX = state.X;
            await restored.StepAsync();
        }
        await Steps(restored, 40);
        Check(State(restored, prey).Behavior != AnimalBehavior.Flee, "Completed escape did not return to ordinary decisions");
        using var bounded = new EcosystemSimulation(Config(preySettings with
        {
            Behavior = preySettings.Behavior with { MinFleeSeconds = 2 }
        }, Predator() with { InitialSatiety = 250, DecisionIntervalSeconds = 1000 }) with
        {
            Width = 4, Height = 4
        }, [new(2,2),new(1,1)]);
        var boundedPrey = bounded.Animals[0].Id;
        var boundedPredator = bounded.Animals[1].Id;
        bounded.AssignPlan(boundedPredator,new WaitRequest(1000));
        await bounded.StepAsync();
        var boundedEscape = State(bounded,boundedPrey);
        Equal(AnimalBehavior.Flee,boundedEscape.Behavior);
        Check(bounded.Bounds.Contains(boundedEscape.BehaviorDestination!.Value), "Bounded escape destination is unreachable");
        Check(boundedEscape.BehaviorDestination.Value.DistanceTo(new(1,1)) < 18,
            "Small-world scenario unexpectedly achieved the full escape distance");
        bounded.RemoveAnimal(boundedPredator);
        await Steps(bounded,10);
        Check(State(bounded,boundedPrey).Behavior != AnimalBehavior.Flee,
            "Impossible full clearance retained an escape after reaching the bounded fallback");
    }

    public static async Task WanderExcursions()
    {
        var behavior = new AnimalBehaviorConfig
        {
            RestWeight = 0, WanderWeight = 1, SocializeWeight = 0,
            WanderExcursion = new(10,10,3,3)
        };
        using var world = new EcosystemSimulation(Config(Prey(0), Predator() with
        {
            InitialSatiety = 250, MovementSpeed = 10, Behavior = behavior,
            Predator = Predator().Predator! with { OpportunisticScavengingThreshold = 210 }
        }) with { Width = 64, Height = 48 }, [new(32,24)]);
        var predator = world.Animals.Single().Id;
        await world.StepAsync();
        var first = State(world, predator);
        Equal(AnimalBehavior.Wander, first.Behavior);
        Equal(2, first.WanderLegsRemaining);
        Near(10, new Position(32,24).DistanceTo(first.BehaviorDestination!.Value));
        var save = RoundTrip(world.CaptureCheckpoint());
        // Future spontaneous selections choose Rest, so later movement proves continuation of this excursion.
        save = save with { Config = save.Config with
        {
            Species = save.Config.Species.Select(s => s.Name == "Species C"
                ? s with { Behavior = s.Behavior with { RestWeight = 1, WanderWeight = 0 } } : s).ToArray()
        }};
        using var restored = EcosystemSimulation.RestoreCheckpoint(save);
        Equal(first.WanderLegsRemaining, State(restored, predator).WanderLegsRemaining);
        Equal(first.BehaviorDestination, State(restored, predator).BehaviorDestination);
        var destination = first.BehaviorDestination!.Value;
        var seenRemaining = new HashSet<int> { 2 };
        for (var step = 0; step < 30; step++)
        {
            await restored.StepAsync();
            var state = State(restored, predator);
            if (state.Behavior == AnimalBehavior.Rest) break;
            if (state.Behavior == AnimalBehavior.None)
            {
                Check(seenRemaining.SetEquals(new[] { 0,1,2 }) && !state.HasPlan,
                    "Excursion ended before completing its configured legs");
                continue;
            }
            Equal(AnimalBehavior.Wander, state.Behavior);
            if (state.BehaviorDestination is Position next && next != destination)
            {
                Near(10, destination.DistanceTo(next));
                destination = next;
            }
            seenRemaining.Add(state.WanderLegsRemaining);
            Check(state.Activity != "Rest", "Excursion inserted a rest between legs");
            if (state.HasPlan) Equal(MovementMode.Wander, state.CurrentActivity!.MovementMode);
        }
        Check(seenRemaining.SetEquals(new[] { 0,1,2 }), "Excursion did not execute all three legs");
        Equal(AnimalBehavior.Rest, State(restored, predator).Behavior);
        using var hungry = EcosystemSimulation.RestoreCheckpoint(save with
        {
            Animals = save.Animals.Select(a => a.Id == predator ? a with { Satiety = 100 } : a).ToArray()
        });
        await Steps(hungry, 2);
        Equal(AnimalBehavior.SearchForFood, State(hungry, predator).Behavior);
        Equal(0, State(hungry, predator).WanderLegsRemaining);
        var carcassId = save.LastAllocatedEntityId + 1;
        using var scavenging = EcosystemSimulation.RestoreCheckpoint(save with
        {
            LastAllocatedEntityId = carcassId,
            Animals = save.Animals.Select(a => a.Id == predator ? a with { Satiety = 200 } : a).ToArray(),
            Carcasses = [new(carcassId,first.Position,6,1000)]
        });
        await Steps(scavenging, 2);
        Equal(AnimalBehavior.Scavenge, State(scavenging, predator).Behavior);
        Equal("ConsumeFood", State(scavenging, predator).Activity);
        var mealSave = RoundTrip(scavenging.CaptureCheckpoint());
        using var mealAboveThreshold = EcosystemSimulation.RestoreCheckpoint(mealSave with
        {
            Animals = mealSave.Animals.Select(a => a.Id == predator ? a with { Satiety = 220 } : a).ToArray()
        });
        var elapsed = State(mealAboveThreshold, predator).CurrentActivity!.ElapsedSeconds;
        await mealAboveThreshold.StepAsync();
        Equal("ConsumeFood", State(mealAboveThreshold, predator).Activity);
        Check(State(mealAboveThreshold, predator).CurrentActivity!.ElapsedSeconds > elapsed,
            "A meal was interrupted by a satiety threshold crossing");
    }

    public static async Task OpportunisticScavenging()
    {
        foreach (var satiety in new[] { 149d,150,200,210,220 })
        {
            var species = Predator() with
            {
                InitialSatiety = satiety,
                Predator = Predator().Predator! with { OpportunisticScavengingThreshold = 210 },
                Behavior = new() { RestWeight = 1, WanderWeight = 0, SocializeWeight = 0 }
            };
            using var world = new EcosystemSimulation(Config(Prey() with { DecisionIntervalSeconds = 1000 }, species),
                [new(2,1), new(1,1)]);
            var prey = world.Animals[0].Id;
            var predator = world.Animals[1].Id;
            world.AssignPlan(prey, new WaitRequest(1000));
            var save = RoundTrip(world.CaptureCheckpoint());
            var carcassId = save.LastAllocatedEntityId + 1;
            using var withCarcass = EcosystemSimulation.RestoreCheckpoint(save with
            {
                LastAllocatedEntityId = carcassId,
                Carcasses = [new(carcassId,new(8,1),6,1000)]
            });
            await withCarcass.StepAsync();
            var state = State(withCarcass, predator);
            Equal(satiety < 210 ? AnimalBehavior.Scavenge : AnimalBehavior.Rest, state.Behavior);
            if (satiety < 210)
            {
                Equal(carcassId, state.BehaviorTargetId);
                await withCarcass.StepAsync();
                var continued = State(withCarcass, predator);
                Equal(state.BehaviorDestination, continued.BehaviorDestination);
                Check(continued.CurrentActivity!.ElapsedSeconds > state.CurrentActivity!.ElapsedSeconds,
                    "A suitable scavenging plan was replaced");
                using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(withCarcass.CaptureCheckpoint()));
                Equal(210d, restored.Config.Species.Single(s => s.Name == "Species C").Predator!.OpportunisticScavengingThreshold);
                Equal(AnimalBehavior.Scavenge, State(restored, predator).Behavior);
            }
            await world.StepAsync();
            Equal(satiety < 150 ? AnimalBehavior.Hunt : AnimalBehavior.Rest, State(world, predator).Behavior);
        }
    }
    public static async Task CarcassReservationsAndDecay()
    {
        using var world = new EcosystemSimulation(Config(Prey() with { InitialSatiety = .5, BasalEnergyPerSecond = 2 }, Predator() with { Hydration = new() { InitialHydration = 80, BasalWaterPerSecond = 0, WaterPerMeter = 0 } }) with
        {
            Carcass = new() { MeatUnits = 3, StarvationMeatMultiplier = 1, DecaySeconds = 1, EnergyPerUnit = 90, ConsumptionDurationSeconds = 2, HydrationPerUnit = 15 }
        }, [new(1,1), new(1,1)]);
        var predator = world.Animals[1].Id;
        world.AssignPlan(predator, new WaitRequest(100));
        await world.StepAsync();
        var carcass = world.Carcasses.Single();
        Equal(3, carcass.Food);
        var identity = carcass.Id;
        world.AssignPlan(predator, new ConsumeFoodRequest(identity));
        await world.StepAsync();
        Equal(2, carcass.Food);
        Near(100, State(world, predator).Satiety);
        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
        Equal(identity, restored.Carcasses.Single().Id);
        Equal(2, restored.Carcasses.Single().Food);
        Near(.5, State(restored, predator).CurrentActivity!.ElapsedSeconds);
        await Steps(restored, 3);
        Near(190, State(restored, predator).Satiety);
        Near(95, State(restored, predator).Hydration);
        Equal(0, restored.Carcasses.Count);

        using var refunded = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
        refunded.AbortPlan(predator);
        Near(80, State(refunded, predator).Hydration);
        Equal(3, refunded.Carcasses.Single().Food);
        refunded.AbortPlan(predator);
        Near(80, State(refunded, predator).Hydration);
        Equal(3, refunded.Carcasses.Single().Food);
        refunded.AssignPlan(predator, new WaitRequest(100));
        await refunded.StepAsync();
        Equal(0, refunded.Carcasses.Count);
    }

    public static async Task PredatorSpawner()
    {
        using var world = new EcosystemSimulation(Config(Prey(0), Predator() with { InitialPopulation = 0 }) with
        {
            DecisionPolicy = DecisionTimingPolicy.Asynchronous, RequireAsynchronousDecisions = true,
            Spawners = [new() { Species = "Species C", Position = new(26,16), SpawnRadius = 4, MinimumPopulation = 1, DecisionIntervalSeconds = 30 }]
        });
        Equal(0, world.LivingAnimals);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (world.TotalSpawned == 0)
        {
            await world.StepAsync(timeout.Token);
            await Task.Delay(1, timeout.Token);
        }
        var spawned = world.Animals.Single();
        Equal("Species C", spawned.Species.Name);
        Equal(AnimalOrigin.Spawned, spawned.Origin);
        Check(spawned.Position.DistanceTo(new(26,16)) <= 4 && world.Bounds.Contains(spawned.Position), "Predator spawn outside bounded radius");
        Equal(0, world.TotalBirths);
        Equal(1L, world.Spawners.Single().TotalSpawned);
        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
        Equal(spawned.Id, restored.Animals.Single().Id);
        Equal(DecisionTimingPolicy.Asynchronous, restored.Actor(spawned.Id).Settings.Policy);
        await Steps(restored, 3);
        Equal(1L, restored.TotalSpawned);
    }

    public static async Task IntroductionPreservesExistingState()
    {
        var config = Config(Prey(), Prey() with { Name = "Species B" }) with
        {
            Width = 64, Height = 48, Carcass = null,
            DecisionPolicy = DecisionTimingPolicy.Asynchronous, RequireAsynchronousDecisions = true,
            Sources = [new() { Position = new(1,1), InitialFood = 2, ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = 5 }],
            Spawners = [new() { Species = "Species A", Position = new(8,8), MinimumPopulation = 1 },
                new() { Species = "Species B", Position = new(24,16), MinimumPopulation = 1 }]
        };
        using var world = new EcosystemSimulation(config, [new(1,1), new(10,10)]);
        world.AssignPlan(world.Animals[0].Id, new ConsumeFoodRequest(world.Sources[0].Id));
        world.AssignPlan(world.Animals[1].Id, new MoveToRequest(new(15,10), MovementMode.Wander));
        await world.StepAsync();
        var before = RoundTrip(world.CaptureCheckpoint());
        var migrated = ForeverWorldPredators.Introduce(before).Checkpoint;
        Equal(before.Tick, migrated.Tick);
        Equal(before.SimulatedSeconds, migrated.SimulatedSeconds);
        Equal(before.WorldRandomState, migrated.WorldRandomState);
        Equal(before.ExecutionRandomState, migrated.ExecutionRandomState);
        Equal(before.NextHistoryAt, migrated.NextHistoryAt);
        Equal(before.LastAllocatedEntityId + 1, migrated.LastAllocatedEntityId);
        Check(before.Animals.SequenceEqual(migrated.Animals), "Introduction changed existing animal state or active plans");
        Check(before.Sources.SequenceEqual(migrated.Sources) && before.Config.Sources.SequenceEqual(migrated.Config.Sources),
            "Introduction changed plant resources, production, positions or identities");
        Check(before.Spawners.SequenceEqual(migrated.Spawners.Take(before.Spawners.Length)), "Introduction changed old spawner state");
        Check(before.History.SequenceEqual(migrated.History) && before.Events.SequenceEqual(migrated.Events), "Introduction changed retained history");
        foreach (var species in before.Config.Species)
        {
            var after = migrated.Config.Species.Single(s => s.Name == species.Name);
            Equal(species, after with { Perception = species.Perception });
        }
        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(migrated));
        Equal(2, restored.LivingAnimals);
        Equal(3, restored.Spawners.Count);
        Equal(0, restored.Animals.Count(a => a.Species.Name == "Species C"));
        Equal(1, restored.Sources.Single().Food);
        Near(.5, restored.Actor(restored.Animals[0].Id).Execution.Current!.ElapsedSeconds);
        Equal(new Position(56,40), restored.Spawners[^1].Position);
    }
    private static EcosystemCheckpoint RoundTrip(EcosystemCheckpoint state)
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        return JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(state, options), options)!;
    }
    private static AnimalState State(EcosystemSimulation world, int id) => world.Observe().Animals.Concat(world.HistoricAnimals).Single(a => a.Id == id);
    private static async Task Steps(EcosystemSimulation world, int count) { for (var i = 0; i < count; i++) await world.StepAsync(); }
    private static void Equal<T>(T expected, T actual) => Check(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected {expected}, got {actual}");
    private static void Near(double expected, double actual) => Check(Math.Abs(expected - actual) < 1e-8, $"Expected {expected}, got {actual}");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private sealed class RepeatedAttackController(int preyId) : IController<WorldObservation, EcosystemActorContext>
    {
        public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request,
            CancellationToken cancellationToken) =>
            ValueTask.FromResult(Decision<EcosystemActorContext>.Replace(new AttackRequest(preyId)));
    }

    private sealed class RecordingController : IController<WorldObservation, EcosystemActorContext>
    {
        public WorldObservation? Last { get; private set; }
        public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request, CancellationToken cancellationToken)
        {
            Last = observation;
            return ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());
        }
    }
}
