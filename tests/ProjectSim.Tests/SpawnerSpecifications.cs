using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class SpawnerSpecifications
{
    public static async Task Revalidation()
    {
        var config = Config() with
        {
            Species = [Species() with { InitialPopulation = 1 }],
            Spawners =
            [
                new() { Position = new(0, 0), MinimumPopulation = 2, DecisionIntervalSeconds = 2 },
                new() { Position = new(1, 0), MinimumPopulation = 2, DecisionIntervalSeconds = 2 },
                new() { Position = new(1, 1), MinimumPopulation = 3, Enabled = false }
            ]
        };
        using var world = new EcosystemSimulation(config, [new(20, 20)]);
        await world.StepAsync();
        Check(world.LivingAnimals == 2 && world.TotalSpawned == 1 && world.TotalBirths == 0,
            "Both spawners observed the same global shortage, and only one successfully refilled it.");
        var spawned = world.Animals.Single(animal => animal.Origin == AnimalOrigin.Spawned);
        var winner = world.Spawners.Single(spawner => spawner.TotalSpawned == 1);
        Check(spawned.Position == winner.Position && spawned.AgeSeconds == 0 && world.Actor(spawned.Id).RequestsIssued == 0,
            "A radius of zero places the animal at the spawner, and the new actor begins on the next boundary.");
        Check(world.Spawners.Where(spawner => spawner.Config.Enabled)
                .All(spawner => world.Actor(spawner.Id).ResultsApplied == 1 && world.Actor(spawner.Id).Execution.Current is SpawnAnimalActivity),
            "Enabled spawners decided and executed ordinary activities.");
        Check(world.Actor(world.Spawners[^1].Id).RequestsIssued == 0, "The disabled spawner did not request a decision.");

        world.RemoveAnimal(spawned.Id);
        for (var index = 0; index < 3; index++) await world.StepAsync();
        Check(world.TotalSpawned == 1 && world.LivingAnimals == 1, "A completed activity did not trigger an early spawner decision.");
        await world.StepAsync();
        Check(world.LivingAnimals == 2 && world.TotalSpawned == 2 && world.Animals.Max(animal => animal.Id) > spawned.Id,
            "The scheduled spawner decision refilled the shortage with a fresh identity.");
    }

    public static async Task PlacementAndLimit()
    {
        var config = Config() with
        {
            PopulationLimit = 3,
            Spawners = [new() { Position = new(0, 0), SpawnRadius = 4, MinimumPopulation = 3, DecisionIntervalSeconds = .5 }]
        };
        using var left = new EcosystemSimulation(config);
        using var right = new EcosystemSimulation(config);
        for (var index = 0; index < 5; index++)
        {
            await left.StepAsync();
            await right.StepAsync();
        }
        var placements = left.Animals.Select(animal => animal.Position).ToArray();
        Check(left.TotalSpawned == 3 && placements.Distinct().Count() == 3 && placements.SequenceEqual(right.Animals.Select(animal => animal.Position)),
            "Independent simulations with the same seed produced distinct animals at the same placements.");
        Check(placements.All(position => left.Bounds.Contains(position) && position.DistanceTo(default) <= 4),
            "Every sampled position was within the radius and world bounds.");

        using var full = new EcosystemSimulation(config with
        {
            PopulationLimit = 1,
            Species = [Species(), Species() with { Name = "Species B", InitialPopulation = 1 }],
            Spawners = [new() { MinimumPopulation = 1 }]
        });
        await full.StepAsync();
        Check(full.TotalSpawned == 0 && full.LivingAnimals == 1 && full.PopulationLimitBlocks == 1,
            "A global shortage did not bypass the world safety limit.");
    }

    public static async Task CooldownAndRestore()
    {
        using var original = new EcosystemSimulation(Config() with
        {
            Spawners = [new() { DecisionIntervalSeconds = .5, CooldownSeconds = 3 }]
        });
        await original.StepAsync();
        Check(original.TotalSpawned == 1 && original.ObserveSpawners().Single().NextSpawnAt == 3,
            "The deadline starts at the successful spawn boundary.");

        original.RemoveAnimal(original.Animals.Single().Id);
        await original.StepAsync();
        var before = original.ObserveSpawners().Single();
        Check(original.LivingAnimals == 0 && before.TotalSpawned == 1 &&
            before.CooldownRestrictions == 1 && before.NextDecisionAt == 1,
            "An empty species still waits for the cooldown while decisions follow their cadence.");

        var saved = JsonSerializer.Deserialize<EcosystemCheckpoint>(
            JsonSerializer.Serialize(original.CaptureCheckpoint()))!;
        using var restored = EcosystemSimulation.RestoreCheckpoint(saved);
        Check(restored.ObserveSpawners().Single() == before, "Restore preserves the deadline, cadence and restriction count.");
        while (restored.Clock.SimulatedSeconds < 3) await restored.StepAsync();
        Check(restored.TotalSpawned == 1 && restored.Spawners.Single().CooldownRestrictions == 5,
            "Each eligible request before the deadline is restricted once.");

        await restored.StepAsync();
        Check(restored.LivingAnimals == 1 && restored.TotalSpawned == 2 && restored.Spawners.Single().NextSpawnAt == 6,
            "The spawner can act at the exact deadline, then starts a new cooldown.");
        while (restored.Clock.SimulatedSeconds < 20) await restored.StepAsync();
        Check(restored.Spawners.Single().CooldownRestrictions == 5,
            "A satisfied minimum contributes no cooldown restrictions.");

        restored.RemoveAnimal(restored.Animals.Single().Id);
        await restored.StepAsync();
        restored.RemoveAnimal(restored.Animals.Single().Id);
        await restored.StepAsync();
        Check(restored.LivingAnimals == 0 && restored.TotalSpawned == 3 &&
            restored.Spawners.Single().NextSpawnAt == 23 && restored.Spawners.Single().CooldownRestrictions == 6,
            "Past opportunities were not accumulated for consecutive replacement spawns.");
    }

    public static async Task Recovery()
    {
        var predator = PredatorSettings.SpeciesC with
        {
            InitialPopulation = 1, MovementSpeed = 0,
            Predator = PredatorSettings.SpeciesC.Predator! with { PreySpecies = ["Species A"] }
        };
        var spawner = new SpawnerConfig
        {
            Regions = [new(4, 4), new(6, 6)], PredatorClearance = 12, CooldownSeconds = 21_600, DecisionIntervalSeconds = .5
        };
        var config = Config() with { Species = [Species(), predator], Spawners = [spawner], Carcass = new() };
        using var unsafeWorld = new EcosystemSimulation(config, [new(5, 5)]);
        await unsafeWorld.StepAsync();
        Check(unsafeWorld.TotalSpawned == 0 && unsafeWorld.Spawners.Single().NextSpawnAt == 0,
            "Unsafe samples defer without consuming the cooldown.");
        using var restored = EcosystemSimulation.RestoreCheckpoint(unsafeWorld.CaptureCheckpoint());
        await restored.StepAsync();
        Check(restored.Spawners.Single().PredatorDeferrals == 2 &&
            restored.DrainRecoveryEvents().Single().Type == "FirstPredatorDeferral" &&
            WorldMetrics.Sample(restored).Single(point => point.Metric == "spawner.predator_deferrals" &&
                point.Dimensions["species"] == "Species A").Value == 2, "Deferrals persist and the first is journaled once.");
        using var safeWorld = new EcosystemSimulation(config with
            { Spawners = [spawner with { Regions = [new(4, 4), new(26, 20)] }] }, [new(5, 5)]);
        await safeWorld.StepAsync();
        Check(safeWorld.Animals.Single(a => a.Origin == AnimalOrigin.Spawned).Position == new Position(26, 20) &&
            safeWorld.Spawners.Single().NextSpawnAt == 21_600, "Only the clear region is eligible.");

        var lab = ProjectSim.Experiments.EcologicalRecovery.LabConfig;
        var a = lab.Species.Single(s => s.Name == "Species A");
        Check(Math.Abs(a.MovementSpeed * a.MovementModes.Flee.SpeedMultiplier - 1.86) < 1e-9 &&
            a.MovementSpeed == .62 && a.MovementModes.Flee.EnergyCostPerMeterMultiplier == 3 &&
            a.MovementModes.Flee.WaterCostPerMeterMultiplier == 2, "A retains ordinary speed and sprint costs.");
        using var recovery = new EcosystemSimulation(lab);
        Check(recovery.Burrows.Count == 8 && recovery.Spawners.Select(s => s.Config.CooldownSeconds)
            .SequenceEqual([21600d, 21600, 86400, 3600]), "Recovery preset contains distributed features and cooldowns.");
    }

    public static async Task AsyncTimeout()
    {
        using var releaseCallback = new ManualResetEventSlim();
        using var world = new EcosystemSimulation(Config() with
        {
            RequireAsynchronousDecisions = true,
            DecisionPolicy = DecisionTimingPolicy.Asynchronous,
            Species = [Species() with { InitialPopulation = 1 }]
        });
        var id = world.Animals.Single().Id;
        var controller = new StickyController(releaseCallback);
        world.SetController(id, controller, new(DecisionTimingPolicy.Asynchronous, .001, 0, .05));
        try
        {
            await world.StepAsync();
            await controller.Invoked.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (!world.Actor(id).ResultReady) await Task.Delay(1, timeout.Token);

            await Task.Run(world.TryStep).WaitAsync(timeout.Token);
            await controller.CancellationStarted.Task.WaitAsync(timeout.Token);
            for (var index = 0; index < 5; index++) await world.StepAsync();
            Check(world.Clock.Tick == 7 && world.Actor(id).RequestsIssued == 1,
                "A blocked cancellation callback and timed-out invocation did not stall ticks or admit a second invocation.");
            Check(world.Actor(id).LastDecisionError == "Decision cancelled or timed out", "The timeout surfaced in the actor status.");
        }
        finally
        {
            releaseCallback.Set();
            controller.Finish.TrySetResult();
        }
        await controller.Finished.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private static EcosystemConfig Config() => new()
    {
        TickSeconds = .5,
        Sources = [],
        Species = [Species()]
    };

    private static SpeciesDefinition Species() => new()
    {
        InitialPopulation = 0,
        MovementSpeed = 0,
        BasalEnergyPerSecond = 0,
        ReproductionEnabled = false
    };

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class StickyController(ManualResetEventSlim releaseCallback) : IController<WorldObservation, EcosystemActorContext>
    {
        public TaskCompletionSource Invoked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource CancellationStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finish { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finished { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request,
            CancellationToken cancellationToken)
        {
            using (cancellationToken.Register(() =>
            {
                CancellationStarted.TrySetResult();
                releaseCallback.Wait();
            }))
            {
                Invoked.TrySetResult();
                await Finish.Task;
            }
            Finished.TrySetResult();
            return Decision<EcosystemActorContext>.Keep();
        }
    }
}
