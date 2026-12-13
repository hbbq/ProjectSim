using System.Diagnostics;
using System.Text.Json;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;
using ProjectSim.Mechanisms;

internal static class FarmingTests
{
    private static readonly Position Home = new(10, 10);

    public static async Task PlacementAndSeedStorage()
    {
        using var world = Scenario(2);
        var humans = world.Animals.ToArray();
        var homeId = world.Settlements.Single().Id;
        foreach (var human in humans)
            world.AssignPlan(human.Id, new StartConstructionRequest(homeId, BuildingKind.FarmPlot), new WaitRequest(10000));
        await Steps(world, 1);
        Check(world.ConstructionProjects.Count == 1, "Concurrent actors created duplicate farm projects");
        var project = world.ConstructionProjects.Single();
        Check(project.Result == BuildingKind.FarmPlot && project.RequiredMaterials.Count == 0, "Farm establishment requires unexpected materials");
        Check(world.Settlements.Single().Contains(project.Position), "Plot was placed outside its settlement");
        Check(world.ObserveContainers().All(container => container.Position.DistanceTo(project.Position) >= 2), "Plot overlaps storage");
        Check(world.MaterialSources.All(source => source.Position.DistanceTo(project.Position) >= 2), "Plot overlaps a source");
        foreach (var human in humans) world.AssignPlan(human.Id, new WaitRequest(10000));
        await Establish(world, humans[0].Id, project.Id, project.Position);
        Check(world.ObserveAgriculture()!.Plots.Count == 1 && world.ConstructionProjects.Count == 0, "Establishment did not create one persistent plot");
        await Action(world, humans[1].Id, new StartConstructionRequest(homeId, BuildingKind.FarmPlot));
        Check(world.ConstructionProjects.Count == 0, "Farm preference target failed authoritative validation");
        world.AssignPlan(humans[1].Id, new WaitRequest(10000));

        var source = world.MaterialSources.Single();
        await Gather(world, humans[0].Id, 2);
        var store = world.ObserveContainers().Single(container => container.Inventory.AcceptedTypes.Contains(FoodType.RootVegetableSeed));
        world.AssignPlan(humans[0].Id, new MoveToRequest(store.Position, MovementMode.Forage),
            new DepositRequest(store.Id, FoodType.RootVegetableSeed, 2), new WaitRequest(10000));
        await Steps(world, 5);
        Equal(2, Stored(world, store.Id, FoodType.RootVegetableSeed));
        Equal(2, source.Available);
        await Action(world, humans[0].Id, new WithdrawRequest(store.Id, FoodType.RootVegetableSeed, 2));
        Equal(2, humans[0].Inventory!.Quantity(FoodType.RootVegetableSeed));
        await Action(world, humans[0].Id, new ConsumeFromInventoryRequest(FoodType.RootVegetableSeed));
        Equal(2, humans[0].Inventory!.Quantity(FoodType.RootVegetableSeed));
        Check(world.Config.Species.Single().CompatibleFoodTypes.Contains(FoodType.RootVegetableSeed) == false, "Seeds became edible");
    }

