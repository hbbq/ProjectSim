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
            human.HomeSettlement is not { } home || !BuilderDaytime(observation) ||
            random.NextDouble() >= agriculture.Settings.Preference)
            return null;

        var crop = agriculture.Settings.Crop;
        var inventory = human.Inventory!;
        var seeds = inventory.Quantities.GetValueOrDefault(crop.SeedResource);
        var food = inventory.Quantities.Where(pair => human.CompatibleFoodTypes.Contains(pair.Key)).Sum(pair => pair.Value);
        var materialRoom = inventory.Available - Math.Max(0, human.Human!.DesiredFoodReserve - food);
        var plots = agriculture.Plots.Where(plot => plot.SettlementId == homeId).OrderBy(plot => plot.Id).ToArray();
        var prepared = plots.FirstOrDefault(plot => plot.State == PlotState.Prepared && !plot.SowingReserved);
        var settlement = agriculture.Settlements.FirstOrDefault(settlement => settlement.Id == homeId);
        var desiredPlots = settlement is null ? 1 : Math.Max(1,
            (int)Math.Ceiling(settlement.Population / (double)agriculture.Settings.HumansPerPlot));
        var sharedReserve = desiredPlots * crop.RequiredSeeds;
        var storedSeeds = agriculture.SeedStorages.Sum(storage => storage.Inventory.Quantities.GetValueOrDefault(crop.SeedResource));

        foreach (var plot in plots.Where(plot => plot.State == PlotState.ReadyToHarvest))
        {
            if (plot.RemainingFood > 0 && inventory.Available > 0 &&
                food < Math.Min(inventory.Capacity, human.Human.DesiredFoodReserve + 2))
                return FarmingAt(human, plot.Position, plot.InteractionRange, plot.Id,
                    new HarvestCropRequest(plot.Id, crop.FoodResource));
            if (plot.RemainingSeeds > 0 && materialRoom > 0 && seeds < crop.RequiredSeeds)
                return FarmingAt(human, plot.Position, plot.InteractionRange, plot.Id,
                    new HarvestCropRequest(plot.Id, crop.SeedResource));
        }
        if (prepared is not null && seeds >= crop.RequiredSeeds)
            return FarmingAt(human, prepared.Position, prepared.InteractionRange, prepared.Id,
                new SowCropRequest(prepared.Id));

        var retainedSeeds = prepared is null ? 0 : crop.RequiredSeeds;
        if (seeds > retainedSeeds)
        {
            var storage = agriculture.SeedStorages.Where(storage => storage.Inventory.AcceptedTypes.Contains(crop.SeedResource) &&
                    (storage.Inventory.Available > 0 || !VisibleContainer(observation, storage.Id)))
                .OrderBy(storage => human.Position.DistanceTo(storage.Position)).ThenBy(storage => storage.Id).FirstOrDefault();
            if (storage is not null)
            {
                var quantity = Math.Min(seeds - retainedSeeds,
                    VisibleContainer(observation, storage.Id) ? storage.Inventory.Available : seeds);
                return FarmingAt(human, storage.Position, storage.InteractionRange, storage.Id,
                    new DepositRequest(storage.Id, crop.SeedResource, quantity));
            }
        }

        if (prepared is not null && seeds < crop.RequiredSeeds && materialRoom > 0)
        {
            var storage = agriculture.SeedStorages.Concat(observation.Containers ?? [])
                .Where(storage => storage.Inventory.Quantities.GetValueOrDefault(crop.SeedResource) > 0)
                .DistinctBy(storage => storage.Id)
                .OrderBy(storage => human.Position.DistanceTo(storage.Position)).ThenBy(storage => storage.Id).FirstOrDefault();
            if (storage is not null)
                return FarmingAt(human, storage.Position, storage.InteractionRange, storage.Id,
                    new WithdrawRequest(storage.Id, crop.SeedResource,
                        Math.Min(crop.RequiredSeeds - seeds, Math.Min(materialRoom,
                            storage.Inventory.Quantities.GetValueOrDefault(crop.SeedResource)))));
        }

        AnimalDecision? seedTask = null;
        if (materialRoom > 0 && seeds < crop.RequiredSeeds && (prepared is not null || storedSeeds + seeds < sharedReserve))
        {
            var source = observation.Builders?.Sources.Where(source => source.Resource == crop.SeedResource && source.Available > 0)
                .OrderBy(source => human.Position.DistanceTo(source.Position)).ThenBy(source => source.Id).FirstOrDefault();
            if (source is not null)
                seedTask = FarmingAt(human, source.Position, source.InteractionRange, source.Id, new GatherMaterialRequest(source.Id));
            else
            {
                var unknownStorage = agriculture.SeedStorages.Where(storage => !VisibleContainer(observation, storage.Id))
                    .OrderBy(storage => human.Position.DistanceTo(storage.Position)).ThenBy(storage => storage.Id).FirstOrDefault();
                if (unknownStorage is not null)
                    seedTask = FarmingAt(human, unknownStorage.Position, unknownStorage.InteractionRange,
                        unknownStorage.Id, new WaitRequest(observation.WaitDurationSeconds));
            }
        }
        if (prepared is not null && seedTask is not null) return seedTask;

        var project = agriculture.Projects.Where(project => project.SettlementId == homeId && !project.Completed)
            .OrderBy(project => project.Id).FirstOrDefault();
        if (project is not null)
            return FarmingAt(human, project.Position, 1.5, project.Id,
                new BuildRequest(project.Id, human.Human.DailyBehavior.ConstructionWorkChunkSeconds));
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
