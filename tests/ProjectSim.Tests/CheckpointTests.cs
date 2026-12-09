using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class CheckpointTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    public static async Task RoundTrip()
    {
        var species = new SpeciesDefinition
        {
            InitialPopulation = 2,
            InitialSatiety = 90,
            BasalEnergyPerSecond = 0,
            MovementEnergyPerMeter = 0,
            MinimumReproductiveAgeSeconds = .5,
            ReproductionCooldownSeconds = 50,
            DecisionIntervalSeconds = 100
        };
        var worldConfig = new EcosystemConfig
        {
            TickSeconds = .5,
            HistoryIntervalSeconds = .5,
            Sources =
            [
                new() { Position = new(6, 1), InitialFood = 1, ProductionIntervalSeconds = 100, ConsumptionDurationSeconds = 2 },
                new() { Position = new(20, 20), InitialFood = 0, ProductionIntervalSeconds = .6, ProductionVariationSeconds = .1 }
            ],
            Spawners = [new() { Species = species.Name, Position = new(9, 9), SpawnRadius = 2, MinimumPopulation = 3 }],
            Species = [species]
        };
        using var original = new EcosystemSimulation(worldConfig, [new(1, 1), new(6, 1)]);
        var walkingId = original.Animals[0].Id;
        var eatingId = original.Animals[1].Id;
        original.AssignPlan(walkingId, new MoveToRequest(new(9, 1),MovementMode.Forage), new WaitRequest(4));
        original.AssignPlan(eatingId, new ConsumeFoodRequest(original.Sources[0].Id));
        await original.StepAsync();

        var saved = RoundTripJson(original.CaptureCheckpoint());
        using var restored = EcosystemSimulation.RestoreCheckpoint(saved);
        Equal(original.Clock.Tick, restored.Clock.Tick);
        Equal(original.Clock.SimulatedSeconds, restored.Clock.SimulatedSeconds);
        Equal(2, restored.TotalBirths);
        Equal(1L, restored.TotalSpawned);
        Equal(original.Spawners[0].Id, restored.Spawners[0].Id);
        Equal(new Position(9, 9), restored.Spawners[0].Position);
        Equal(2d, restored.Spawners[0].Config.SpawnRadius);
        Equal(original.Spawners[0].TotalSpawned, restored.Spawners[0].TotalSpawned);
        Equal(original.Actor(original.Spawners[0].Id).NextDecisionAt, restored.Actor(restored.Spawners[0].Id).NextDecisionAt);
        Equal(original.History.Count, restored.History.Count);
        Equal(original.Events.Count, restored.Events.Count);
        Equal(0, restored.Sources[0].Food);
        Equal(50d, Find(restored, walkingId).ReproductionCooldownRemaining);
        Equal(AnimalOrigin.Spawned, restored.Animals.Single(a => a.Origin == AnimalOrigin.Spawned).Origin);
        Equal(original.Actor(walkingId).Execution.Current!.Progress, restored.Actor(walkingId).Execution.Current!.Progress);
        Equal("Wait 4s", restored.Actor(walkingId).Execution.Remaining.Single());
        Equal(.5, restored.Actor(eatingId).Execution.Current!.ElapsedSeconds);

        using var interrupted = EcosystemSimulation.RestoreCheckpoint(saved);
        interrupted.AbortPlan(eatingId);
        interrupted.AbortPlan(eatingId);
        Equal(1, interrupted.Sources[0].Food);
        Equal(60d, Find(interrupted, eatingId).Satiety);

        var missingReservation = saved with
        {
            Animals = saved.Animals.Select(animal => animal.Id != eatingId ? animal : animal with
            {
                Actor = animal.Actor with
                {
                    Plan = animal.Actor.Plan with { Current = animal.Actor.Plan.Current! with { HoldsFoodReservation = false } }
                }
            }).ToArray()
        };
        Reject<InvalidDataException>(() => EcosystemSimulation.RestoreCheckpoint(missingReservation).Dispose());

        for (var i = 0; i < 3; i++)
        {
            await original.StepAsync();
            await restored.StepAsync();
        }
        Equal(0, restored.Sources[0].Food);
        Equal(84d, Find(restored, eatingId).Satiety);
        await original.StepAsync();
        await restored.StepAsync();
        Equal(84d, Find(restored, eatingId).Satiety);
        var originalState = original.CaptureCheckpoint();
        var restoredState = restored.CaptureCheckpoint();
        Equal(originalState.LastAllocatedEntityId, restoredState.LastAllocatedEntityId);
        Equal(originalState.WorldRandomState, restoredState.WorldRandomState);
        Equal(originalState.ExecutionRandomState, restoredState.ExecutionRandomState);
        Equal(originalState.Sources[1], restoredState.Sources[1]);
        foreach (var animal in original.Animals)
        {
            var equivalent = Find(restored, animal.Id);
            Equal(animal.Origin, equivalent.Origin);
            Equal(animal.Position, equivalent.Position);
            Equal(animal.Satiety, equivalent.Satiety);
            Equal(animal.AgeSeconds, equivalent.AgeSeconds);
            Equal(animal.Speed, equivalent.Speed);
            Equal(animal.BasalEnergyPerSecond, equivalent.BasalEnergyPerSecond);
            Equal(animal.MaximumLifespanSeconds, equivalent.MaximumLifespanSeconds);
            Equal(animal.NextReproductionAgeSeconds, equivalent.NextReproductionAgeSeconds);
        }
    }

    public static async Task PendingAndAsynchronousProgress()
    {
        var config = new EcosystemConfig
        {
            TickSeconds = .5,
            RequireAsynchronousDecisions = true,
            DecisionPolicy = DecisionTimingPolicy.Asynchronous,
            DemoDecisionDelaySeconds = .05,
            Sources = [],
            Species = [new() { InitialPopulation = 1, ReproductionEnabled = false, DecisionIntervalSeconds = 30 }]
        };

        using var original = new EcosystemSimulation(config);
        var id = original.Animals.Single().Id;
        Equal(true, original.TryStep());
        Equal(true, original.Actor(id).DecisionPending);
        var saved = RoundTripJson(original.CaptureCheckpoint());
        Equal(true, saved.Animals.Single().Actor.ReissueDecision);
        using var restored = EcosystemSimulation.RestoreCheckpoint(saved);
        Equal(false, restored.Actor(id).DecisionPending);
        Equal(true, restored.TryStep());
        Equal(2L, restored.Actor(id).RequestsIssued);
        Equal(.5, restored.Actor(id).LastRequest!.RequestedAt);

        var animal = saved.Animals.Single();
        Reject<ArgumentException>(() => EcosystemSimulation.RestoreCheckpoint(saved with
        {
            Animals = [animal with { Actor = animal.Actor with
                { Settings = animal.Actor.Settings with { Policy = DecisionTimingPolicy.Scheduled } } }]
        }).Dispose());
        Reject<ArgumentException>(() => restored.SetController(id, new ForagingController(),
            restored.Actor(id).Settings with { Policy = DecisionTimingPolicy.Synchronous }));

        using var permitted = new EcosystemSimulation(config with { DemoDecisionDelaySeconds = 0 });
        id = permitted.Animals.Single().Id;
        permitted.AssignPlan(id, new WaitRequest(12));
        using var slow = new BlockingFailureController();
        permitted.SetController(id, slow);
        var step = Task.Run(permitted.TryStep);
        try
        {
            await slow.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            Equal(true, await step.WaitAsync(TimeSpan.FromSeconds(2)));
            Equal(true, permitted.TryStep());
            Equal(false, permitted.IsWaitingForDecisions);
            Equal(2L, permitted.Clock.Tick);
            Equal(1d, permitted.Actor(id).Execution.Current!.ElapsedSeconds);
        }
        finally
        {
            slow.Release.Set();
            await step;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!permitted.Actor(id).ResultReady) await Task.Delay(1, timeout.Token);
        Equal(true, permitted.TryStep());
        Equal("Controller failure", permitted.Actor(id).LastDecisionError);
        Equal(1.5, permitted.Actor(id).Execution.Current!.ElapsedSeconds);
    }

    private static Animal Find(EcosystemSimulation world, int id) => world.Animals.Single(a => a.Id == id);

    private static EcosystemCheckpoint RoundTripJson(EcosystemCheckpoint checkpoint) =>
        JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(checkpoint, JsonOptions), JsonOptions)!;

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    private static void Reject<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"Expected {typeof(TException).Name}.");
    }

    private sealed class BlockingFailureController : IController<WorldObservation, EcosystemActorContext>, IDisposable
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new();

        public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request,
            CancellationToken cancellationToken)
        {
            Entered.SetResult();
            Release.Wait(cancellationToken);
            throw new InvalidOperationException("Controller failure");
        }

        public void Dispose() => Release.Dispose();
    }
}
