using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;
using ProjectSim.Mechanisms;

internal static class BuilderTests
{
    private static readonly Position Home = new(10, 10);

    public static async Task MaterialsCraftingAndDeath()
    {
        using var world = Scenario(1, lifespan: 181);
        var human = world.Animals.Single();
        var id = human.Id;
        var storage = world.ObserveContainers().Single(container => container.Inventory.AcceptedTypes.Contains(FoodType.Wood) && container.Kind == InventoryContainerKind.Storage);
        var wood = world.MaterialSources.Single(source => source.Config.Resource == FoodType.Wood);
        var stone = world.MaterialSources.Single(source => source.Config.Resource == FoodType.Stone);

        world.AssignPlan(id, new GatherMaterialRequest(wood.Id), new WaitRequest(1000));
        await Steps(world, 1);
        Equal(7, wood.Available);
        Equal(1, human.Inventory!.Occupied);
        using (var interrupted = Restore(world))
        {
            interrupted.AbortPlan(id);
            interrupted.AbortPlan(id);
            Equal(8, interrupted.MaterialSources.Single(source => source.Id == wood.Id).Available);
            Equal(0, interrupted.Animals.Single().Inventory!.Occupied);
        }
        await Steps(world, 29);
        Equal(1, human.Inventory.Quantity(FoodType.Wood));
        await Action(world, id, new DepositRequest(storage.Id, FoodType.Wood));
        Equal(13, Stored(world, storage.Id, FoodType.Wood));
        await Action(world, id, new WithdrawRequest(storage.Id, FoodType.Stone, 8));
        Equal(0, human.Inventory.Occupied);
        Equal(12, Stored(world, storage.Id, FoodType.Stone));

        world.AssignPlan(id, new WithdrawRequest(storage.Id, FoodType.Wood, 2), new WithdrawRequest(storage.Id, FoodType.Stone, 2),
            new CraftRequest(RecipeKind.StoneAxe), new WaitRequest(1000));
        await Steps(world, 1);
        Equal(4, human.Inventory.Occupied);
        Equal(0, human.Inventory.Quantity(FoodType.Wood));
        Equal(0, human.Inventory.Quantity(FoodType.StoneAxe));
        using (var cancelled = Restore(world))
        {
            cancelled.AbortPlan(id);
            Equal(2, cancelled.Animals.Single().Inventory!.Quantity(FoodType.Wood));
            Equal(2, cancelled.Animals.Single().Inventory!.Quantity(FoodType.Stone));
        }
        using var restored = Restore(world);
        await Steps(restored, 119);
        var restoredHuman = restored.Animals.Single();
        Equal(1, restoredHuman.Inventory!.Occupied);
        Equal(1, restoredHuman.Inventory.Quantity(FoodType.StoneAxe));
        Equal(1L, restored.BuilderTotals.ToolsCrafted);
        await Action(restored, id, new CraftRequest(RecipeKind.StoneAxe));
        Equal(1L, restored.BuilderTotals.ToolsCrafted);

        restored.AssignPlan(id, new GatherMaterialRequest(wood.Id), new GatherMaterialRequest(stone.Id), new WaitRequest(1000));
        await Steps(restored, 1);
        Equal<double?>(15, restored.Actor(id).Execution.Current!.DurationSeconds);
        await Steps(restored, 14);
        Equal(1, restoredHuman.Inventory.Quantity(FoodType.Wood));
        await Steps(restored, 1);
        Equal<double?>(45, restored.Actor(id).Execution.Current!.DurationSeconds);
        await Steps(restored, 14);
        Equal(0, restored.LivingAnimals);
        var remains = restored.ObserveContainers().Single(container => container.Kind == InventoryContainerKind.DroppedResources);
        Equal(1, remains.Inventory.Quantities[FoodType.StoneAxe]);
        Equal(1, remains.Inventory.Quantities[FoodType.Wood]);
        Equal(12, restored.MaterialSources.Single(source => source.Id == stone.Id).Available);
        var milestone = restored.DrainBuilderEvents().Single();
        Equal("FirstToolCrafted", milestone.Type);
        Equal(restoredHuman.DisplayName, milestone.DisplayName);
        Equal(2L, restored.BuilderTotals.WoodGathered);

        using var deathDuringCraft = Restore(world, saved => saved with
        {
            Animals = saved.Animals.Select(animal => animal with { MaximumLifespanSeconds = saved.SimulatedSeconds + 1 }).ToArray()
        });
        await Steps(deathDuringCraft, 1);
        var refunded = deathDuringCraft.ObserveContainers().Single(container => container.Kind == InventoryContainerKind.DroppedResources);
        Equal(2, refunded.Inventory.Quantities[FoodType.Wood]);
        Equal(2, refunded.Inventory.Quantities[FoodType.Stone]);
        Equal(0L, deathDuringCraft.BuilderTotals.ToolsCrafted);
    }