    public static async Task ReserveDemandAndAdmission()
    {
        const FoodType seed = FoodType.RootVegetableSeed;
        using var initial = Scenario(2);
        var ids = initial.Animals.Select(human => human.Id).ToArray();
        await Prepare(initial, ids[0]);
        var storage = initial.CaptureCheckpoint().Storages![1].Id;
        using var abundant = Restore(initial, saved => saved with
        {
            Config = saved.Config with
            {
                Storages = [saved.Config.Storages[0], saved.Config.Storages[1] with
                {
                    AcceptanceLimits = new Dictionary<FoodType, int> { [seed] = 4 }
                }]
            },
            Storages = [saved.Storages![0], saved.Storages[1] with { Inventory = new(new() { [seed] = 97 }) }],
            Animals = saved.Animals.Select(human => human with { Position = Home }).ToArray()
        });

        var observation = abundant.ObserveForAnimal(ids[0]);
        var decision = await Choose(observation, Ready(observation, ids[0]));
        Check(decision.Plan is [WithdrawRequest { FoodType: seed, Quantity: 2 }],
            "A prepared plot did not choose to withdraw existing seeds before gathering");
        abundant.AssignPlan(ids[0], decision.Plan!.ToArray());
        await Steps(abundant, 2);
        Equal(95, Stored(abundant, storage, seed));
        Equal(2, abundant.Animals[0].Inventory!.Quantity(seed));
        await Action(abundant, ids[0], new DepositRequest(storage, seed));
        Equal(95, Stored(abundant, storage, seed));
        Equal(2, abundant.Animals[0].Inventory!.Quantity(seed));
        using var restored = Restore(abundant);
        Equal(95, Stored(restored, storage, seed));
        Equal(4, restored.ObserveContainers().Single(container => container.Id == storage).Inventory.AcceptanceLimits![seed]);
        Equal(4, restored.MaterialSources.Single().Available);

        using var unseenStore = Restore(abundant, saved => saved with
        {
            Config = saved.Config with
            {
                Species = saved.Config.Species.Select(species => species with
                    { Perception = species.Perception with { PlantFood = 3 } }).ToArray()
            },
            Animals = saved.Animals.Select(human => human with
                { Position = new(7.1, 10), Inventory = new(new()) }).ToArray()
        });
        var unseen = unseenStore.ObserveForAnimal(ids[0]);
        Check(unseen.Builders!.Sources.Count == 1 && unseen.Containers!.All(container => container.Id != storage) &&
            unseen.Agriculture!.SeedStorages.Single().Inventory.Quantities.Count == 0,
            "The storage-check fixture leaked unseen seed stock or failed to expose a nearby wild source");
        var checkStock = await Choose(unseen, Ready(unseen, ids[0]));
        Check(checkStock.Plan is [MoveToRequest { SourceId: var nearbyStorage }, WaitRequest] && nearbyStorage == storage,
            "Humans bypassed their known store for visible wild seeds before checking stock");

        using var fragments = Restore(initial, saved => saved with
        {
            Animals = saved.Animals.Select(human => human with
                { Position = Home, Inventory = new(new() { [seed] = 1 }) }).ToArray()
        });
        var fragmentObservation = fragments.ObserveForAnimal(ids[0]);
        var consolidation = await Choose(fragmentObservation, Ready(fragmentObservation, ids[0]));
        Check(consolidation.Plan is [DepositRequest { FoodType: seed, Quantity: 1 }],
            "Nearby growers could not combine partial seed holdings through shared storage");
        await Action(fragments, ids[0], consolidation.Plan!.Single());
        var otherObservation = fragments.ObserveForAnimal(ids[1]);
        var withdrawal = await Choose(otherObservation, Ready(otherObservation, ids[1]));
        Check(withdrawal.Plan is [WithdrawRequest { FoodType: seed, Quantity: 1 }], "A grower did not complete their seed holding");
        await Action(fragments, ids[1], withdrawal.Plan!.Single());
        Equal(2, fragments.Animals[1].Inventory!.Quantity(seed));

        var dropId = initial.CaptureCheckpoint().LastAllocatedEntityId + 1;
        using var dropped = Restore(initial, saved => saved with
        {
            LastAllocatedEntityId = dropId,
            Storages = [..saved.Storages!, new(dropId, new(new() { [seed] = 2 }), Home, 2)],
            Animals = saved.Animals.Select(human => human with { Position = Home }).ToArray()
        });
        var droppedObservation = dropped.ObserveForAnimal(ids[0]);
        var collect = await Choose(droppedObservation, Ready(droppedObservation, ids[0]));
        Check(collect.Plan is [WithdrawRequest { FoodType: seed, Quantity: 2, TargetId: var collected }] && collected == dropId,
            "Humans bypassed nearby dropped seeds for a new harvest from a wild source");
        await Action(dropped, ids[0], collect.Plan!.Single());
        Equal(2, dropped.Animals[0].Inventory!.Quantity(seed));
        Equal(4, dropped.MaterialSources.Single().Available);
        Check(dropped.ObserveContainers().All(container => container.Id != dropId), "Empty drop remained after recovering seeds");

        using var growing = Restore(initial, saved => saved with
        {
            Storages = [saved.Storages![0], saved.Storages[1] with { Inventory = new(new() { [seed] = 4 }) }],
            Agriculture = saved.Agriculture!.Select(plot => plot with
                { State = PlotState.Growing, SownAt = saved.SimulatedSeconds, SownById = ids[0] }).ToArray(),
            Animals = saved.Animals.Select(human => human with { Position = Home }).ToArray()
        });
        var noDemand = growing.ObserveForAnimal(ids[0]);
        var idle = await Choose(noDemand, Ready(noDemand, ids[0]));
        Check(idle.Plan?.Any(request => request is GatherMaterialRequest) != true,
            "Humans gathered beyond the configured reserve while a plot was growing");

        static AnimalState Ready(WorldObservation view, int id) => view.Animals.Single(animal => animal.Id == id) with
        {
            HasPlan = false, Behavior = AnimalBehavior.None
        };
    }

