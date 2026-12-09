using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class BehaviorTests
{
    private static readonly AnimalBehaviorConfig SocialOnly = new()
    {
        RestWeight = 0, WanderWeight = 0, SocializeWeight = 1,
        MaxSocialNeighbors = 2, MaxSocialDistance = 18, DesiredSocialProximity = 1,
        MinSocializeSeconds = 20, MaxSocializeSeconds = 20
    };

    private static SpeciesDefinition Species(AnimalBehaviorConfig behavior, int population = 1) => new()
    {
        Name = "Subjects", InitialPopulation = population, InitialSatiety = 80, MovementSpeed = 1,
        BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0, DecisionIntervalSeconds = 1,
        ReproductionEnabled = false, Behavior = behavior
    };

    private static EcosystemConfig Config(params SpeciesDefinition[] species) => new()
    {
        Width = 20, Height = 20, TickSeconds = .5, Sources = [], Species = species, IndividualVariation = 0
    };

    public static async Task SelectionAndWander()
    {
        var settings = new AnimalBehaviorConfig
        {
            RestWeight = 3, WanderWeight = 1, SocializeWeight = 20, MinWanderDistance = 2, MaxWanderDistance = 7
        };
        var config = Config(Species(settings));
        var origin = new Position(0, 0);
        var controller = new ForagingController();
        var counts = new Dictionary<AnimalBehavior, int>();
        for (var seed = 0; seed < 100; seed++)
        {
            using var world = new EcosystemSimulation(config with { Seed = seed }, [origin]);
            var observation = world.Observe();
            var id = world.Animals[0].Id;
            var request = new DecisionRequestInfo(world.Generation, id, 1, 0, 0, DecisionTimingPolicy.Synchronous);
            var proposed = (AnimalDecision)await controller.DecideAsync(observation, request, default);
            var duplicate = (AnimalDecision)await controller.DecideAsync(observation, request with { Generation = -1 }, default);
            Equal(proposed.Behavior, duplicate.Behavior);
            counts[proposed.Behavior.Kind] = counts.GetValueOrDefault(proposed.Behavior.Kind) + 1;
            if (proposed.Behavior.Destination is Position target)
            {
                Check(world.Bounds.Contains(target), "Wander target outside world");
                Check(origin.DistanceTo(target) is >= 2 and <= 7, "Wander target outside configured annulus");
            }
        }
        Check(counts[AnimalBehavior.Rest] is > 60 and < 90, "Expected selection in the configured 3:1 range");
        Equal(2, counts.Count);

        using var fixedRadius = new EcosystemSimulation(Config(Species(settings with
        {
            RestWeight = 0, MinWanderDistance = 7, MaxWanderDistance = 7
        })), [new(20, 20)]);
        await fixedRadius.StepAsync();
        var idAtEdge = fixedRadius.Animals[0].Id;
        var first = Find(fixedRadius, idAtEdge);
        Equal(AnimalBehavior.Wander, first.Behavior);
        var destination = first.BehaviorDestination!.Value;
        Check(fixedRadius.Bounds.Contains(destination), "Exact-distance target outside world");
        Near(7, new Position(20, 20).DistanceTo(destination));
        await Steps(fixedRadius, 2);
        var continued = Find(fixedRadius, idAtEdge);
        Equal(destination, continued.BehaviorDestination);
        Near(1.5, continued.CurrentActivity!.ElapsedSeconds);
    }

    public static async Task SocialBehavior()
    {
        var species = Species(SocialOnly, 4);
        using var world = new EcosystemSimulation(Config(species, species with { Name = "Other", InitialPopulation = 1 }),
            [new(1,1), new(5,1), new(7,1), new(8,1), new(2,1)]);
        var id = world.Animals[0].Id;
        var nearest = world.Animals[1].Id;
        var second = world.Animals[2].Id;
        foreach (var neighbor in world.Animals.Skip(1))
            world.SetController(neighbor.Id, new IdleController());

        var observation = world.Observe();
        var dead = Find(world, nearest) with { Id = 100, X = 1.1, IsAlive = false };
        var controller = new ForagingController();
        var request = new DecisionRequestInfo(world.Generation, id, 1, 0, 0, DecisionTimingPolicy.Synchronous);
        var proposed = (AnimalDecision)await controller.DecideAsync(observation with
            { Animals = observation.Animals.Append(dead).ToArray() }, request, default);
        Check(proposed.Behavior.SocialNeighbors.SequenceEqual(new[] { nearest, second }), "Wrong nearest living same-species neighbors");
        Equal(new Position(6,1), proposed.Behavior.SocialCenter);
        Check(proposed.Behavior.Destination!.Value.DistanceTo(new(6,1)) <= 1, "Social target outside desired proximity");

        await world.StepAsync();
        var first = Find(world, id);
        Equal("MoveTo", first.Activity);
        Equal(AnimalBehavior.Socialize, first.Behavior);
        await Steps(world, 2);
        var continued = Find(world, id);
        Equal(first.BehaviorDestination, continued.BehaviorDestination);
        Near(1.5, continued.CurrentActivity!.ElapsedSeconds);
        Near(18.5, continued.BehaviorRemainingSeconds!.Value);

        for (var step = 0; step < 16 && Find(world, id).Activity != "Rest"; step++) await world.StepAsync();
        var resting = Find(world, id);
        Equal(AnimalBehavior.Socialize, resting.Behavior);
        Equal("Rest", resting.Activity);
        Check(resting.Position.DistanceTo(new(6,1)) <= 1, "Social rest outside proximity");

        world.RemoveAnimal(world.Animals[3].Id);
        world.AssignPlan(nearest, new MoveToRequest(new(15,1),MovementMode.Forage));
        world.AssignPlan(second, new MoveToRequest(new(16,1),MovementMode.Forage));
        for (var step = 0; step < 12 && Find(world, id).Activity != "MoveTo"; step++) await world.StepAsync();
        var moved = Find(world, id);
        Equal("MoveTo", moved.Activity);
        Equal(AnimalBehavior.Socialize, moved.Behavior);
        Check(moved.SocialCenter!.Value.X > 6, "Social center did not follow neighbors");
        Check(moved.BehaviorRemainingSeconds < resting.BehaviorRemainingSeconds, "Social move restarted the behavior timer");

        world.RemoveAnimal(nearest);
        await Steps(world, 2);
        var oneNeighbor = Find(world, id);
        Check(oneNeighbor.SocialNeighbors.SequenceEqual(new[] { second }), "Expected the one remaining eligible neighbor");
        world.RemoveAnimal(second);
        await Steps(world, 2);
        var isolated = Find(world, id);
        Equal(AnimalBehavior.None, isolated.Behavior);
        Equal("Wait", isolated.Activity);
    }

    public static async Task Checkpoint()
    {
        var config = Config(Species(SocialOnly, 2)) with { DecisionPolicy = DecisionTimingPolicy.Scheduled, DecisionLatencySeconds = .5 };
        using var original = new EcosystemSimulation(config, [new(1,1), new(6,1)]);
        await Steps(original, 2);
        var id = original.Animals[0].Id;
        var before = Find(original, id);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var roundTrip = JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(original.CaptureCheckpoint(), options), options)!;
        using var restored = EcosystemSimulation.RestoreCheckpoint(roundTrip);
        var after = Find(restored, id);
        Equal(AnimalBehavior.Socialize, after.Behavior);
        Near(19.5, after.BehaviorRemainingSeconds!.Value);
        Equal(before.BehaviorDestination, after.BehaviorDestination);
        Equal(before.SocialCenter, after.SocialCenter);
        Check(before.SocialNeighbors.SequenceEqual(after.SocialNeighbors), "Social neighbors lost from checkpoint");
        Near(before.CurrentActivity!.ElapsedSeconds, after.CurrentActivity!.ElapsedSeconds);

        await Steps(original, 45);
        await Steps(restored, 45);
        var expected = Find(original, id);
        var actual = Find(restored, id);
        Equal(expected.Position, actual.Position);
        Equal(expected.Behavior, actual.Behavior);
        Equal(expected.BehaviorDestination, actual.BehaviorDestination);
        Equal(expected.BehaviorRemainingSeconds, actual.BehaviorRemainingSeconds);
    }

    public static async Task DirectionalSearch()
    {
        var species = Species(new()) with { InitialSatiety = 30 };
        var config = Config(species) with { Width = 80, Height = 80 };
        var origin = new Position(40,40);
        using var world = new EcosystemSimulation(config, [origin]);
        await world.StepAsync();
        var id = world.Animals[0].Id;
        var first = Find(world,id);
        Equal(AnimalBehavior.SearchForFood,first.Behavior);
        Equal(MovementMode.Forage,first.CurrentActivity!.MovementMode);
        var target = first.BehaviorDestination!.Value;
        var initialHeading = first.SearchHeadingRadians!.Value;
        Check(origin.DistanceTo(target) is >= 8 and <= 16,"Initial search leg outside the configured range");
        await Steps(world,3);
        Equal(target,Find(world,id).BehaviorDestination);
        Equal(initialHeading,Find(world,id).SearchHeadingRadians);

        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var saved = JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(world.CaptureCheckpoint(),options),options)!;
        using var restored = EcosystemSimulation.RestoreCheckpoint(saved);
        Equal(target,Find(restored,id).BehaviorDestination);
        Equal(initialHeading,Find(restored,id).SearchHeadingRadians);
        for (var step=0;step<40 && Find(world,id).BehaviorDestination==target;step++)
        {
            await world.StepAsync();
            await restored.StepAsync();
        }
        var second = Find(world,id);
        Equal(second.BehaviorDestination,Find(restored,id).BehaviorDestination);
        Equal(second.SearchHeadingRadians,Find(restored,id).SearchHeadingRadians);
        Check(second.BehaviorDestination != target,"Search did not start a second leg");
        Check(target.DistanceTo(second.BehaviorDestination!.Value) is >= 8 and <= 16,"Second search leg outside the configured range");
        Check(Math.Abs(Math.IEEERemainder(second.SearchHeadingRadians!.Value-initialHeading,Math.Tau))<=Math.PI/6,
            "Second search leg turned beyond the configured angle");

        var controller = new ForagingController();
        var boundary = second with { X=80, Y=80, HasPlan=false, PlanStatus="Completed", SearchHeadingRadians=0,
            BehaviorDestination=new Position(80,80) };
        var request = new DecisionRequestInfo(world.Generation,id,17,0,0,DecisionTimingPolicy.Asynchronous);
        var inward = (AnimalDecision)await controller.DecideAsync(world.Observe() with { Animals=[boundary] },request,default);
        var inwardTarget = inward.Behavior.Destination!.Value;
        Check(inwardTarget.X<80 && inwardTarget.Y<80 && boundary.Position.DistanceTo(inwardTarget)>=8 &&
            world.Bounds.Contains(inwardTarget),"Search at a corner did not turn inward for a usable leg");

        using var feeding = new EcosystemSimulation(config with
        {
            Sources=[new() { Position=origin, InitialFood=0, ProductionIntervalSeconds=1.5, ProductionVariationSeconds=0 }]
        },[origin]);
        await feeding.StepAsync();
        var eater = feeding.Animals[0].Id;
        Equal(AnimalBehavior.SearchForFood,Find(feeding,eater).Behavior);
        await Steps(feeding,4);
        Equal(AnimalBehavior.Forage,Find(feeding,eater).Behavior);
        Equal(feeding.Sources[0].Id,Find(feeding,eater).BehaviorTargetId);

        var thirsty = species with { InitialSatiety=80, Hydration=new() { InitialHydration=30, DetectionRange=1.1 } };
        var waterConfig = config with { Species=[thirsty], WaterSources=[new() { Position=new(0,0) }] };
        using var firstWaterLeg = new EcosystemSimulation(waterConfig,[origin]);
        await firstWaterLeg.StepAsync();
        var waterSearch = Find(firstWaterLeg,firstWaterLeg.Animals[0].Id);
        Equal(AnimalBehavior.SearchForWater,waterSearch.Behavior);
        var waterPosition = origin.MoveTowards(waterSearch.BehaviorDestination!.Value,2);
        using var drinking = new EcosystemSimulation(waterConfig with { WaterSources=[new() { Position=waterPosition }] },[origin]);
        await drinking.StepAsync();
        var drinker = drinking.Animals[0].Id;
        Equal(AnimalBehavior.SearchForWater,Find(drinking,drinker).Behavior);
        Equal(waterSearch.BehaviorDestination,Find(drinking,drinker).BehaviorDestination);
        await Steps(drinking,4);
        Equal(AnimalBehavior.SeekWater,Find(drinking,drinker).Behavior);
        Equal("Drink",Find(drinking,drinker).Activity);
    }

    public static async Task VariedEscape()
    {
        var prey = Species(new()) with { Perception=new() { Predators=9 } };
        var predator = PredatorSettings.SpeciesC with
        {
            InitialPopulation=1,
            Predator=new() { PreySpecies=Array.AsReadOnly(new[] { prey.Name }) }
        };
        var config = Config(prey,predator) with { Width=80, Height=80, Carcass=new() };
        var origin = new Position(40,40);
        var threat = new Position(36,40);
        var targets = new HashSet<Position>();
        foreach (var seed in new[] { 42, 43, 44 })
        {
            using var world = new EcosystemSimulation(config with { Seed=seed },[origin,threat]);
            var id = world.Animals[0].Id;
            world.AssignPlan(world.Animals[1].Id,new WaitRequest(100));
            await world.StepAsync();
            var first = Find(world,id);
            Equal(AnimalBehavior.Flee,first.Behavior);
            Equal(MovementMode.Flee,first.CurrentActivity!.MovementMode);
            var target = first.BehaviorDestination!.Value;
            var angle = Math.Atan2(target.Y-origin.Y,target.X-origin.X);
            Check(Math.Abs(angle)<=Math.PI/6+1e-9 && target.DistanceTo(threat)>=18-1e-8,
                "Varied escape exceeded the angle or lost the configured threat clearance");
            targets.Add(target);
            await Steps(world,2);
            Equal(target,Find(world,id).BehaviorDestination);
            Check(Find(world,id).Position.DistanceTo(threat)<9,"Persistence scenario left predator perception");
        }
        Check(targets.Count==3,"Distinct seeds produced no variation in escape direction");
    }

    private static AnimalState Find(EcosystemSimulation world, int id) => world.Observe().Animals.Single(animal => animal.Id == id);
    private static async Task Steps(EcosystemSimulation world, int count) { for (var i = 0; i < count; i++) await world.StepAsync(); }
    private static void Equal<T>(T expected, T actual) =>
        Check(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected {expected}, got {actual}");
    private static void Near(double expected, double actual) => Check(Math.Abs(expected - actual) < 1e-8, $"Expected {expected}, got {actual}");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    private sealed class IdleController : IController<WorldObservation, EcosystemActorContext>
    {
        public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation, DecisionRequestInfo request,
            CancellationToken cancellationToken) => ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());
    }
}
