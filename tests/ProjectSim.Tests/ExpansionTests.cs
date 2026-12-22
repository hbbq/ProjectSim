using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;
using ProjectSim.Mechanisms;

internal static class ExpansionTests
{
    private static readonly Position Home = new(12, 12);
    private const FoodType Root = FoodType.RootVegetable;
    private const FoodType Seed = FoodType.RootVegetableSeed;

    public static async Task CropCommitmentsAndPlotTargets()
    {
        using var baseline = Scenario(5);
        var homeId = baseline.Settlements.Single().Id;
        var ids = baseline.Animals.Select(animal => animal.Id).ToArray();
        using var small = Scenario(1);
        using var expandedSmall = Restore(AgriculturalExpansion.Introduce(small.CaptureCheckpoint()));
        Equal(2, expandedSmall.ObserveAgriculture()!.Settlements.Single().TargetPlots);

        var first = await Establish(baseline, ids[0]);
        var old = baseline.CaptureCheckpoint();
        using (var pending = Restore(old with
        {
            Animals = old.Animals.Select(animal => animal.Id == ids[0]
                ? animal with { Position = first.Position, Inventory = new(new() { [Seed] = 2 }) }
                : animal).ToArray()
        }))
        {
            Assign(pending, ids[0], new SowCropRequest(first.Id));
            await Steps(pending, 1);
            Equal(true, pending.ObserveAgriculture()!.Plots.Single().SowingReserved);
            var pendingSave = pending.CaptureCheckpoint();
            // The previous release did not persist a yield in a running sow activity.
            pendingSave = pendingSave with
            {
                Animals = pendingSave.Animals.Select(animal => animal.Id == ids[0] ? animal with
                {
                    Actor = animal.Actor with
                    {
                        Plan = animal.Actor.Plan with
                        {
                            Current = animal.Actor.Plan.Current! with { CommittedCropYield = null }
                        }
                    }
                } : animal).ToArray()
            };
            using var migratedPending = Restore(AgriculturalExpansion.Introduce(pendingSave));
            await Steps(migratedPending, 35);
            Equal(12, migratedPending.ObserveAgriculture()!.Plots.Single().RemainingFood);
        }

        using var newWorld = Restore(AgriculturalExpansion.Introduce(old with
        {
            Agriculture = [old.Agriculture!.Single() with
            {
                State = PlotState.Growing, SownAt = old.SimulatedSeconds, SownById = ids[0]
            }]
        }));
        Equal(3, newWorld.ObserveAgriculture()!.Settlements.Single().TargetPlots);
        Equal(12, newWorld.ObserveAgriculture()!.Plots.Single().FoodYield);
        await Steps(newWorld, 30);
        Equal(12, newWorld.ObserveAgriculture()!.Plots.Single().RemainingFood);
        Equal(12L, newWorld.AgricultureTotals.FoodProduced);

        // A second plot can now start, but concurrent intentions produce only one project.
        foreach (var id in ids.Skip(1))
            Assign(newWorld, id, new StartConstructionRequest(homeId, BuildingKind.FarmPlot));
        await Steps(newWorld, 1);
        Equal(1, newWorld.ConstructionProjects.Count);
        var second = await Establish(newWorld, ids[1], start: false);
        var third = await Establish(newWorld, ids[1]);
        Assign(newWorld, ids[1], new StartConstructionRequest(homeId, BuildingKind.FarmPlot));
        await Steps(newWorld, 1);
        Equal(0, newWorld.ConstructionProjects.Count);
        Equal(3, newWorld.FarmPlots.Count);

        var beforeSowing = newWorld.CaptureCheckpoint();
        using var sowing = Restore(beforeSowing with
        {
            Animals = beforeSowing.Animals.Select(animal => animal.Id == ids[0]
                ? animal with { Position = second.Position, Inventory = new(new() { [Seed] = 2 }) }
                : animal).ToArray(),
            Agriculture = beforeSowing.Agriculture!.Select(plot => plot.Id == first.Id
                ? plot with { FoodLeft = 7 }
                : plot).ToArray()
        });
        Equal(7, sowing.ObserveAgriculture()!.Plots.Single(plot => plot.Id == first.Id).RemainingFood);
        Assign(sowing, ids[0], new SowCropRequest(second.Id));
        await Steps(sowing, 33);
        Equal(60L, sowing.AgricultureTotals.FoodProduced);
        Equal(48, sowing.ObserveAgriculture()!.Plots.Single(plot => plot.Id == second.Id).RemainingFood);
        Equal(4, sowing.ObserveAgriculture()!.Plots.Single(plot => plot.Id == second.Id).RemainingSeeds);

        var mature = sowing.CaptureCheckpoint();
        using var harvest = Restore(mature with
        {
            Animals = mature.Animals.Select(animal => animal with
            {
                Position = second.Position,
                Inventory = animal.Id == ids[0] ? new(new() { [Root] = 4 }) : new(new())
            }).ToArray()
        });
        foreach (var id in ids.Take(2))
            Assign(harvest, id, new HarvestCropRequest(second.Id, Root), new HarvestCropRequest(second.Id, Root));
        await Steps(harvest, 1);
        using var partial = Restore(harvest.CaptureCheckpoint());
        await Steps(partial, 5);
        Equal(45, partial.ObserveAgriculture()!.Plots.Single(plot => plot.Id == second.Id).RemainingFood);
        Equal(3L, partial.AgricultureTotals.FoodHarvested);
        Equal(7, partial.Animals.Sum(animal => animal.Inventory!.Quantity(Root)));
        Equal(PlotState.Prepared, partial.ObserveAgriculture()!.Plots.Single(plot => plot.Id == third.Id).State);
        var milestones = partial.DrainAgricultureEvents();
        Equal(1, milestones.Count(milestone => milestone.Type == "FirstExpandedCropMatured" && milestone.FoodYield == 48));
        Equal(1, milestones.Count(milestone => milestone.Type == "FirstExpandedCropHarvested" && milestone.FoodYield == 48));
    }