    public static async Task SowingReservationsAndDeath()
    {
        using var world = Scenario(2);
        var ids = world.Animals.Select(human => human.Id).ToArray();
        var plot = await Prepare(world, ids[0]);
        await Gather(world, ids[0], 2);
        await Gather(world, ids[1], 2);
        foreach (var id in ids)
            world.AssignPlan(id, new MoveToRequest(plot.Position, MovementMode.Forage), new WaitRequest(10000));
        await Steps(world, 5);
        foreach (var id in ids)
            world.AssignPlan(id, new SowCropRequest(plot.Id), new WaitRequest(10000));
        await Steps(world, 1);
        Equal(1, ids.Count(id => world.Actor(id).Execution.Current is SowCropActivity { Status: ActivityStatus.Running }));
        Equal(2, world.Animals.Sum(human => human.Inventory!.Quantity(FoodType.RootVegetableSeed)));
        var sower = ids.Single(id => world.Actor(id).Execution.Current is SowCropActivity { Status: ActivityStatus.Running });
        foreach (var id in ids.Where(id => id != sower)) world.AssignPlan(id, new WaitRequest(10000));
        Check(world.ObserveAgriculture()!.Plots.Single().SowingReserved, "Sowing failed to reserve the plot");
        using (var interrupted = Restore(world))
        {
            interrupted.AbortPlan(sower);
            interrupted.AbortPlan(sower);
            Equal(4, interrupted.Animals.Sum(human => human.Inventory!.Quantity(FoodType.RootVegetableSeed)));
            Equal(PlotState.Prepared, interrupted.ObserveAgriculture()!.Plots.Single().State);
            Check(!interrupted.ObserveAgriculture()!.Plots.Single().SowingReserved, "Abort left a plot locked");
        }
        using (var died = Restore(world, saved => saved with
        {
            Animals = saved.Animals.Select(human => human.Id == sower
                ? human with { MaximumLifespanSeconds = saved.SimulatedSeconds + 1 } : human).ToArray()
        }))
        {
            await Steps(died, 1);
            Equal(PlotState.Prepared, died.ObserveAgriculture()!.Plots.Single().State);
            Equal(2, died.ObserveContainers().Where(container => container.Kind == InventoryContainerKind.DroppedResources)
                .Sum(container => container.Inventory.Quantities.GetValueOrDefault(FoodType.RootVegetableSeed)));
        }
        using var completed = Restore(world);
        await Steps(completed, 2);
        Equal(PlotState.Growing, completed.ObserveAgriculture()!.Plots.Single().State);
        Equal(1L, completed.AgricultureTotals.CropsSown);
        Equal(2, completed.Animals.Sum(human => human.Inventory!.Quantity(FoodType.RootVegetableSeed)));
        await Action(completed, ids.First(id => id != sower), new SowCropRequest(plot.Id));
        Equal(1L, completed.AgricultureTotals.CropsSown);
    }