    public static async Task CooperativeConstructionAndShelter()
    {
        using var world = Scenario(3);
        var ids = world.Animals.Select(animal => animal.Id).ToArray();
        var home = world.Settlements.Single().Id;
        var storage = world.ObserveContainers().Single(container => container.Inventory.AcceptedTypes.Contains(FoodType.Wood) && container.Kind == InventoryContainerKind.Storage).Id;
        foreach (var id in ids) world.AssignPlan(id, new StartConstructionRequest(home), new WaitRequest(2000));
        await Steps(world, 1);
        Equal(1L, world.BuilderTotals.ProjectsInitiated);
        var project = world.ConstructionProjects.Single();
        Equal(0, world.Shelters.Count);
        foreach (var id in ids) world.AssignPlan(id, new WaitRequest(2000));
        await Action(world, ids[0], new BuildRequest(project.Id, 10));
        Equal(0d, project.CompletedWorkSeconds);
        await Deliver(world, ids[0], FoodType.Wood, 6);
        await Deliver(world, ids[1], FoodType.Wood, 6);
        await Deliver(world, ids[2], FoodType.Stone, 4);
        Equal(12, project.DeliveredMaterials[FoodType.Wood]);
        Equal(4, project.DeliveredMaterials[FoodType.Stone]);
        Equal(0, Stored(world, storage, FoodType.Wood));
        Equal(8, Stored(world, storage, FoodType.Stone));

        world.AssignPlan(ids[0], new BuildRequest(project.Id, 100));
        await Steps(world, 40);
        world.AbortPlan(ids[0]);
        world.AssignPlan(ids[0], new WaitRequest(2000));
        Equal(40d, project.CompletedWorkSeconds);
        Equal(0, world.Shelters.Count);
        world.AssignPlan(ids[1], new BuildRequest(project.Id, 600), new WaitRequest(2000));
        world.AssignPlan(ids[2], new BuildRequest(project.Id, 600), new WaitRequest(2000));
        await Steps(world, 15);
        using var restored = Restore(world);
        Equal(70d, restored.ConstructionProjects.Single().CompletedWorkSeconds);
        await Steps(restored, 264);
        Equal(598d, restored.ConstructionProjects.Single().CompletedWorkSeconds);
        Equal(0, restored.Shelters.Count);
        await Steps(restored, 1);
        var shelter = restored.Shelters.Single();
        Equal(0, restored.ConstructionProjects.Count);
        Equal(600d, restored.BuilderTotals.ConstructionWorkSeconds);
        Equal(1L, restored.BuilderTotals.BuildingsCompleted);
        using var finished = Restore(restored);
        await Steps(finished, 1);
        Equal(1, finished.Shelters.Count);
        Equal(1L, finished.BuilderTotals.BuildingsCompleted);

        foreach (var id in ids)
            finished.AssignPlan(id, new EnterShelterRequest(shelter.Id));
        await Steps(finished, 1);
        var occupants = finished.Animals.Where(animal => animal.ShelterId == shelter.Id).ToArray();
        Equal(2, occupants.Length);
        Equal(2, finished.ObserveBuilders().Shelters.Single().OccupantIds.Count);
        var outdoors = finished.Animals.Single(animal => animal.ShelterId is null);
        var resting = occupants[0];
        var waiting = occupants[1];
        var ordinaryEnergy = waiting.Satiety;
        var ordinaryWater = waiting.Hydration;
        var outdoorsEnergy = outdoors.Satiety;
        var restEnergy = resting.Satiety;
        var restWater = resting.Hydration;
        finished.AssignPlan(resting.Id, new RestInShelterRequest(shelter.Id, 10));
        finished.AssignPlan(waiting.Id, new WaitRequest(2000));
        finished.AssignPlan(outdoors.Id, new WaitRequest(2000));
        await Steps(finished, 1);
        Equal(restEnergy - .05, resting.Satiety);
        Equal(restWater - .025, resting.Hydration);
        Equal(ordinaryEnergy - .1, waiting.Satiety);
        Equal(ordinaryWater - .05, waiting.Hydration);
        Equal(outdoorsEnergy - .1, outdoors.Satiety);

        using var restingWorld = Restore(finished);
        var restoredResting = restingWorld.Animals.Single(animal => animal.Id == resting.Id);
        Equal<int?>(shelter.Id, restoredResting.ShelterId);
        Equal(shelter.Position, restoredResting.Position);
        Equal(resting.DisplayName, restoredResting.DisplayName);
        Equal(1d, restingWorld.BuilderTotals.ShelterRestingSeconds);
        restingWorld.AbortPlan(resting.Id);
        Equal<int?>(null, restoredResting.ShelterId);
        restingWorld.AssignPlan(waiting.Id, new EnterShelterRequest(shelter.Id));
        await Steps(restingWorld, 1);
        Equal(1, restingWorld.ObserveBuilders().Shelters.Single().OccupantIds.Count);
        restingWorld.RemoveAnimal(waiting.Id);
        Equal(0, restingWorld.ObserveBuilders().Shelters.Single().OccupantIds.Count);
        Equal(2, restingWorld.DrainBuilderEvents().Length);

        async Task Deliver(EcosystemSimulation simulation, int id, FoodType resource, int quantity)
        {
            simulation.AssignPlan(id, new MoveToRequest(Home, MovementMode.Forage),
                new WithdrawRequest(storage, resource, quantity), new MoveToRequest(project.Position, MovementMode.Forage),
                new DeliverMaterialRequest(project.Id, resource, quantity), new WaitRequest(2000));
            await Steps(simulation, 13);
        }
    }

