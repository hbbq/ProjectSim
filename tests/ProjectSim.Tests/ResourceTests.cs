using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class ResourceTests
{
    public static async Task GatheringAndConsumption()
    {
        using var world = World();
        var human = world.Animals.Single();
        var source = world.Sources[0];
        world.AssignPlan(human.Id, new GatherRequest(source.Id), new WaitRequest(1000));
        await world.StepAsync();
        Equal(3, source.Food);
        Equal(0, human.Inventory!.Quantity(FoodType.Apple));
        Equal(1, human.Inventory.Occupied);
        Equal(50d, human.Satiety);
        Equal(50d, human.Hydration);
        await Steps(world, 3);
        Equal(1, human.Inventory.Quantity(FoodType.Apple));
        Equal(50d, human.Satiety);
        Equal(50d, human.Hydration);
        Equal(1L, world.ResourceTotals.Gathered);

        world.AssignPlan(human.Id, new MoveToRequest(new(12, 1), MovementMode.Forage),
            new ConsumeFromInventoryRequest(FoodType.Apple), new WaitRequest(1000));
        await Steps(world, 11);
        Equal(new Position(12, 1), human.Position);
        await world.StepAsync();
        Equal(0, human.Inventory.Quantity(FoodType.Apple));
        Equal(1, human.Inventory.Occupied);
        Equal(50d, human.Satiety);
        await Steps(world, 3);
        Equal(70d, human.Satiety);
        Equal(58d, human.Hydration);
        Equal(0, human.Inventory.Occupied);
        Equal(1L, world.ResourceTotals.Consumed);
        await world.StepAsync();
        Equal(70d, human.Satiety);
        Equal(58d, human.Hydration);
    }

    public static async Task ContentionAndCompensation()
    {
        var config = Config() with
        {
            Sources = [Apple() with { InitialFood = 1, Capacity = 1, ProductionIntervalSeconds = .5 }],
            Species = [Human() with { InitialPopulation = 2 }]
        };
        using var world = World(config);
        foreach (var actor in world.Animals)
            world.AssignPlan(actor.Id, new GatherRequest(world.Sources[0].Id), new WaitRequest(1000));
        await world.StepAsync();
        var winner = world.Animals.Single(actor => actor.Inventory!.Occupied == 1);
        var loser = world.Animals.Single(actor => actor.Id != winner.Id);
        Equal(0, world.Sources[0].Food);
        Equal(0, loser.Inventory!.Occupied);
        Equal(PlanStatus.Failed, world.Actor(loser.Id).Execution.Status);
        world.AssignPlan(loser.Id, new WaitRequest(1000));
        await world.StepAsync();
        Equal(0, world.Sources[0].Food);
        world.AbortPlan(winner.Id);
        world.AbortPlan(winner.Id);
        Equal(1, world.Sources[0].Food);
        Equal(0, winner.Inventory!.Occupied);
        Equal(0L, world.ResourceTotals.Gathered);

        world.AssignPlan(winner.Id, new GatherRequest(world.Sources[0].Id), new WaitRequest(1000));
        await Steps(world, 4);
        Equal(1, winner.Inventory.Quantity(FoodType.Apple));
        Equal(0, world.Sources[0].Food);
        Equal(1L, world.ResourceTotals.Gathered);
    }

    public static async Task TransfersAndCapacity()
    {
        using var world = World(Config() with
        {
            Species = [Human() with { InitialPopulation = 2 }],
            Storages = [new() { Position = new(1, 1), Capacity = 2, AcceptedTypes = [FoodType.Apple] }]
        }, [new(1, 1), new(20, 1)]);
        var human = world.Animals[0];
        var distant = world.Animals[1];
        world.AssignPlan(distant.Id, new WaitRequest(1000));
        await Gather(world, human.Id, 3);
        Equal(3, human.Inventory!.Occupied);
        await Action(world, human.Id, new GatherRequest(world.Sources[0].Id));
        Equal(1, world.Sources[0].Food);
        Equal(3, human.Inventory.Occupied);
        var storage = world.ObserveContainers().Single();
        await Action(world, human.Id, new DepositRequest(storage.Id, FoodType.Apple, 3));
        Equal(3, human.Inventory.Quantity(FoodType.Apple));
        Equal(0, Stored(world));
        await Action(world, human.Id, new DepositRequest(storage.Id, FoodType.Apple, 2));
        Equal(1, human.Inventory.Quantity(FoodType.Apple));
        Equal(2, Stored(world));
        await Action(world, human.Id, new WithdrawRequest(storage.Id, FoodType.Apple, 3));
        Equal(1, human.Inventory.Quantity(FoodType.Apple));
        Equal(2, Stored(world));
        await Action(world, distant.Id, new WithdrawRequest(storage.Id, FoodType.Apple));
        Equal(0, distant.Inventory!.Occupied);
        Equal(2, Stored(world));
        await Action(world, human.Id, new WithdrawRequest(storage.Id, FoodType.Apple, 2));
        Equal(3, human.Inventory.Occupied);
        Equal(0, Stored(world));
        await Action(world, human.Id, new DepositRequest(storage.Id, FoodType.Apple, 0));
        Equal(3, human.Inventory.Occupied);
        Equal(0, Stored(world));
        Equal(2L, world.ResourceTotals.Deposited);
        Equal(2L, world.ResourceTotals.Withdrawn);

        await Action(world, human.Id, new DepositRequest(storage.Id, FoodType.Apple, 2));
        await Gather(world, human.Id, 1, world.Sources[1].Id);
        await Action(world, human.Id, new DepositRequest(storage.Id, FoodType.Berry));
        Equal(1, human.Inventory.Quantity(FoodType.Berry));
        Equal(2, Stored(world));
    }

    public static async Task ReservedActivitiesPersist()
    {
        using var original = World();
        var id = original.Animals.Single().Id;
        original.AssignPlan(id, new GatherRequest(original.Sources[0].Id), new ConsumeFromInventoryRequest(FoodType.Apple),
            new GatherRequest(original.Sources[0].Id), new DepositRequest(original.ObserveContainers().Single().Id, FoodType.Apple),
            new WaitRequest(1000));
        await original.StepAsync();
        var gathering = RoundTrip(original.CaptureCheckpoint());
        using var gatherRestore = EcosystemSimulation.RestoreCheckpoint(gathering);
        Equal(1, gatherRestore.Animals.Single().Inventory!.Occupied);
        Equal(.5, gatherRestore.Actor(id).Execution.Current!.ElapsedSeconds);
        Equal(3, gatherRestore.Sources[0].Food);
        using (var interrupted = EcosystemSimulation.RestoreCheckpoint(gathering))
        {
            interrupted.AbortPlan(id);
            Equal(4, interrupted.Sources[0].Food);
            Equal(0, interrupted.Animals.Single().Inventory!.Occupied);
        }
        await Steps(original, 4);
        await Steps(gatherRestore, 4);
        Equal(0, original.Animals.Single().Inventory!.Quantity(FoodType.Apple));
        Equal(1, original.Animals.Single().Inventory!.Occupied);
        var consuming = RoundTrip(original.CaptureCheckpoint());
        using var mealRestore = EcosystemSimulation.RestoreCheckpoint(consuming);
        using (var interrupted = EcosystemSimulation.RestoreCheckpoint(consuming))
        {
            interrupted.AbortPlan(id);
            interrupted.AbortPlan(id);
            Equal(1, interrupted.Animals.Single().Inventory!.Quantity(FoodType.Apple));
            Equal(50d, interrupted.Animals.Single().Satiety);
        }
        await Steps(original, 8);
        await Steps(gatherRestore, 8);
        await Steps(mealRestore, 8);
        foreach (var world in new[] { original, gatherRestore, mealRestore })
        {
            Equal(70d, world.Animals.Single().Satiety);
            Equal(58d, world.Animals.Single().Hydration);
            Equal(0, world.Animals.Single().Inventory!.Occupied);
            Equal(1, Stored(world));
            Equal(new ResourceActivityTotals(2, 1, 1, 0), world.ResourceTotals);
        }
        using var finalRestore = EcosystemSimulation.RestoreCheckpoint(RoundTrip(mealRestore.CaptureCheckpoint()));
        Equal(1, Stored(finalRestore));
        Equal(mealRestore.ResourceTotals, finalRestore.ResourceTotals);
    }

    public static async Task DeathPreservesCarriedResources()
    {
        using var world = World(Config() with
        {
            Species =
            [
                Human() with { MaximumLifespanSeconds = 5, Human = new() { InventoryCapacity = 3,
                    DesiredFoodReserve = 1, GatherDurationSeconds = 1 } },
                Human() with { Name = "Survivor", Human = Human().Human! with { DesiredFoodReserve = 2 } }
            ],
            Sources = [Apple() with { ConsumptionDurationSeconds = 4 }]
        });
        var human = world.Animals[0];
        var survivor = world.Animals[1];
        var id = human.Id;
        world.AssignPlan(survivor.Id, new WaitRequest(1000));
        await Gather(world, id, 2);
        world.AssignPlan(id, new ConsumeFromInventoryRequest(FoodType.Apple), new WaitRequest(1000));
        await world.StepAsync();
        Equal(1, human.Inventory!.Quantity(FoodType.Apple));
        await Steps(world, 5);
        Equal(1, world.LivingAnimals);
        Equal(1, world.DeadAnimals);
        Equal(1, world.Carcasses.Count);
        var dropped = world.ObserveContainers().Single(container => container.Kind == InventoryContainerKind.DroppedResources);
        Equal(new Position(1, 1), dropped.Position);
        Equal(2, dropped.Inventory.Quantities[FoodType.Apple]);
        Equal(0L, world.ResourceTotals.Consumed);
        using var restored = EcosystemSimulation.RestoreCheckpoint(RoundTrip(world.CaptureCheckpoint()));
        Equal(dropped.Id, restored.ObserveContainers().Single(container => container.Kind == InventoryContainerKind.DroppedResources).Id);
        Equal(2, restored.ObserveContainers().Single(container => container.Kind == InventoryContainerKind.DroppedResources).Inventory.Occupied);
        var decision = await new ForagingController().DecideAsync(restored.ObserveForAnimal(survivor.Id),
            new(1, survivor.Id, 0, restored.Clock.SimulatedSeconds, null, DecisionTimingPolicy.Synchronous), default);
        if (decision is not AnimalDecision { Plan: [WithdrawRequest { FoodType: FoodType.Apple, Quantity: 2 } recover] } ||
            recover.TargetId != dropped.Id)
            throw new InvalidOperationException("The hungry survivor bypassed dropped food and would gather new food.");
        await Action(restored, survivor.Id, recover);
        Equal(2, restored.Animals.Single().Inventory!.Quantity(FoodType.Apple));
        Equal(0, restored.ObserveContainers().Count(container => container.Kind == InventoryContainerKind.DroppedResources));
        Equal(2L, restored.ResourceTotals.Withdrawn);
        Equal(2L, restored.InspectIndividual(survivor.Id)!.Lifetime.Survival.Recovered[FoodType.Apple]);
    }

    private static SpeciesDefinition Human() => new()
    {
        Name = "Human", InitialPopulation = 1, InitialSatiety = 50, MaxSatiety = 100, HungerThreshold = 75,
        MovementSpeed = 2, BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0, ReproductionEnabled = false,
        MaximumLifespanSeconds = 10000, DecisionIntervalSeconds = 1000,
        CompatibleFoodTypes = [FoodType.Apple, FoodType.Berry],
        Human = new() { InventoryCapacity = 3, DesiredFoodReserve = 1, GatherDurationSeconds = 2 },
        Hydration = new() { InitialHydration = 50, BasalWaterPerSecond = 0, WaterPerMeter = 0 }
    };

    private static FoodSourceConfig Apple() => new()
    {
        Position = new(1, 1), InitialFood = 4, Capacity = 4, ProductionIntervalSeconds = 1000,
        ProductionVariationSeconds = 0, ConsumptionDurationSeconds = 2, EnergyPerUnit = 20, HydrationPerUnit = 8
    };

    private static EcosystemConfig Config() => new()
    {
        TickSeconds = .5, IndividualVariation = 0, Species = [Human()],
        Sources = [Apple(), Apple() with { Kind = FoodSourceKind.BerryBush, FoodType = FoodType.Berry }],
        Storages = [new() { Position = new(1, 1) }]
    };

    private static EcosystemSimulation World(EcosystemConfig? config = null, Position[]? positions = null)
    {
        config ??= Config();
        return new(config, positions ?? Enumerable.Repeat(new Position(1, 1), config.Species.Sum(species => species.InitialPopulation)).ToArray());
    }

    private static async Task Gather(EcosystemSimulation world, int id, int count, int? sourceId = null)
    {
        var requests = Enumerable.Repeat<ActivityRequest<EcosystemActorContext>>(new GatherRequest(sourceId ?? world.Sources[0].Id), count)
            .Append(new WaitRequest(1000)).ToArray();
        world.AssignPlan(id, requests);
        var duration = world.Animals.Single(animal => animal.Id == id).Species.Human!.GatherDurationSeconds;
        await Steps(world, count * (int)Math.Ceiling(duration / world.Config.TickSeconds));
    }

    private static async Task Action(EcosystemSimulation world, int id, ActivityRequest<EcosystemActorContext> request)
    {
        world.AssignPlan(id, request, new WaitRequest(1000));
        await world.StepAsync();
    }

    private static int Stored(EcosystemSimulation world) => world.ObserveContainers()
        .Where(container => container.Kind == InventoryContainerKind.Storage).Sum(container => container.Inventory.Occupied);
    private static EcosystemCheckpoint RoundTrip(EcosystemCheckpoint state) =>
        JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(state))!;
    private static async Task Steps(EcosystemSimulation world, int count)
    {
        for (var index = 0; index < count; index++) await world.StepAsync();
    }
    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}, got {actual}.");
    }
}