    public static async Task GrowthHarvestAndReuse()
    {
        using var world = Scenario(2);
        var ids = world.Animals.Select(human => human.Id).ToArray();
        var plot = await Prepare(world, ids[0]);
        await Action(world, ids[0], new SowCropRequest(plot.Id));
        Equal(PlotState.Prepared, world.ObserveAgriculture()!.Plots.Single().State);
        await Gather(world, ids[0], 2);
        await Action(world, ids[0], new SowCropRequest(plot.Id));
        Equal(2, world.Animals.First().Inventory!.Quantity(FoodType.RootVegetableSeed));
        Equal(PlotState.Prepared, world.ObserveAgriculture()!.Plots.Single().State);
        world.AssignPlan(ids[0], new MoveToRequest(plot.Position, MovementMode.Forage), new SowCropRequest(plot.Id), new WaitRequest(10000));
        await Until(world, () => world.ObserveAgriculture()!.Plots.Single().State == PlotState.Growing);
        await Steps(world, 5);
        var growing = world.ObserveAgriculture()!.Plots.Single();
        Check(growing.GrowthProgress > 0 && growing.GrowthProgress < 1, "Growth failed to track simulated time");
        await MeasureTickOverhead(world);
        var clock = world.Clock.SimulatedSeconds;
        using (var ordinaryPlayback = new SimulationSession<EcosystemSimulation>(() => Restore(world)))
        using (var fastPlayback = new SimulationSession<EcosystemSimulation>(() => Restore(world)))
        {
            for (var index = 0; index < 20; index++) Check(!fastPlayback.Pump(), "A paused world advanced crop growth");
            Equal(growing.GrowthProgress, fastPlayback.Simulation.ObserveAgriculture()!.Plots.Single().GrowthProgress);
            ordinaryPlayback.SetSpeed(1);
            fastPlayback.SetSpeed(100);
            ordinaryPlayback.Start();
            fastPlayback.Start();
            for (var index = 0; index < 4; index++)
            {
                Check(ordinaryPlayback.Pump() && fastPlayback.Pump(), "An eligible simulation step failed");
            }
            Equal(ordinaryPlayback.Simulation.Clock.SimulatedSeconds, fastPlayback.Simulation.Clock.SimulatedSeconds);
            Equal(ordinaryPlayback.Simulation.ObserveAgriculture()!.Plots.Single().GrowthProgress,
                fastPlayback.Simulation.ObserveAgriculture()!.Plots.Single().GrowthProgress);
        }
        using var restored = Restore(world);
        Equal(clock, restored.Clock.SimulatedSeconds);
        Equal(growing.GrowthProgress, restored.ObserveAgriculture()!.Plots.Single().GrowthProgress);
        await Until(restored, () => restored.ObserveAgriculture()!.Plots.Single().State == PlotState.ReadyToHarvest);
        Equal(1L, restored.AgricultureTotals.CropsMatured);
        Equal(12L, restored.AgricultureTotals.FoodProduced);
        using var mature = Restore(restored);
        await Steps(mature, 20);
        Equal(1L, mature.AgricultureTotals.CropsMatured);
        Equal(12, mature.ObserveAgriculture()!.Plots.Single().RemainingFood);
        Equal(4, mature.ObserveAgriculture()!.Plots.Single().RemainingSeeds);
        var harvestObservation = mature.ObserveForAnimal(ids[0]);
        var hungryHarvester = harvestObservation.Animals.Single(human => human.Id == ids[0]) with
        {
            HasPlan = false, Behavior = AnimalBehavior.None, Satiety = 1
        };
        var urgentHarvest = await Choose(harvestObservation, hungryHarvester);
        Check(urgentHarvest.Plan!.Any(request => request is HarvestCropRequest), "A hungry human ignored mature cultivated food");
        var reserveHarvest = await Choose(harvestObservation, hungryHarvester with
        {
            Satiety = 160, Human = hungryHarvester.Human! with { DesiredFoodReserve = 3 }
        });
        Check(reserveHarvest.Plan!.Any(request => request is HarvestCropRequest), "A personal food reserve could not use mature cultivated food");

        foreach (var id in ids)
            mature.AssignPlan(id, new MoveToRequest(plot.Position, MovementMode.Forage), new WaitRequest(10000));
        await Steps(mature, 5);
        foreach (var id in ids)
            mature.AssignPlan(id, new HarvestCropRequest(plot.Id, FoodType.RootVegetable), new WaitRequest(10000));
        await Steps(mature, 1);
        using (var cancelled = Restore(mature))
        {
            foreach (var id in ids) cancelled.AbortPlan(id);
            Equal(12, cancelled.ObserveAgriculture()!.Plots.Single().RemainingFood);
        }
        await Steps(mature, 1);
        Equal(10, mature.ObserveAgriculture()!.Plots.Single().RemainingFood);
        Equal(2, mature.Animals.Sum(human => human.Inventory!.Quantity(FoodType.RootVegetable)));
        using var partial = Restore(mature);
        Equal(10, partial.ObserveAgriculture()!.Plots.Single().RemainingFood);
        await Steps(partial, 20);
        Equal(10, partial.ObserveAgriculture()!.Plots.Single().RemainingFood);

        var actor = partial.Animals.Single(human => human.Id == ids[0]);
        var satiety = actor.Satiety;
        var hydration = actor.Hydration;
        partial.AssignPlan(actor.Id, new ConsumeFromInventoryRequest(FoodType.RootVegetable), new WaitRequest(10000));
        await Steps(partial, 2);
        Equal(satiety + 40, actor.Satiety);
        Equal(Math.Min(actor.Species.Hydration.MaxHydration, hydration + 5), actor.Hydration);
        Equal(1L, partial.AgricultureTotals.RootVegetablesConsumed);
        var foodStore = partial.ObserveContainers().Single(container => container.Inventory.AcceptedTypes.Contains(FoodType.RootVegetable));
        for (var unit = 0; unit < 10; unit++)
        {
            partial.AssignPlan(actor.Id, new MoveToRequest(plot.Position, MovementMode.Forage),
                new HarvestCropRequest(plot.Id, FoodType.RootVegetable), new MoveToRequest(foodStore.Position, MovementMode.Forage),
                new DepositRequest(foodStore.Id, FoodType.RootVegetable), new WaitRequest(10000));
            await Steps(partial, 10);
        }
        partial.AssignPlan(actor.Id, new MoveToRequest(plot.Position, MovementMode.Forage),
            new HarvestCropRequest(plot.Id, FoodType.RootVegetableSeed), new HarvestCropRequest(plot.Id, FoodType.RootVegetableSeed),
            new HarvestCropRequest(plot.Id, FoodType.RootVegetableSeed), new HarvestCropRequest(plot.Id, FoodType.RootVegetableSeed), new WaitRequest(10000));
        await Steps(partial, 12);
        Equal(PlotState.Prepared, partial.ObserveAgriculture()!.Plots.Single().State);
        Equal(12L, partial.AgricultureTotals.FoodHarvested);
        Equal(4L, partial.AgricultureTotals.SeedsHarvested);
        Equal(10, Stored(partial, foodStore.Id, FoodType.RootVegetable));
        await Action(partial, actor.Id, new SowCropRequest(plot.Id));
        await Steps(partial, 2);
        Equal(PlotState.Growing, partial.ObserveAgriculture()!.Plots.Single().State);
        Equal(2, actor.Inventory!.Quantity(FoodType.RootVegetableSeed));
        Equal(2L, partial.AgricultureTotals.CropsSown);
        Equal(2L, partial.AgricultureTotals.SeedsGathered);
        Check(partial.AgricultureTotals.WorkSeconds > 0, "Agricultural work was not measured");
        var milestones = partial.DrainAgricultureEvents();
        foreach (var type in new[] { "FirstFarmPlotEstablished", "FirstCropSown", "FirstCultivatedCropHarvested" })
        {
            var milestone = milestones.Single(item => item.Type == type);
            Equal(plot.Id, milestone.PlotId);
            Check(ids.Contains(milestone.IndividualId) && !string.IsNullOrWhiteSpace(milestone.DisplayName), "Agricultural history lost the contributor identity");
        }
    }