    public static async Task MigrationPreservesBoundary()
    {
        var config = ForeverWorldHumans.LabConfig with
        {
            Species = [ForeverWorldHumans.Human with { InitialPopulation = 1, DecisionIntervalSeconds = 1000, ThreatSpecies = [] }],
            Spawners = []
        };
        using var original = new EcosystemSimulation(config, [new(82, 55)]);
        var id = original.Animals.Single().Id;
        original.AssignPlan(id, new MoveToRequest(original.Sources[0].Position, MovementMode.Forage),
            new GatherRequest(original.Sources[0].Id), new WaitRequest(1000));
        for (var index = 0; index < 300 && original.Actor(id).Execution.Current is not GatherActivity; index++)
            await original.StepAsync();
        Equal("Gather", original.Actor(id).Execution.Current!.Name);
        var captured = original.CaptureCheckpoint();
        var previous = captured with
        {
            Builders = null,
            Animals = captured.Animals.Select(animal => animal with
            {
                DisplayName = null, Individual = animal.Individual! with { DisplayName = null }
            }).ToArray()
        };
        var migrated = ForeverWorldBuilders.Introduce(previous);
        using var restored = EcosystemSimulation.RestoreCheckpoint(migrated.Checkpoint);
        Equal(previous.LastAllocatedEntityId + 31, migrated.Checkpoint.LastAllocatedEntityId);
        Equal(previous.WorldRandomState, migrated.Checkpoint.WorldRandomState);
        Equal(previous.ExecutionRandomState, migrated.Checkpoint.ExecutionRandomState);
        Equal(previous.Tick, restored.Clock.Tick);
        Equal(previous.SimulatedSeconds, restored.Clock.SimulatedSeconds);
        Equal(previous.Animals[0].Actor.Plan.Current!.ElapsedSeconds, restored.Actor(id).Execution.Current!.ElapsedSeconds);
        Equal(previous.Sources[0].AvailableFood, restored.Sources[0].Food);
        Equal(18, restored.MaterialSources.Count(source => source.Config.Resource == FoodType.Wood));
        Equal(12, restored.MaterialSources.Count(source => source.Config.Resource == FoodType.Stone));
        Equal(0, restored.ConstructionProjects.Count);
        Equal(0, restored.Shelters.Count);
        Equal(0, restored.Animals.Single().Inventory!.Quantity(FoodType.StoneAxe));
        Equal(HumanNames.Select(config.Seed, id), restored.Animals.Single().DisplayName);
        Equal(restored.Animals.Single().DisplayName, restored.InspectIndividual(id)!.DisplayName);
        await restored.StepAsync();
        Equal(previous.Tick + 1, restored.Clock.Tick);
        Equal(DecisionTimingPolicy.Asynchronous, restored.Actor(id).Settings.Policy);
    }