    public static async Task CooperativeWellAndDrinking()
    {
        using var initial = Scenario(2, wells: true);
        var before = initial.CaptureCheckpoint();
        var homeId = initial.Settlements.Single().Id;
        var ids = initial.Animals.Select(animal => animal.Id).ToArray();
        Equal(true, initial.ObserveBuilders().Settlements.Single().NeedsWell);
        using var wellSupplied = Scenario(2, wells: true, spring: new(12, 13));
        Equal(false, wellSupplied.ObserveBuilders().Settlements.Single().NeedsWell);
        Assign(wellSupplied, wellSupplied.Animals[0].Id, new StartConstructionRequest(wellSupplied.Settlements.Single().Id, BuildingKind.Well));
        await Steps(wellSupplied, 1);
        Equal(0, wellSupplied.ConstructionProjects.Count);

        foreach (var id in ids)
            Assign(initial, id, new StartConstructionRequest(homeId, BuildingKind.Well));
        await Steps(initial, 1);
        var project = initial.ConstructionProjects.Single();
        Equal(16, project.RequiredMaterials[FoodType.Stone]);
        Equal(8, project.RequiredMaterials[FoodType.Wood]);
        Equal(900d, project.RequiredWorkSeconds);
        Equal(1.5, project.InteractionRange);
        Equal(1, initial.WaterSources.Count);
        Equal(false, initial.ObserveBuilders().Settlements.Single().NeedsWell);

        var started = initial.CaptureCheckpoint();
        using var building = Restore(started with
        {
            Animals = started.Animals.Select(animal => animal with
            {
                Position = project.Position,
                Hydration = 100,
                Inventory = new(animal.Id == ids[0] ? new() { [FoodType.Stone] = 4 } : new() { [FoodType.Wood] = 4 })
            }).ToArray(),
            Storages = [started.Storages!.Single() with { Inventory = new(new() { [FoodType.Stone] = 12, [FoodType.Wood] = 4 }) }]
        });
        foreach (var id in ids) Assign(building, id);
        var storage = building.ObserveContainers().Single();
        await RepeatDelivery(ids[0], FoodType.Stone, refill: true);
        await RepeatDelivery(ids[1], FoodType.Wood, refill: true);
        await RepeatDelivery(ids[0], FoodType.Stone, refill: true);
        await RepeatDelivery(ids[1], FoodType.Wood, refill: false);
        await RepeatDelivery(ids[0], FoodType.Stone, refill: true);
        await RepeatDelivery(ids[0], FoodType.Stone, refill: false);

        async Task RepeatDelivery(int id, FoodType resource, bool refill)
        {
            var delivery = new DeliverMaterialRequest(project.Id, resource, 4);
            if (refill)
                Assign(building, id, delivery,
                    new MoveToRequest(storage.Position, MovementMode.Forage), new WithdrawRequest(storage.Id, resource, 4),
                    new MoveToRequest(project.Position, MovementMode.Forage));
            else
                Assign(building, id, delivery);
            await Steps(building, 8);
        }
        Equal(true, building.ConstructionProjects.Single().MaterialsReady);
        Equal(0, building.ObserveContainers().Single().Inventory.Occupied);
        Equal(0, building.Animals.Sum(animal => animal.Inventory!.Occupied));
        foreach (var id in ids)
            Assign(building, id, new BuildRequest(project.Id, 900));
        await Steps(building, 31);
        using var restored = Restore(building.CaptureCheckpoint());
        Equal(62d, restored.ConstructionProjects.Single().CompletedWorkSeconds);
        await Steps(restored, 419);
        Equal(0, restored.ConstructionProjects.Count);
        var well = restored.WaterSources.Single(source => source.SettlementId == homeId);
        Equal(1.5, well.Config.InteractionRange);
        Equal(true, restored.ObserveForAnimal(ids[0]).WaterSources.Any(source => source.Id == well.Id && source.SettlementId == homeId));
        Equal(900d, restored.BuilderTotals.ConstructionWorkSeconds);

        var completed = restored.CaptureCheckpoint();
        using var thirsty = Restore(completed with
        {
            Animals = completed.Animals.Select(animal => animal with { Hydration = 35 }).ToArray()
        });
        foreach (var id in ids)
            Assign(thirsty, id, new DrinkRequest(well.Id));
        await Steps(thirsty, 8);
        using var finished = Restore(thirsty.CaptureCheckpoint());
        Equal(1L, finished.BuilderTotals.WellsCompleted);
        Equal(2L, finished.BuilderTotals.WaterBySource![well.Id].Drinks);
        Equal(1L, finished.InspectIndividual(ids[0])!.Lifetime.WaterBySource![well.Id].Drinks);
        Equal(100d, finished.Animals[0].Hydration);
        Equal(before.WaterSources!.Length + 1, finished.WaterSources.Count);
        Equal(1, finished.DrainBuilderEvents().Count(milestone => milestone.Type == "FirstWellDrink"));
        Assign(finished, ids[0], new StartConstructionRequest(homeId, BuildingKind.Well));
        await Steps(finished, 1);
        Equal(0, finished.ConstructionProjects.Count);
    }

