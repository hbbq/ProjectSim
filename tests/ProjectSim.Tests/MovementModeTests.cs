using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class MovementModeTests
{
    private static EcosystemConfig Config() => new()
    {
        TickSeconds = .5,
        IndividualVariation = 0,
        Sources = [],
        Species = [new()
        {
            InitialPopulation = 1, InitialSatiety = 80, MaxSatiety = 100, HungerThreshold = 0,
            MovementSpeed = 2, MovementEnergyPerMeter = 2, BasalEnergyPerSecond = 0,
            ReproductionEnabled = false, DecisionIntervalSeconds = 100, MaximumLifespanSeconds = 10000
        }]
    };

    public static async Task DistanceAndEnergy()
    {
        var settings = new MovementModeConfig();
        foreach (var mode in Enum.GetValues<MovementMode>())
        {
            using var world = new EcosystemSimulation(Config(), [new(1,1)]);
            var animal = world.Animals.Single();
            var parameters = settings.For(mode);
            world.AssignPlan(animal.Id, new MoveToRequest(new(11,1), mode));
            await world.StepAsync();
            Near(1 + parameters.SpeedMultiplier, animal.Position.X);
            Near(80 - parameters.SpeedMultiplier * 2 * parameters.EnergyCostPerMeterMultiplier, animal.Satiety);
            var active = world.Observe().Animals.Single().CurrentActivity!;
            Equal<MovementMode?>(mode, active.MovementMode);
            Near(2 * parameters.SpeedMultiplier, active.EffectiveMovementSpeed!.Value);
            Near(2, animal.Speed);

            // A short final leg pays for its real length even when a full tick could travel farther.
            var start = animal.Position;
            var satiety = animal.Satiety;
            world.AssignPlan(animal.Id, new MoveToRequest(new(start.X + .1,start.Y), mode));
            await world.StepAsync();
            Near(start.X + .1, animal.Position.X);
            Near(satiety - .1 * 2 * parameters.EnergyCostPerMeterMultiplier, animal.Satiety);
        }

        var custom = Config();
        custom = custom with { Species = [custom.Species[0] with
        {
            MovementModes = new() { Wander = new(.25, .4) }
        }] };
        using var configured = new EcosystemSimulation(custom, [new(1,1)]);
        var subject = configured.Animals.Single();
        configured.AssignPlan(subject.Id, new MoveToRequest(new(11,1), MovementMode.Wander));
        await configured.StepAsync();
        Near(1.25, subject.Position.X);
        Near(79.8, subject.Satiety);

        Reject(() => (custom with { Species = [custom.Species[0] with
        {
            MovementModes = new() { Run = new(double.NaN, 1) }
        }] }).Validate());
        Reject(() => (custom with { Species = [custom.Species[0] with
        {
            MovementModes = new() { Flee = new(1, -1) }
        }] }).Validate());
    }

    public static async Task IndividualCharacteristics()
    {
        var initial = Config() with { IndividualVariation = .2 };
        using var baseline = new EcosystemSimulation(initial, [new(1,1)]);
        var modified = initial with { Species = [initial.Species[0] with
        {
            MovementModes = new() { Run = new(1.75, 2.25) }
        }] };
        using var world = new EcosystemSimulation(modified, [new(1,1)]);
        var original = baseline.Animals.Single();
        var animal = world.Animals.Single();
        Equal(original.Speed, animal.Speed);
        Equal(original.BasalEnergyPerSecond, animal.BasalEnergyPerSecond);
        Equal(original.MaximumLifespanSeconds, animal.MaximumLifespanSeconds);
        Equal(initial.Species[0].MovementEnergyPerMeter, animal.Species.MovementEnergyPerMeter);
        world.AssignPlan(animal.Id, new MoveToRequest(new(11,1), MovementMode.Run));
        await world.StepAsync();
        Near(1 + animal.Speed * 1.75 * .5, animal.Position.X);
        Near(80 - (animal.Position.X - 1) * 2 * 2.25, animal.Satiety);
        Equal(original.Speed, animal.Speed);
    }

    public static async Task Checkpoint()
    {
        using var original = new EcosystemSimulation(Config(), [new(1,1)]);
        var id = original.Animals.Single().Id;
        original.AssignPlan(id, new MoveToRequest(new(11,1), MovementMode.Run),
            new MoveToRequest(new(15,1), MovementMode.Flee));
        await original.StepAsync();
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true
        };
        var checkpoint = JsonSerializer.Deserialize<EcosystemCheckpoint>(
            JsonSerializer.Serialize(original.CaptureCheckpoint(), options), options)!;
        using var restored = EcosystemSimulation.RestoreCheckpoint(checkpoint);
        var plan = checkpoint.Animals.Single().Actor.Plan;
        Equal(MovementMode.Run, ((MoveToCheckpoint)plan.Current!.Request).Mode);
        Equal(MovementMode.Flee, ((MoveToCheckpoint)plan.Remaining.Single()).Mode);
        var before = original.Observe().Animals.Single();
        var after = restored.Observe().Animals.Single();
        Equal(before.CurrentActivity, after.CurrentActivity);
        Equal(before.Speed, after.Speed);
        Equal(before.Satiety, after.Satiety);
        Equal(before.Position, after.Position);
        for (var i = 0; i < 10; i++)
        {
            await original.StepAsync();
            await restored.StepAsync();
            Equal(original.Animals.Single().Position, restored.Animals.Single().Position);
            Equal(original.Animals.Single().Satiety, restored.Animals.Single().Satiety);
            Equal(original.Observe().Animals.Single().CurrentActivity, restored.Observe().Animals.Single().CurrentActivity);
        }
    }

    private static void Reject(Action action)
    {
        try { action(); } catch (ArgumentException) { return; }
        throw new InvalidOperationException("Expected invalid movement configuration rejection.");
    }
    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
    private static void Near(double expected, double actual)
    {
        if (!double.IsFinite(actual) || Math.Abs(expected - actual) > 1e-8)
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
