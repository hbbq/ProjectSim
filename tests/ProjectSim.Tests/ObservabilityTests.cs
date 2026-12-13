using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class ObservabilityTests
{
    private static SpeciesDefinition Species() => new()
    {
        InitialPopulation = 1, InitialSatiety = 61, MaxSatiety = 100, HungerThreshold = 60,
        MovementSpeed = 2, BasalEnergyPerSecond = 2, MovementEnergyPerMeter = 0,
        ReproductionEnabled = false, DecisionIntervalSeconds = 100, MaximumLifespanSeconds = 10000,
        Hydration = new() { InitialHydration = 46, BasalWaterPerSecond = 2, WaterPerMeter = 0, ThirstThreshold = 45 }
    };

    private static EcosystemConfig Config() => new()
    {
        Experiment = ExperimentKind.AppleWorld, Width = 30, Height = 20, TickSeconds = .5,
        IndividualVariation = 0, Sources = [], Species = [Species()], Carcass = new(),
        Diagnostics = new() { WindowSeconds = 5, SampleIntervalSeconds = 1, Capacity = 6 }
    };

    public static async Task SimulatedDurationsAndRestore()
    {
        using var world = new EcosystemSimulation(Config(), [new(1, 1)]);
        var id = world.Animals.Single().Id;
        world.AssignPlan(id, new MoveToRequest(new(3, 1), MovementMode.Forage), new WaitRequest(100));
        for (var step = 0; step < 8; step++) await world.StepAsync();
        var individual = world.InspectIndividual(id)!;
        Near(4, individual.Lifetime.ObservedSeconds);
        Near(4, individual.Lifetime.IntentionSeconds.Values.Sum());
        Near(4, individual.Lifetime.ActivitySeconds.Values.Sum());
        Near(1, individual.Lifetime.ActivitySeconds["MoveTo"]);
        Near(3, individual.Lifetime.ActivitySeconds["Wait"]);
        Near(2, individual.Lifetime.DistanceTraveled);
        Near(3.5, individual.Lifetime.HungrySeconds);
        Near(3.5, individual.Lifetime.ThirstySeconds);
        Check(individual.Lifetime.FullLifetime, "New life should have complete instrumentation");
        Near(0, individual.BirthSimulatedSeconds);
        Equal(new Position(1, 1), individual.BirthPosition!.Value);
        var totals = world.ObservabilityTotals.Species.Single();
        Near(individual.Lifetime.HungrySeconds, totals.HungrySeconds);
        Near(4, totals.ObservedSeconds);
        individual.Lifetime.IntentionSeconds.Clear();
        Check(world.InspectIndividual(id)!.Lifetime.IntentionSeconds.Count > 0, "Inspection leaked mutable lifetime state");

        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
        Equal(JsonSerializer.Serialize(world.InspectIndividual(id)), JsonSerializer.Serialize(restored.InspectIndividual(id)));
        Equal(JsonSerializer.Serialize(world.ObservabilityTotals), JsonSerializer.Serialize(restored.ObservabilityTotals));
        await world.StepAsync();
        await restored.StepAsync();
        Equal(JsonSerializer.Serialize(world.InspectIndividual(id)), JsonSerializer.Serialize(restored.InspectIndividual(id)));

        var legacy = world.CaptureCheckpoint() with { Observability = null };
        legacy = legacy with { Animals = legacy.Animals.Select(animal => animal with { Individual = null }).ToArray() };
        using var migrated = EcosystemSimulation.RestoreCheckpoint(RoundTrip(legacy));
        var migration = migrated.InspectIndividual(id)!;
        Check(!migration.Lifetime.FullLifetime && !migration.ParentageKnown && migration.BirthPosition is null,
            "Migration invented unavailable lifetime information");
        Near(world.Clock.SimulatedSeconds, migration.Lifetime.InstrumentedSinceSeconds);
        Near(0, migration.BirthSimulatedSeconds);
        Near(0, migration.Lifetime.ObservedSeconds);
        Equal(0, migrated.DrainLifecycleRecords().Length);
        await migrated.StepAsync();
        Near(.5, migrated.InspectIndividual(id)!.Lifetime.ObservedSeconds);
    }

    public static async Task LifecycleAndBoundedDiagnostics()
    {
        var species = Species() with
        {
            InitialSatiety = 100, BasalEnergyPerSecond = 0, MaximumLifespanSeconds = 12,
            ReproductionEnabled = true, MinimumReproductiveAgeSeconds = 2,
            ReproductionCooldownSeconds = 100, ReproductionEnergyCost = 1, OffspringInitialSatiety = 1,
            ReproductionSatietyThreshold = 60,
            Hydration = Species().Hydration with { InitialHydration = 100, BasalWaterPerSecond = 0 }
        };
        using var world = new EcosystemSimulation(Config() with { Species = [species] }, [new(1, 1)]);
        var id = world.Animals.Single().Id;
        world.AssignPlan(id, new WaitRequest(100));
        world.DrainLifecycleRecords();
        for (var step = 0; step < 20; step++) await world.StepAsync();
        var individual = world.InspectIndividual(id)!;
        Check(individual.Diagnostics.Length <= 6, "Diagnostic capacity exceeded");
        Check(individual.Diagnostics.All(row => row.SimulatedSeconds >= world.Clock.SimulatedSeconds - 5), "Expired diagnostics retained");
        var birth = world.DrainLifecycleRecords().Single(record => record.Type == "NaturalBirth");
        Equal(id, birth.Individual.ParentIds.Single());
        Equal(birth.Individual.Id, individual.Lifetime.OffspringIds.Single());
        Near(2, birth.SimulatedSeconds);
        Near(2, birth.Individual.BirthSimulatedSeconds);
        var expectedIntention = world.ObserveLiving().Animals.Single(animal => animal.Id == id).Behavior;
        for (var step = 0; step < 4; step++) await world.StepAsync();
        Check(world.InspectIndividual(id) is null && world.Animals.All(animal => animal.Id != id), "Death retained active individual");
        var checkpoint = RoundTrip(world.CaptureCheckpoint());
        using var restored = EcosystemSimulation.RestoreCheckpoint(checkpoint);
        var death = restored.DrainLifecycleRecords().Single(record => record.Type == "Death" && record.Individual.Id == id);
        Equal(DeathCause.OldAge, death.Individual.Death!.Cause);
        Equal("Wait", death.Individual.Death.Activity!);
        Equal("Running", death.Individual.Death.ActivityStatus!);
        Equal(expectedIntention, death.Individual.Death.Intention);
        Equal(world.Carcasses.Single(carcass => carcass.AnimalId == id).Id, death.Individual.Death.CarcassId!.Value);
        Near(12, death.Individual.Death.AgeSeconds);
        Near(12, death.Individual.Lifetime.ObservedSeconds);
        Near(11.5, death.Individual.Lifetime.ActivitySeconds["Wait"]);
        Check(death.Individual.Diagnostics.Length <= 6 && death.Individual.Diagnostics.Last().Kind == "Death", "Death lost recent history");

        using var spawned = new EcosystemSimulation(Config() with
        {
            Species = [species with { InitialPopulation = 0, ReproductionEnabled = false }],
            Spawners = [new() { Species = species.Name, Position = new(2, 2), MinimumPopulation = 1 }]
        });
        await spawned.StepAsync();
        var spawn = spawned.DrainLifecycleRecords().Single(record => record.Type == "ArtificialSpawn");
        Equal(spawned.Spawners.Single().Id, spawn.Individual.SpawnerId!.Value);
        Equal(AnimalOrigin.Spawned, spawn.Individual.Origin);
    }

    public static async Task ConsumptionTransfersAndDaylight()
    {
        var species = Species() with
        {
            BasalEnergyPerSecond = 0, InitialSatiety = 50,
            Human = new() { GatherDurationSeconds = .5 },
            Hydration = Species().Hydration with { InitialHydration = 90, BasalWaterPerSecond = 0 }
        };
        using var world = new EcosystemSimulation(Config() with
        {
            Species = [species], DayNight = new() { DayLengthSeconds = 4 },
            Sources = [new() { Position = new(1, 1), InitialFood = 4, ProductionIntervalSeconds = 1000, ConsumptionDurationSeconds = .5 }],
            Storages = [new() { Position = new(1, 1) }],
            WaterSources = [new() { Position = new(1, 1), DrinkingDurationSeconds = .5, HydrationPerDrink = 100 }]
        }, [new(1, 1)]);
        var id = world.Animals.Single().Id;
        var source = world.Sources.Single().Id;
        var storage = world.ObserveContainers().Single().Id;
        world.AssignPlan(id, new GatherRequest(source), new DepositRequest(storage, FoodType.Apple),
            new WithdrawRequest(storage, FoodType.Apple), new ConsumeFromInventoryRequest(FoodType.Apple),
            new ConsumeFoodRequest(source), new DrinkRequest(world.WaterSources.Single().Id), new WaitRequest(100));
        for (var step = 0; step < 8; step++) await world.StepAsync();
        var lifetime = world.InspectIndividual(id)!.Lifetime;
        Equal(1L, lifetime.Gathered[FoodType.Apple]);
        Equal(1L, lifetime.Deposited[FoodType.Apple]);
        Equal(1L, lifetime.Withdrawn[FoodType.Apple]);
        Equal(2L, lifetime.FoodConsumed[FoodType.Apple]);
        Equal(1L, lifetime.CompletedDrinks);
        Near(0, lifetime.HydrationReceived); // The two completed apples had already filled hydration.
        Near(4, world.ObservabilityTotals.Species.Sum(row => row.ObservedSeconds));
        Near(4d * 2 / 24, world.ObservabilityTotals.Species.Single(row => row.Phase == DaylightPhase.Dawn).ObservedSeconds);
        Near(4d * 11 / 24, world.ObservabilityTotals.Species.Single(row => row.Phase == DaylightPhase.Day).ObservedSeconds);
        Near(4d * 2 / 24, world.ObservabilityTotals.Species.Single(row => row.Phase == DaylightPhase.Dusk).ObservedSeconds);
        Near(4d * 9 / 24, world.ObservabilityTotals.Species.Single(row => row.Phase == DaylightPhase.Night).ObservedSeconds);
        Equal(1L, world.ObservabilityTotals.Transfers.Sum(row => row.Deposited));
        Equal(1L, world.ObservabilityTotals.Transfers.Sum(row => row.Withdrawn));
        Check(world.ObservabilityTotals.Transfers.All(row => row.StorageEntityId == storage && row.Species == species.Name), "Transfers lost dimensions");
    }

    public static async Task AttackReasonsAndDeathIdentity()
    {
        var hunter = PredatorSettings.SpeciesC with
        {
            InitialPopulation = 1, InitialSatiety = 100, BasalEnergyPerSecond = 0,
            ReproductionEnabled = false, DecisionIntervalSeconds = 100,
            Hydration = Species().Hydration with { BasalWaterPerSecond = 0 },
            Predator = new() { PreySpecies = Array.AsReadOnly(new[] { "Species A" }), AttackSuccessProbability = 1 }
        };
        using var world = new EcosystemSimulation(Config() with { Species = [Species() with { BasalEnergyPerSecond = 0 }, hunter] }, [new(3, 1), new(1, 1)]);
        var prey = world.Animals[0].Id;
        var predator = world.Animals[1].Id;
        world.AssignPlan(prey, new WaitRequest(100));
        world.AssignPlan(predator, new AttackRequest(prey));
        var before = world.CaptureCheckpoint().ExecutionRandomState;
        await world.StepAsync();
        Equal(before, world.CaptureCheckpoint().ExecutionRandomState);
        Equal(1L, world.InspectIndividual(predator)!.Lifetime.HuntingOutcomes["Rejected.PreyOutOfRange"]);
        Equal(0L, world.Statistics.AttackProbabilityFailures);
        var checkpoint = world.CaptureCheckpoint();
        checkpoint = checkpoint with { Animals = checkpoint.Animals.Select(animal => animal.Id == prey ? animal with { Position = new(1.5, 1) } : animal).ToArray() };
        using var nearby = EcosystemSimulation.RestoreCheckpoint(RoundTrip(checkpoint));
        nearby.AssignPlan(predator, new AttackRequest(prey));
        await nearby.StepAsync();
        var death = nearby.DrainLifecycleRecords().Single(record => record.Type == "Death");
        Equal(predator, death.Individual.Death!.AttackerId!.Value);
        Near(.5, death.Individual.Death.ThreatDistance!.Value);
        Check(death.Individual.Death.FoodDistance is null && death.Individual.Death.WaterDistance is null,
            "Missing resource detections were reported as known distances.");
        Equal(prey, death.Individual.Id);
        Equal(DeathCause.Predation, death.Individual.Death.Cause);
        Equal(1L, nearby.InspectIndividual(predator)!.Lifetime.HuntingOutcomes["Successful"]);
        Equal(1L, nearby.Statistics.SuccessfulAttacks);
    }

    public static async Task ReviewBoundary()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await WorldStore.InitializeAsync(directory.FullName, 600);
            using var store = WorldStore.Open(directory.FullName);
            var saved = await WorldStore.ReadAsync(store.SavePath, WorldStore.ApplicationVersion);
            var initial = saved with { ReviewSampleAt = saved.Simulation.Config.TickSeconds * 3 };
            var timeline = TimelineHistory.Restore(store.HistoryDirectory, saved.Id, saved.HistoryCursor);
            using (var host = new ExperimentHost(store, initial, WorldStore.Restore(initial), timeline, 60, null, false))
            {
                host.Advance(.2);
                Check(await host.SaveAsync() is null, "Could not save before the one-off review boundary");
            }
            var resumed = await WorldStore.ReadAsync(store.SavePath, WorldStore.ApplicationVersion);
            Equal(initial.ReviewSampleAt, resumed.ReviewSampleAt);
            using (var host = new ExperimentHost(store, resumed, WorldStore.Restore(resumed), timeline, 60, null, false))
            {
                host.Advance(.2);
                host.Advance(.2);
                Check(await host.SaveAsync() is null, "Could not save after the review boundary");
            }
            var after = await WorldStore.ReadAsync(store.SavePath, WorldStore.ApplicationVersion);
            Check(after.IsRunning && after.ReviewSampleAt is null && after.NextMetricAt == 600 &&
                after.Simulation.SimulatedSeconds > initial.ReviewSampleAt, "Review affected ongoing playback or sampling");
            var metric = timeline.Query("metric", .01, 1, null, 10).Records.Single();
            Near(initial.ReviewSampleAt!.Value, metric.SimulatedSeconds);
            var seconds = metric.Payload.EnumerateArray().Where(p => p.GetProperty("metric").GetString() == "animal.intention_seconds")
                .Sum(p => p.GetProperty("value").GetDouble());
            Near(saved.Simulation.Animals.Length * metric.SimulatedSeconds, seconds);
        }
        finally { directory.Delete(true); }
    }

    private static EcosystemCheckpoint RoundTrip(EcosystemCheckpoint value) =>
        JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(value))!;
    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}.");
    }
    private static void Near(double expected, double actual)
    {
        if (Math.Abs(expected - actual) > 1e-8) throw new Exception($"Expected {expected}, got {actual}.");
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