    private static EcosystemSimulation Scenario(int population, double lifespan = 10000)
    {
        var species = ForeverWorldHumans.Human with
        {
            InitialPopulation = population, InitialSatiety = 200, BasalEnergyPerSecond = .1, MovementEnergyPerMeter = 0,
            MaximumLifespanSeconds = lifespan, ReproductionEnabled = false, DecisionIntervalSeconds = 5000,
            MovementSpeed = 5, ThreatSpecies = [],
            Hydration = new() { MaxHydration = 100, InitialHydration = 100, BasalWaterPerSecond = .05, WaterPerMeter = 0 }
        };
        var config = new EcosystemConfig
        {
            Experiment = ExperimentKind.AppleWorld, TickSeconds = 1, IndividualVariation = 0,
            Species = [species], Sources = [], HistoryIntervalSeconds = 10,
            MaterialSources = [new() { Position = Home }, new() { Position = Home, Resource = FoodType.Stone,
                Capacity = 12, GatherDurationSeconds = 45, ReplenishmentSeconds = null }],
            Storages = [new() { Position = Home },
                new() { Position = Home, Capacity = 100, AcceptedTypes = [FoodType.Wood, FoodType.Stone] }],
            Settlements = [new() { Name = "First Settlement", Position = Home, Radius = 9, AssociatedStorageIndexes = [0, 1] }]
        };
        using var original = new EcosystemSimulation(config, Enumerable.Repeat(Home, population).ToArray());
        var saved = original.CaptureCheckpoint();
        saved.Storages![1] = saved.Storages[1] with
        {
            Inventory = new(new() { [FoodType.Wood] = 12, [FoodType.Stone] = 12 })
        };
        return EcosystemSimulation.RestoreCheckpoint(saved with
        {
            Animals = saved.Animals.Select(animal => animal with { HomeSettlementId = original.Settlements.Single().Id }).ToArray()
        });
    }

    private static EcosystemSimulation Restore(EcosystemSimulation world, Func<EcosystemCheckpoint, EcosystemCheckpoint>? edit = null)
    {
        var original = world.CaptureCheckpoint();
        var saved = JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(edit?.Invoke(original) ?? original))!;
        return EcosystemSimulation.RestoreCheckpoint(saved);
    }

    private static int Stored(EcosystemSimulation world, int id, FoodType resource) => world.ObserveContainers()
        .Single(container => container.Id == id).Inventory.Quantities.GetValueOrDefault(resource);

    private static async Task Action(EcosystemSimulation world, int id, ActivityRequest<EcosystemActorContext> request)
    {
        world.AssignPlan(id, request, new WaitRequest(2000));
        await Steps(world, 1);
    }

    private static async Task Steps(EcosystemSimulation world, int count)
    {
        for (var i = 0; i < count; i++) await world.StepAsync();
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}, got {actual}.");
    }
}
