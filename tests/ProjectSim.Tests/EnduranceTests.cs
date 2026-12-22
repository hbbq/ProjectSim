using System.Text.Json;
using ProjectSim.Ecosystem;

internal static class EnduranceTests
{
    private static SpeciesDefinition Prey() => new()
    {
        InitialPopulation = 1, InitialSatiety = 80, MaxSatiety = 100, HungerThreshold = 0,
        MovementSpeed = 1, MovementEnergyPerMeter = 0, BasalEnergyPerSecond = 0,
        DecisionIntervalSeconds = 100, ReproductionEnabled = false, MaximumLifespanSeconds = 10000,
        Endurance = new() { Maximum = 4 }
    };

    private static EcosystemConfig Config(params SpeciesDefinition[] species) => new()
    {
        Width = 60, Height = 20, TickSeconds = 1, IndividualVariation = 0, Sources = [], Species = species, Carcass = new()
    };

    public static async Task ConsumptionAndRestore()
    {
        using var world = new EcosystemSimulation(Config(Prey()), [new(1, 1)]);
        var animal = world.Animals.Single();
        var legacy = world.CaptureCheckpoint();
        using var migrated = EcosystemSimulation.RestoreCheckpoint(legacy with
        {
            Animals = [legacy.Animals.Single() with { Endurance = null }]
        });
        Near(4, migrated.Animals.Single().Endurance);

        world.AssignPlan(animal.Id, new MoveToRequest(new(40, 1), MovementMode.Flee));
        for (var i = 0; i < 4; i++) await world.StepAsync();
        Near(9, animal.Position.X);
        Near(0, animal.Endurance);
        Near(1, world.Observe().Animals.Single().CurrentActivity!.EffectiveMovementSpeed!.Value);
        Check(animal.Exhausted, "Sprinting did not exhaust the animal.");
        Check(world.DrainRecoveryEvents().Count(e => e.Type == "FirstExhaustion") == 1,
            "The first exhaustion did not produce exactly one milestone.");

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var checkpoint = JsonSerializer.Deserialize<EcosystemCheckpoint>(
            JsonSerializer.Serialize(world.CaptureCheckpoint(), options), options)!;
        using var restored = EcosystemSimulation.RestoreCheckpoint(checkpoint);
        animal = restored.Animals.Single();
        Check(animal.Exhausted, "Restore lost the exhaustion state.");
        await restored.StepAsync();
        Near(10, animal.Position.X);
        Near(0, animal.Endurance);

        restored.AssignPlan(animal.Id, new WaitRequest(2, "Rest"));
        await restored.StepAsync();
        Near(.5, animal.Endurance);
        Check(animal.Exhausted, "One rest tick released the sprint lock too soon.");
        await restored.StepAsync();
        Near(1, animal.Endurance);
        Check(!animal.Exhausted, "Sufficient recovery did not release the sprint lock.");
        restored.AssignPlan(animal.Id, new MoveToRequest(new(40, 1), MovementMode.Flee));
        await restored.StepAsync();
        Near(12, animal.Position.X);
        Check(restored.DrainRecoveryEvents().All(e => e.Type != "FirstExhaustion"),
            "The exhaustion milestone repeated after restore.");

        var totals = restored.InspectIndividual(animal.Id)!.Lifetime.Endurance;
        Near(8, totals.ObservedSeconds);
        Near(5, totals.SprintSeconds);
        Near(3, totals.ExhaustedSeconds);
        Near(2, totals.RecoverySeconds);
        Near(9.5, totals.ReserveUnitSeconds);
        Near(totals.ReserveUnitSeconds, restored.ObservabilityTotals.Species.Sum(s => s.Endurance.ReserveUnitSeconds));
    }

    public static async Task FleeAndPursuit()
    {
        var prey = Prey() with { Endurance = new() { Maximum = 1.5 } };
        var hunter = PredatorSettings.SpeciesC with
        {
            InitialPopulation = 1, MovementSpeed = 1, MovementEnergyPerMeter = 0, BasalEnergyPerSecond = 0,
            ReproductionEnabled = false, DecisionIntervalSeconds = 100,
            Endurance = new() { Maximum = 3 }, MovementModes = new(),
            Predator = new() { PreySpecies = ["Species A"], AttackRange = .1 }
        };
        using var world = new EcosystemSimulation(Config(prey, hunter), [new(6, 1), new(1, 1)]);
        var fugitive = world.Animals[0];
        var pursuer = world.Animals[1];
        world.AssignPlan(fugitive.Id, new MoveToRequest(new(50, 1), MovementMode.Flee));
        world.AssignPlan(pursuer.Id, new MoveToRequest(fugitive.Position, MovementMode.Run, .1, PreyId: fugitive.Id));
        await world.StepAsync();
        Near(5.5, fugitive.Position.X - pursuer.Position.X);
        await world.StepAsync();
        Near(0, fugitive.Endurance);
        Near(5.5, fugitive.Position.X - pursuer.Position.X);
        Near(1, pursuer.Endurance);
        await world.StepAsync();
        Near(5, fugitive.Position.X - pursuer.Position.X);
        Check(pursuer.Exhausted, "Pursuit did not deplete the hunter.");
        await world.StepAsync();
        Near(5, fugitive.Position.X - pursuer.Position.X);
    }

    private static void Near(double expected, double actual) =>
        Check(double.IsFinite(actual) && Math.Abs(expected - actual) < 1e-8, $"Expected {expected}, got {actual}.");

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