    public static async Task MigrationPreservesBoundary()
    {
        var priorConfig = ForeverWorldBuilders.LabConfig;
        var config = priorConfig with
        {
            Species = [ForeverWorldHumans.Human with { InitialPopulation = 2, DecisionIntervalSeconds = 10000, ThreatSpecies = [] }],
            Spawners = []
        };
        using var initial = new EcosystemSimulation(config, [config.MaterialSources[0].Position, config.Settlements[0].Position]);
        var initialSave = initial.CaptureCheckpoint();
        initialSave.Storages![0] = initialSave.Storages[0] with
        {
            Inventory = new(new() { [FoodType.Apple] = 3, [FoodType.Berry] = 2 })
        };
        initialSave.Storages[1] = initialSave.Storages[1] with
        {
            Inventory = new(new() { [FoodType.Wood] = 7, [FoodType.Stone] = 2 })
        };
        using var original = EcosystemSimulation.RestoreCheckpoint(initialSave with
        {
            Animals = initialSave.Animals.Select(human => human with { HomeSettlementId = initial.Settlements.Single().Id }).ToArray()
        });
        var ids = original.Animals.Select(human => human.Id).ToArray();
        original.AssignPlan(ids[0], new GatherMaterialRequest(original.MaterialSources[0].Id), new WaitRequest(10000));
        original.AssignPlan(ids[1], new StartConstructionRequest(original.Settlements.Single().Id), new WaitRequest(10000));
        await Steps(original, 1);
        Equal(1, original.ConstructionProjects.Count);
        Check(original.Actor(ids[0]).Execution.Current is GatherMaterialActivity { Status: ActivityStatus.Running }, "Migration fixture lacks an active resource reservation");
        var before = original.CaptureCheckpoint();
        var result = ForeverWorldAgriculture.Upgrade(before);
        using var restored = EcosystemSimulation.RestoreCheckpoint(result.Checkpoint);
        Equal(before.Tick, restored.Clock.Tick);
        Equal(before.SimulatedSeconds, restored.Clock.SimulatedSeconds);
        Equal(before.WorldRandomState, result.Checkpoint.WorldRandomState);
        Equal(before.ExecutionRandomState, result.Checkpoint.ExecutionRandomState);
        Equal(before.NextHistoryAt, result.Checkpoint.NextHistoryAt);
        Equal(before.LastAllocatedEntityId + 6, result.Checkpoint.LastAllocatedEntityId);
        Equal(JsonSerializer.Serialize(before.Animals), JsonSerializer.Serialize(result.Checkpoint.Animals));
        Equal(JsonSerializer.Serialize(before.Storages), JsonSerializer.Serialize(result.Checkpoint.Storages));
        Equal(JsonSerializer.Serialize(before.Builders!.Projects), JsonSerializer.Serialize(result.Checkpoint.Builders!.Projects));
        Equal(JsonSerializer.Serialize(before.Builders.Sources), JsonSerializer.Serialize(result.Checkpoint.Builders.Sources.Take(before.Builders.Sources.Length)));
        Equal(6, restored.MaterialSources.Count(source => source.Config.Resource == FoodType.RootVegetableSeed));
        Equal(24, restored.MaterialSources.Where(source => source.Config.Resource == FoodType.RootVegetableSeed).Sum(source => source.Available));
        Equal(0, restored.ObserveAgriculture()!.Plots.Count);
        Equal(0, restored.Animals.Sum(human => human.Inventory!.Quantity(FoodType.RootVegetableSeed)));
        Equal(0, restored.ObserveContainers().Sum(container => container.Inventory.Quantities.GetValueOrDefault(FoodType.RootVegetable)));
        Equal(50, restored.ObserveContainers().Single(container => container.Id == result.Report.FoodStorageId).Inventory.Capacity);
        Equal(100, restored.ObserveContainers().Single(container => container.Id == result.Report.SeedStorageId).Inventory.Capacity);
        Check(restored.ObserveContainers().Single(container => container.Id == result.Report.FoodStorageId).Inventory.AcceptedTypes.Contains(FoodType.RootVegetable), "Food storage did not gain cultivated food acceptance");
        restored.AbortPlan(ids[0]);
        Equal(before.Config.MaterialSources[0].Capacity, restored.MaterialSources[0].Available);
        await Steps(restored, 1);
        Equal(before.Tick + 1, restored.Clock.Tick);
        Equal(DecisionTimingPolicy.Asynchronous, restored.Actor(ids[0]).Settings.Policy);
    }
    public static async Task BehaviorPriorities()
    {
        using var world = Scenario(2);
        var id = world.Animals.First().Id;
        await Prepare(world, id);
        await Gather(world, id, 2);
        var observation = world.ObserveForAnimal(id);
        var human = observation.Animals.Single(animal => animal.Id == id) with { HasPlan = false, Behavior = AnimalBehavior.None };
        var farming = await Choose(observation, human);
        Check(farming.Behavior.Kind == AnimalBehavior.Farming && farming.Plan!.Any(request => request is SowCropRequest),
            "A prepared plot and carried seeds failed to select sowing");
        var active = human with { HasPlan = true, Activity = "SowCrop", Behavior = AnimalBehavior.Farming };
        var kept = await Choose(observation, active);
        Check(kept.Plan is null && kept.Behavior.Kind == AnimalBehavior.Farming, "An ordinary decision interrupted sowing");
        var hungry = await Choose(observation, active with { Satiety = 1 });
        Check(hungry.Behavior.Kind == AnimalBehavior.SearchForFood, "Farming suppressed urgent hunger");
        var thirsty = await Choose(observation, active with { Hydration = 1 });
        Check(thirsty.Behavior.Kind == AnimalBehavior.SearchForWater, "Farming suppressed urgent thirst");
        var predator = human with { Id = id + 1000, Human = null, X = human.X + 1 };
        var fleeing = await Choose(observation with { Animals = observation.Animals.Append(predator).ToArray() }, active with
        {
            DetectedEntities = [new(predator.Id, DetectionKind.Predator)]
        });
        Check(fleeing.Behavior.Kind == AnimalBehavior.Flee, "Farming suppressed fleeing");
        var resting = await Choose(observation, human with
        {
            HasPlan = true, Activity = "Rest", Behavior = AnimalBehavior.Rest, BehaviorExpiresAt = world.Clock.SimulatedSeconds + 60
        });
        Check(resting.Plan is null && resting.Behavior.Kind == AnimalBehavior.Rest, "Farming interrupted ongoing leisure");
        var night = await Choose(observation with { WorldTime = new(1, 0, 0, DaylightPhase.Night, 1) }, human);
        Check(night.Behavior.Kind == AnimalBehavior.Rest, "A human initiated routine farming at night");
    }