    private static EcosystemSimulation Scenario(int population, bool wells = false, Position? spring = null)
    {
        var config = new EcosystemConfig
        {
            Width = 36, Height = 36, TickSeconds = 1, IndividualVariation = 0,
            Sources = [], WaterSources = [new() { Position = spring ?? new(24, 24) }],
            Storages = [new() { Position = new(13, 12), Capacity = 50, AcceptedTypes = [FoodType.Stone, FoodType.Wood] }],
            Settlements = [new() { Name = "Home", Position = Home, Radius = 9, AssociatedStorageIndexes = [0] }],
            MaterialSources = [new() { Position = new(12, 7), Resource = FoodType.Stone }],
            Agriculture = new() { EstablishmentSeconds = 4, Crop = new()
                { GrowthDurationSeconds = 30, SowingSeconds = 3, HarvestSecondsPerUnit = 2 } },
            Wells = wells ? new() : null,
            Species = [ForeverWorldHumans.Human with
            {
                InitialPopulation = population, InitialSatiety = 160, MaximumLifespanSeconds = 1000000,
                MovementSpeed = 5, MovementEnergyPerMeter = 0, BasalEnergyPerSecond = 0,
                ReproductionEnabled = false, DecisionIntervalSeconds = 10000, ThreatSpecies = [],
                CompatibleFoodTypes = [FoodType.Apple, FoodType.Berry, Root], Human = new()
                {
                    InventoryCapacity = 5, DesiredFoodReserve = 0, BuilderPreference = 1, CraftAxePreference = 0
                },
                Hydration = new() { BasalWaterPerSecond = 0, WaterPerMeter = 0 }
            }]
        };
        using var world = new EcosystemSimulation(config, Enumerable.Repeat(Home, population).ToArray());
        var saved = world.CaptureCheckpoint();
        var homeId = world.Settlements.Single().Id;
        var ready = Restore(saved with { Animals = saved.Animals.Select(animal => animal with { HomeSettlementId = homeId }).ToArray() });
        foreach (var animal in ready.Animals) Assign(ready, animal.Id);
        return ready;
    }

    private static async Task<FarmPlot> Establish(EcosystemSimulation world, int id, bool start = true)
    {
        if (start)
        {
            Assign(world, id, new MoveToRequest(Home, MovementMode.Forage), new StartConstructionRequest(world.Settlements.Single().Id, BuildingKind.FarmPlot));
            await Steps(world, 4);
        }
        var project = world.ConstructionProjects.Single();
        Assign(world, id, new MoveToRequest(project.Position, MovementMode.Forage), new BuildRequest(project.Id, 4));
        await Steps(world, 10);
        return world.FarmPlots.Last();
    }

    private static EcosystemSimulation Restore(EcosystemCheckpoint checkpoint) => EcosystemSimulation.RestoreCheckpoint(
        JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(checkpoint))!);

    private static void Assign(EcosystemSimulation world, int id, params ActivityRequest<EcosystemActorContext>[] requests) =>
        world.AssignPlan(id, [..requests, new WaitRequest(10000)]);

    private static async Task Steps(EcosystemSimulation world, int count)
    {
        for (var index = 0; index < count; index++) await world.StepAsync();
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}.");
    }
}
