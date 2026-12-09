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