    private static async Task<AnimalDecision> Choose(WorldObservation observation, AnimalState human)
    {
        var result = await new ForagingController().DecideAsync(observation with
        {
            Animals = observation.Animals.Where(animal => animal.Id != human.Id).Append(human).ToArray()
        }, new(1, human.Id, 1, 0, null, DecisionTimingPolicy.Asynchronous), default);
        return result as AnimalDecision ?? throw new InvalidOperationException("Expected a human behavior decision");
    }
    public static async Task AutonomousCycle()
    {
        using var world = Scenario(2, automate: true);
        var timer = Stopwatch.StartNew();
        for (var tick = 0; tick < 3000 && world.AgricultureTotals.SeedsHarvested == 0; tick++)
        {
            await world.StepAsync();
            if (tick % 20 == 0) await Task.Delay(1);
        }
        Check(world.AgricultureTotals.PlotsEstablished > 0, "Autonomous humans failed to establish a farm");
        Check(world.AgricultureTotals.CropsSown > 0 && world.AgricultureTotals.FoodHarvested > 0 && world.AgricultureTotals.SeedsHarvested > 0,
            "The representative asynchronous scenario failed to complete agriculture. " + string.Join(" | ", world.Observe().Animals.Select(human => $"{human.Id} {human.Behavior} {human.Activity} {human.DecisionError}")));
        Check(world.AgricultureTotals.SeedsGathered <= 4, "Seed collection exceeded the finite wild supply");
        Console.WriteLine($"  Autonomous agriculture produced {world.AgricultureTotals.FoodHarvested} food and {world.AgricultureTotals.SeedsHarvested} seeds by {world.Clock.SimulatedSeconds:F0} simulated seconds in {timer.Elapsed.TotalMilliseconds:F0} ms.");
    }

