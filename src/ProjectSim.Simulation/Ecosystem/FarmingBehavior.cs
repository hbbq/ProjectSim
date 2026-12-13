using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed partial class ForagingController
{
    private static AnimalDecision? ChooseFarmingTask(WorldObservation observation, AnimalState human,
        DeterministicRandom random)
    {
        if (observation.Agriculture is not { } agriculture || human.HomeSettlementId is not int homeId ||
            human.HomeSettlement is not { } home || human.Human is not { } humanSettings || !BuilderDaytime(observation) ||
            random.NextDouble() >= agriculture.Settings.Preference)
            return null;

        var crop = agriculture.Settings.Crop;
        var inventory = human.Inventory!;
        var seeds = inventory.Quantities.GetValueOrDefault(crop.SeedResource);
        var food = inventory.Quantities.Where(pair => human.CompatibleFoodTypes.Contains(pair.Key)).Sum(pair => pair.Value);
        var materialRoom = MaterialRoom(human);
        var plots = agriculture.Plots.Where(plot => plot.SettlementId == homeId).OrderBy(plot => plot.Id).ToArray();
        var prepared = plots.FirstOrDefault(plot => plot.State == PlotState.Prepared && !plot.SowingReserved);
        var settlement = agriculture.Settlements.FirstOrDefault(settlement => settlement.Id == homeId);
        var desiredPlots = settlement is null ? 1 : Math.Max(1,
            (int)Math.Ceiling(settlement.Population / (double)agriculture.Settings.HumansPerPlot));
        var plannedPlots = Math.Max(plots.Length, Math.Max(desiredPlots, settlement?.PlannedPlots ?? 0));
        var reserveTarget = Math.Ceiling(plannedPlots * (double)crop.RequiredSeeds * agriculture.Settings.SeedReserveMultiplier);
        var storedSeeds = agriculture.SeedStorages.Sum(storage => (long)storage.Inventory.Quantities.GetValueOrDefault(crop.SeedResource));
        var carriedSeeds = Math.Max(seeds, settlement?.ObservedCarriedSeeds ?? 0);
        var reserveDeficit = reserveTarget - storedSeeds - carriedSeeds;
        var required = crop.RequiredSeeds - seeds;

        if (prepared is not null && required <= 0)
            return FarmingAt(human, prepared.Position, prepared.InteractionRange, prepared.Id,
                new SowCropRequest(prepared.Id));

        foreach (var plot in plots.Where(plot => plot.State == PlotState.ReadyToHarvest))
        {
            if (plot.RemainingFood > 0 && inventory.Available > 0 &&
                food < Math.Min(inventory.Capacity, humanSettings.DesiredFoodReserve + 2))
                return FarmingAt(human, plot.Position, plot.InteractionRange, plot.Id,
                    new HarvestCropRequest(plot.Id, crop.FoodResource));
        }

        var visibleStorage = agriculture.SeedStorages.Where(storage => VisibleContainer(observation, storage.Id))
            .OrderBy(storage => ResourceTravelCost(observation, human, storage.Position)).ThenBy(storage => storage.Id).ToArray();
        var unknownStorage = agriculture.SeedStorages.Where(storage => !VisibleContainer(observation, storage.Id))
            .OrderBy(storage => ResourceTravelCost(observation, human, storage.Position)).ThenBy(storage => storage.Id).FirstOrDefault();

        if (prepared is not null && required <= materialRoom)
        {
            var fullWithdrawal = visibleStorage.FirstOrDefault(storage =>
                storage.Inventory.Quantities.GetValueOrDefault(crop.SeedResource) >= required);
            if (fullWithdrawal is not null)
                return FarmingAt(human, fullWithdrawal.Position, fullWithdrawal.InteractionRange, fullWithdrawal.Id,
                    new WithdrawRequest(fullWithdrawal.Id, crop.SeedResource, required));

            // Combine fragments through the existing shared store if another nearby grower can use them.
            var otherHolding = settlement?.LargestObservedOtherSeedHolding ?? 0;
            var consolidation = visibleStorage.FirstOrDefault(storage =>
                storage.Inventory.AvailableFor(crop.SeedResource) >= seeds &&
                storage.Inventory.Quantities.GetValueOrDefault(crop.SeedResource) + carriedSeeds >= crop.RequiredSeeds);
            if (seeds > 0 && otherHolding > 0 && otherHolding < crop.RequiredSeeds && consolidation is not null)
                return FarmingAt(human, consolidation.Position, consolidation.InteractionRange, consolidation.Id,
                    new DepositRequest(consolidation.Id, crop.SeedResource, seeds));

            if (otherHolding >= crop.RequiredSeeds) return null;
        }

        if (materialRoom > 0)
        {
            var seedHarvest = plots.FirstOrDefault(plot => plot.State == PlotState.ReadyToHarvest && plot.RemainingSeeds > 0 &&
                (plot.RemainingFood == 0 || required > 0 && (prepared is not null || reserveDeficit > 0)));
            if (seedHarvest is not null)
                return FarmingAt(human, seedHarvest.Position, seedHarvest.InteractionRange, seedHarvest.Id,
                    new HarvestCropRequest(seedHarvest.Id, crop.SeedResource));
        }

        if (seeds > 0 && prepared is null && storedSeeds < reserveTarget)
        {
            var storage = visibleStorage.FirstOrDefault(storage => storage.Inventory.AvailableFor(crop.SeedResource) > 0);
            if (storage is not null)
            {
                var quantity = (int)Math.Min(Math.Ceiling(reserveTarget - storedSeeds),
                    Math.Min(seeds, storage.Inventory.AvailableFor(crop.SeedResource)));
                return FarmingAt(human, storage.Position, storage.InteractionRange, storage.Id,
                    new DepositRequest(storage.Id, crop.SeedResource, quantity));
            }
        }

        AnimalDecision? seedTask = null;
        if (materialRoom > 0 && required > 0 && (prepared is not null || reserveDeficit > 0))
        {
            if (unknownStorage is not null)
                seedTask = FarmingAt(human, unknownStorage.Position, unknownStorage.InteractionRange, unknownStorage.Id,
                    new WaitRequest(observation.WaitDurationSeconds));
            else
            {
                var stock = prepared is null ? null : visibleStorage.FirstOrDefault(storage =>
                    storage.Inventory.Quantities.GetValueOrDefault(crop.SeedResource) > 0);
                if (stock is not null)
                    seedTask = FarmingAt(human, stock.Position, stock.InteractionRange, stock.Id,
                        new WithdrawRequest(stock.Id, crop.SeedResource, Math.Min(required,
                            Math.Min(materialRoom, stock.Inventory.Quantities.GetValueOrDefault(crop.SeedResource)))));
                else if (prepared is not null || reserveDeficit > 0)
                {
                    var drop = NearbyDrop(observation, human, crop.SeedResource);
                    var needed = prepared is not null ? required : (int)Math.Min(required, Math.Ceiling(reserveDeficit));
                    var source = observation.Builders?.Sources.Where(source => source.Resource == crop.SeedResource && source.Available > 0)
                        .OrderBy(source => ResourceTravelCost(observation, human, source.Position)).ThenBy(source => source.Id).FirstOrDefault();
                    if (drop is not null && (source is null ||
                        ResourceTravelCost(observation, human, drop.Position) <= ResourceTravelCost(observation, human, source.Position) + DropPreferenceMeters))
                        seedTask = FarmingAt(human, drop.Position, drop.InteractionRange, drop.Id,
                            new WithdrawRequest(drop.Id, crop.SeedResource, Math.Min(needed,
                                Math.Min(materialRoom, drop.Inventory.Quantities.GetValueOrDefault(crop.SeedResource)))));
                    else if (source is not null)
                        seedTask = FarmingAt(human, source.Position, source.InteractionRange, source.Id,
                            new GatherMaterialRequest(source.Id));
                    else
                        seedTask = RememberedResource(observation, human, AnimalBehavior.Farming, crop.SeedResource);
                }
            }
        }
        if (prepared is not null && seedTask is not null) return seedTask;

        var project = agriculture.Projects.Where(project => project.SettlementId == homeId && !project.Completed)
            .OrderBy(project => project.Id).FirstOrDefault();
        if (project is not null)
            return FarmingAt(human, project.Position, 1.5, project.Id,
                new BuildRequest(project.Id, humanSettings.DailyBehavior.ConstructionWorkChunkSeconds));
        if (settlement is not null && !settlement.HasActiveProject && settlement.PlannedPlots < desiredPlots)
            return FarmingAt(human, home.Position, home.Radius, homeId,
                new StartConstructionRequest(homeId, BuildingKind.FarmPlot));
        return seedTask;
    }

    private static bool VisibleContainer(WorldObservation observation, int id) =>
        observation.Containers?.Any(container => container.Id == id) == true;

    private static AnimalDecision FarmingAt(AnimalState human, Position position, double range, int targetId,
        ActivityRequest<EcosystemActorContext> activity)
    {
        var state = AnimalBehaviorState.None with { Kind = AnimalBehavior.Farming, Destination = position, TargetId = targetId };
        return human.Position.DistanceTo(position) <= range
            ? Decision(state, activity)
            : Decision(state, new MoveToRequest(position, MovementMode.Forage, range, targetId), activity);
    }
}
