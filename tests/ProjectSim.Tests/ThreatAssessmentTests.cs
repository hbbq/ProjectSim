using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class ThreatAssessmentTests
{
    private static EcosystemConfig Config(double hydration) => new()
    {
        Width = 60,
        Height = 60,
        TickSeconds = .5,
        IndividualVariation = 0,
        Sources = [],
        WaterSources = [new() { Position = new(20, 20), DrinkingDurationSeconds = 10 }],
        Carcass = new(),
        Species =
        [
            new()
            {
                Name = "Human", InitialPopulation = 1, InitialSatiety = 80,
                BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0,
                ReproductionEnabled = false, DecisionIntervalSeconds = .5,
                Perception = new() { Predators = 15 }, ThreatSpecies = ["Species C"], Human = new(),
                Hydration = new() { InitialHydration = hydration, BasalWaterPerSecond = 0, WaterPerMeter = 0 }
            },
            new() { Name = "Species A", InitialPopulation = 0 },
            PredatorSettings.SpeciesC with
            {
                InitialPopulation = 1, DecisionIntervalSeconds = 100,
                Predator = PredatorSettings.SpeciesC.Predator! with { PreySpecies = ["Species A"] }
            }
        ]
    };

    public static async Task AvoidanceAndCriticalNeed()
    {
        var config = Config(30) with
        {
            WaterSources = [new() { Position = new(22, 20) }, new() { Position = new(15, 20) }]
        };
        using var world = new EcosystemSimulation(config, [new(20, 20), new(24, 20)]);
        var id = world.Animals[0].Id;
        var observation = world.ObserveForAnimal(id);
        var cautious = await Choose();
        Check(cautious.Behavior.Kind == AnimalBehavior.SeekWater && cautious.Behavior.Destination == new Position(15, 20),
            "A nearby human threat did not influence water destination choice");
        var critical = await Choose(hydration: 5);
        Check(critical.Behavior.Kind == AnimalBehavior.SeekWater && critical.Behavior.Destination == new Position(22, 20),
            "Critical thirst did not relax avoidance when the threat was outside the escape distance");
        var fleeing = await Choose(hydration: 5, predatorX: 21);
        Check(fleeing.Behavior.Kind == AnimalBehavior.Flee && fleeing.Plan is [MoveToRequest { Mode: MovementMode.Flee }],
            "Critical thirst prevented escape from immediate danger");
        var unawareOfAnother = await Choose(hydration: 5, predatorX: 36);
        Check(unawareOfAnother.Behavior.Kind == AnimalBehavior.SeekWater, "Escape used a threat outside ordinary perception");

        var prey = config.Species[1];
        Check(ForagingController.ThreatRanges(prey).Escape > ForagingController.ThreatRanges(config.Species[0]).Escape,
            "Actual prey did not have a stronger escape reaction than humans");

        async Task<AnimalDecision> Choose(double? hydration = null, double? predatorX = null)
        {
            var animal = observation.Animals.Single(a => a.Id == id);
            var predator = observation.Animals.Single(a => a.Id != id);
            var updated = observation with
            {
                Animals = [animal with { Hydration = hydration ?? animal.Hydration }, predator with { X = predatorX ?? predator.X }]
            };
            return (AnimalDecision)await new ForagingController().DecideAsync(updated,
                new DecisionRequestInfo(1, id, 1, 0, 0, DecisionTimingPolicy.Synchronous), default);
        }
    }

    public static async Task ThreatInterruptions()
    {
        using var world = new EcosystemSimulation(Config(5), [new(20, 20), new(30, 20)]);
        var human = world.Animals[0].Id;
        var predator = world.Animals[1].Id;
        world.AssignPlan(predator, new WaitRequest(100));
        await world.StepAsync();
        Check(State(world).Activity == "Drink", "Aware human failed to start drinking");
        var drinking = world.CaptureCheckpoint();
        using var nearby = RestoreAt(24);
        await nearby.StepAsync();
        Check(State(nearby).Activity == "Drink" && State(nearby).CurrentActivity!.ElapsedSeconds > 0,
            "Live validation interrupted an active drink for nearby danger");
        Check(nearby.InspectIndividual(human)!.Lifetime.Survival is
            { AwareSeconds: 1, AvoidanceSeconds: .5, CriticalSeconds: 1, CriticalFleeSeconds: 0, WaterInterruptions: 0 },
            "Awareness, avoidance and critical durations incorrectly included an escape");
        using var close = RestoreAt(21);
        await close.StepAsync();
        Check(State(close).Behavior == AnimalBehavior.Flee && State(close).Hydration == 5,
            "An immediate threat did not cancel the drink without hydration");
        Check(close.InspectIndividual(human)!.Lifetime.Survival.WaterInterruptions == 1,
            "The escape did not record exactly one interrupted water activity");

        var sample = WorldMetrics.Sample(close);
        Check(sample.Single(p => p.Metric == "threat.critical_flee_seconds" && p.Dimensions["species"] == "Human").Value == .5m &&
            sample.Single(p => p.Metric == "threat.water_interruptions" && p.Dimensions["species"] == "Human").Value == 1,
            "Species metrics did not reflect the critical escape and interruption");

        EcosystemSimulation RestoreAt(double x) => EcosystemSimulation.RestoreCheckpoint(drinking with
        {
            Animals = drinking.Animals.Select(a => a.Id == predator ? a with { Position = new(x, 20) } : a).ToArray()
        });

        AnimalState State(EcosystemSimulation simulation) =>
            simulation.ObserveLiving().Animals.Single(a => a.Id == human);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