    private static EcosystemSimulation Scenario(int population, bool automate = false)
    {
        var species = ForeverWorldHumans.Human with
        {
            InitialPopulation = population, InitialSatiety = 160, MaximumLifespanSeconds = 1000000,
            BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0, ReproductionEnabled = false,
            MovementSpeed = 5, ThreatSpecies = [], DecisionIntervalSeconds = automate ? 1 : 10000,
            CompatibleFoodTypes = [FoodType.Apple, FoodType.Berry, FoodType.RootVegetable],
            Human = new() { DesiredFoodReserve = 0, SharedStorageTarget = 12, DesignatedStorageIndex = 0,
                BuilderPreference = 0, CraftAxePreference = 0,
                DailyBehavior = new() { Day = new(1, 0, 0, 0), Night = new(1, 0, 0, 0), Dusk = new(1, 0, 0, 0) } },
            Hydration = new() { InitialHydration = 80, BasalWaterPerSecond = 0, WaterPerMeter = 0 },
            Behavior = new() { MinRestSeconds = 2, MaxRestSeconds = 2 }
        };
        var config = new EcosystemConfig
        {
            Width = 30, Height = 30, TickSeconds = 1, IndividualVariation = 0, Sources = [], Species = [species],
            DecisionPolicy = automate ? DecisionTimingPolicy.Asynchronous : DecisionTimingPolicy.Synchronous,
            RequireAsynchronousDecisions = automate,
            DayNight = new() { DawnHour = 0, DayHour = .01, DuskHour = 23, NightHour = 23.5 },
            Agriculture = new() { EstablishmentSeconds = 6, Preference = 1, Crop = new()
                { GrowthDurationSeconds = 12, SowingSeconds = 3, HarvestSecondsPerUnit = 2 } },
            MaterialSources = [new() { Position = Home, Resource = FoodType.RootVegetableSeed, Capacity = 4,
                GatherDurationSeconds = 2, ReplenishmentSeconds = null }],
            Storages = [new() { Position = new(10, 11), AcceptedTypes = [FoodType.Apple, FoodType.Berry, FoodType.RootVegetable], Capacity = 50 },
                new() { Position = new(11, 10), AcceptedTypes = [FoodType.Wood, FoodType.Stone, FoodType.RootVegetableSeed], Capacity = 100 }],
            Settlements = [new() { Name = "First Settlement", Position = Home, Radius = 9, AssociatedStorageIndexes = [0, 1] }]
        };
        using var initial = new EcosystemSimulation(config, Enumerable.Repeat(Home, population).ToArray());
        var saved = initial.CaptureCheckpoint();
        var world = EcosystemSimulation.RestoreCheckpoint(saved with
        {
            Animals = saved.Animals.Select(human => human with { HomeSettlementId = initial.Settlements.Single().Id }).ToArray()
        });
        if (!automate)
            foreach (var human in world.Animals)
            {
                world.AssignPlan(human.Id, new WaitRequest(10000));
            }
        return world;
    }

