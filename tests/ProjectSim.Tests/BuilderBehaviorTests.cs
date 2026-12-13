using System.Diagnostics;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class BuilderBehaviorTests
{
    private static EcosystemConfig Config => new()
    {
        Width = 20, Height = 20, TickSeconds = .5, IndividualVariation = 0, Sources = [],
        DecisionPolicy = DecisionTimingPolicy.Asynchronous, RequireAsynchronousDecisions = true,
        DayNight = new() { DawnHour = 0, DayHour = .01, DuskHour = 23, NightHour = 23.5 },
        MaterialSources =
        [
            new() { Resource = FoodType.Wood, Position = new(4, 5), Capacity = 40, GatherDurationSeconds = 1, ReplenishmentSeconds = null },
            new() { Resource = FoodType.Stone, Position = new(6, 5), Capacity = 30, GatherDurationSeconds = 1, ReplenishmentSeconds = null }
        ],
        Storages = [new() { Position = new(5, 6), AcceptedTypes = [FoodType.Wood, FoodType.Stone], Capacity = 100 }],
        Settlements = [new() { Name = "Builders", Position = new(5, 5), Radius = 4, AssociatedStorageIndexes = [0] }],
        Species = [new()
        {
            Name = "Human", InitialPopulation = 2, InitialSatiety = 200, MaxSatiety = 200,
            HungerThreshold = 100, MaximumLifespanSeconds = 1000000, MovementSpeed = 4,
            BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0, ReproductionEnabled = false,
            DecisionIntervalSeconds = .5, CompatibleFoodTypes = [FoodType.Apple],
            Human = new()
            {
                DesiredFoodReserve = 0, BuilderPreference = 1, CraftAxePreference = 1,
                DailyBehavior = new() { Day = new(1, 0, 0, 0), Night = new(1, 0, 0, 0), Dusk = new(1, 0, 0, 0) }
            },
            Behavior = new() { MinRestSeconds = 2, MaxRestSeconds = 2 },
            Hydration = new() { BasalWaterPerSecond = 0, WaterPerMeter = 0 }
        }]
    };

    private static EcosystemSimulation CreateWorld()
    {
        using var initial = new EcosystemSimulation(Config, [new(5, 5), new(5, 5)]);
        var saved = initial.CaptureCheckpoint();
        var homeId = saved.Settlements!.Single().Id;
        return EcosystemSimulation.RestoreCheckpoint(saved with
        {
            Animals = saved.Animals.Select(animal => animal with { HomeSettlementId = homeId }).ToArray()
        });
    }

    public static async Task PrioritiesAndDaylight()
    {
        using var world = CreateWorld();
        var human = world.Animals.First();
        var observation = world.ObserveForAnimal(human.Id);
        var self = observation.Animals.Single(animal => animal.Id == human.Id);
        var first = await Choose(observation, self);
        Check(first.Plan is [StartConstructionRequest], "An eligible human failed to initiate a settlement project");

        var crafting = self with { HasPlan = true, Activity = "Craft", Behavior = AnimalBehavior.Builder };
        var retained = await Choose(observation, crafting);
        Check(retained.Plan is null && retained.Behavior.Kind == AnimalBehavior.Builder,
            "An ordinary daytime decision interrupted crafting");
        var hungry = await Choose(observation, crafting with { Satiety = 1 });
        Check(hungry.Behavior.Kind == AnimalBehavior.SearchForFood, "Hunger failed to interrupt production");
        var thirsty = await Choose(observation, crafting with { Hydration = 1 });
        Check(thirsty.Behavior.Kind == AnimalBehavior.SearchForWater, "Thirst failed to interrupt production");
        var predator = self with { Id = self.Id + 1000, X = self.X + 1, Human = null };
        var flee = await Choose(observation with { Animals = [self, predator] }, crafting with
        {
            DetectedEntities = [new(predator.Id, DetectionKind.Predator)]
        });
        Check(flee.Behavior.Kind == AnimalBehavior.Flee, "Danger failed to interrupt production");
        var night = await Choose(observation with { WorldTime = new(1, 0, 0, DaylightPhase.Night, 1) }, self);
        Check(night.Behavior.Kind == AnimalBehavior.Rest, "A human initiated optional production at night");
        var continuedAtNight = await Choose(observation with { WorldTime = new(1, 0, 0, DaylightPhase.Night, 1) }, crafting);
        Check(continuedAtNight.Behavior.Kind == AnimalBehavior.Rest, "Night failed to end a routine production errand");
    }

    public static async Task DroppedToolsAndMaterials()
    {
        using var initial = CreateWorld();
        var human = initial.Animals.First();
        var home = initial.Settlements.Single();
        initial.AssignPlan(human.Id, new StartConstructionRequest(home.Id), new WaitRequest(10000));
        await initial.StepAsync();
        var saved = initial.CaptureCheckpoint();
        var droppedId = saved.LastAllocatedEntityId + 1;
        using var world = EcosystemSimulation.RestoreCheckpoint(saved with
        {
            LastAllocatedEntityId = droppedId,
            Storages = [..saved.Storages!, new(droppedId, new(new()
            {
                [FoodType.StoneAxe] = 1,
                [FoodType.Wood] = 1
            }), home.Position, 2)]
        });
        var observation = world.ObserveForAnimal(human.Id);
        var eligible = observation.Animals.Single(animal => animal.Id == human.Id) with
            { HasPlan = false, Behavior = AnimalBehavior.None };
        var recoverTool = await Choose(observation, eligible);
        Check(recoverTool.Plan is [WithdrawRequest { FoodType: FoodType.StoneAxe, Quantity: 1 }] &&
            recoverTool.Behavior.TargetId == droppedId, "A nearby axe did not displace crafting for needed wood gathering");
        world.AssignPlan(human.Id, recoverTool.Plan![0], new WaitRequest(10000));
        await world.StepAsync();
        Check(world.Animals[0].Inventory!.Quantity(FoodType.StoneAxe) == 1, "The recovered axe did not reach inventory");
        observation = world.ObserveForAnimal(human.Id);
        eligible = observation.Animals.Single(animal => animal.Id == human.Id) with
            { HasPlan = false, Behavior = AnimalBehavior.None };
        var recoverWood = await Choose(observation, eligible);
        Check(recoverWood.Plan is [WithdrawRequest { FoodType: FoodType.Wood, Quantity: 1 }] &&
            recoverWood.Behavior.TargetId == droppedId, "Nearby needed wood was not recovered");
        world.AssignPlan(human.Id, recoverWood.Plan![0], new WaitRequest(10000));
        await world.StepAsync();
        Check(world.Animals[0].Inventory!.Quantity(FoodType.Wood) == 1 &&
            world.ObserveContainers().All(container => container.Id != droppedId) &&
            world.BuilderTotals.ToolsCrafted == 0, "Recovery duplicated resources, retained an empty drop, or crafted a replacement");
    }

    public static async Task AutonomousBuilders()
    {
        using var world = CreateWorld();
        var timer = Stopwatch.StartNew();
        for (var tick = 0; tick < 3000 && world.Shelters.Count == 0; tick++)
        {
            await world.StepAsync();
            if (tick % 50 == 0) await Task.Delay(1);
        }
        Check(world.Shelters.Count == 1, "The representative autonomous scenario failed to complete its shelter");
        var axes = world.Animals.Sum(animal => animal.Inventory!.Quantity(FoodType.StoneAxe));
        Check(axes is >= 1 and <= 2, "Prospective wood gatherers failed to produce bounded tool supplies");
        Check(world.ConstructionProjects.Count == 0, "A completed construction project remained active");
        Check(AvailableMaterial(world, FoodType.Wood) + 12 + axes * 2 == 40 &&
            AvailableMaterial(world, FoodType.Stone) + 4 + axes * 2 == 30,
            "Autonomous crafting and construction failed resource conservation");
        var completedAt = world.Clock.SimulatedSeconds;
        for (var tick = 0; tick < 500 && world.BuilderTotals.ShelterRestingSeconds == 0; tick++)
        {
            await world.StepAsync();
            if (tick % 10 == 0) await Task.Delay(1);
        }
        Check(world.BuilderTotals.ShelterRestingSeconds > 0,
            "Humans failed to use a completed shelter for ordinary rest. " + string.Join(" | ", world.Observe().Animals.Select(animal => $"{animal.Id} {animal.Behavior} {animal.Activity} {animal.PlanStatus} shelter={animal.ShelterId} reason={animal.CurrentActivity?.Reason} error={animal.DecisionError} pending={animal.DecisionPending} requests={animal.DecisionRequests} applied={animal.DecisionsApplied}")));
        Console.WriteLine($"  Autonomous builders completed at {completedAt:F1} simulated seconds in {timer.Elapsed.TotalMilliseconds:F0} ms, with {axes} axes and one shelter.");
    }

    private static int AvailableMaterial(EcosystemSimulation world, FoodType resource) =>
        world.MaterialSources.Where(source => source.Config.Resource == resource).Sum(source => source.Available + source.Reservations) +
        world.Animals.Sum(animal => animal.Inventory!.Quantity(resource)) +
        world.ObserveContainers().Sum(container => container.Inventory.Quantities.GetValueOrDefault(resource));

    private static async Task<AnimalDecision> Choose(WorldObservation observation, AnimalState self)
    {
        var result = await new ForagingController().DecideAsync(observation with
        {
            Animals = observation.Animals.Where(animal => animal.Id != self.Id).Append(self).ToArray()
        }, new(1, self.Id, 1, 0, null, DecisionTimingPolicy.Asynchronous), default);
        return result as AnimalDecision ?? throw new InvalidOperationException("Expected a human behavior decision");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