    private static async Task MeasureTickOverhead(EcosystemSimulation world)
    {
        EcosystemCheckpoint IdleCopy(EcosystemCheckpoint saved, bool retainPlot) => saved with
        {
            Config = saved.Config with
            {
                Agriculture = saved.Config.Agriculture! with
                {
                    Crop = saved.Config.Agriculture!.Crop with { GrowthDurationSeconds = 172800 }
                }
            },
            Agriculture = retainPlot ? saved.Agriculture : [],
            Observability = saved.Observability! with { PendingAgricultureEvents = [] }
        };
        using var baseline = Restore(world, saved => IdleCopy(saved, false));
        using var cultivated = Restore(world, saved => IdleCopy(saved, true));
        await Steps(baseline, 100);
        await Steps(cultivated, 100);
        var timer = Stopwatch.StartNew();
        await Steps(baseline, 2000);
        var baselineMilliseconds = timer.Elapsed.TotalMilliseconds;
        timer.Restart();
        await Steps(cultivated, 2000);
        Console.WriteLine($"  Agriculture tick sample, two idle humans and 2,000 fixed steps: no plots {baselineMilliseconds:F2} ms, one growing plot {timer.Elapsed.TotalMilliseconds:F2} ms. Controller and viewer work excluded.");
    }
    private static async Task<FarmPlotState> Prepare(EcosystemSimulation world, int id)
    {
        await Action(world, id, new StartConstructionRequest(world.Settlements.Single().Id, BuildingKind.FarmPlot));
        var project = world.ConstructionProjects.Single();
        await Establish(world, id, project.Id, project.Position);
        return world.ObserveAgriculture()!.Plots.Single();
    }

    private static async Task Establish(EcosystemSimulation world, int id, int project, Position position)
    {
        world.AssignPlan(id, new MoveToRequest(position, MovementMode.Forage), new BuildRequest(project, 6), new WaitRequest(10000));
        await Steps(world, 10);
    }

    private static async Task Gather(EcosystemSimulation world, int id, int quantity)
    {
        var source = world.MaterialSources.Single();
        var requests = new List<ActivityRequest<EcosystemActorContext>> { new MoveToRequest(source.Position, MovementMode.Forage) };
        requests.AddRange(Enumerable.Range(0, quantity).Select(_ => new GatherMaterialRequest(source.Id)));
        requests.Add(new WaitRequest(10000));
        world.AssignPlan(id, requests.ToArray());
        await Steps(world, quantity * 2 + 5);
    }

    private static EcosystemSimulation Restore(EcosystemSimulation world, Func<EcosystemCheckpoint, EcosystemCheckpoint>? edit = null)
    {
        var saved = world.CaptureCheckpoint();
        var detached = JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(edit?.Invoke(saved) ?? saved))!;
        var restored = EcosystemSimulation.RestoreCheckpoint(detached);
        return restored;
    }

    private static int Stored(EcosystemSimulation world, int id, FoodType resource) => world.ObserveContainers()
        .Single(container => container.Id == id).Inventory.Quantities.GetValueOrDefault(resource);

    private static async Task Action(EcosystemSimulation world, int id, ActivityRequest<EcosystemActorContext> request)
    {
        world.AssignPlan(id, request, new WaitRequest(10000));
        await Steps(world, 1);
    }

    private static async Task Until(EcosystemSimulation world, Func<bool> condition)
    {
        for (var index = 0; index < 100 && !condition(); index++) await world.StepAsync();
        Check(condition(), "Expected activity failed to complete within the test boundary");
    }

    private static async Task Steps(EcosystemSimulation world, int count)
    {
        for (var index = 0; index < count; index++) await world.StepAsync();
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
