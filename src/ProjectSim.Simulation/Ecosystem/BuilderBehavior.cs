using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed partial class ForagingController
{
    private static bool BuilderDaytime(WorldObservation observation) =>
        observation.WorldTime?.Phase is not (DaylightPhase.Dusk or DaylightPhase.Night);

    private static AnimalDecision? ChooseBuilderTask(WorldObservation observation, AnimalState human,
        DeterministicRandom random)
    {
        if (observation.Builders is not { Sources.Count: > 0 } builders || human.HomeSettlementId is not int homeId || human.HomeSettlement is not { } home ||
            !BuilderDaytime(observation) || random.NextDouble() >= human.Human!.BuilderPreference)
            return null;

        var inventory = human.Inventory!;
        var project = builders.Projects.Where(project => project.SettlementId == homeId && project.Result == BuildingKind.Shelter && !project.Completed)
            .OrderBy(project => project.Id).FirstOrDefault();
        if (project is null)
        {
            var settlement = builders.Settlements.FirstOrDefault(settlement => settlement.Id == homeId);
            if (settlement is not null && settlement.PlannedCapacity < settlement.Population)
                return BuilderAt(human, home.Position, home.Radius, homeId, new StartConstructionRequest(homeId));
            return DepositSurplusMaterials(builders, human);
        }

        var missing = project.RequiredMaterials.Where(pair =>
                project.DeliveredMaterials.GetValueOrDefault(pair.Key) < pair.Value)
            .OrderBy(pair => pair.Key).ToArray();
        if (missing.Length == 0)
            return BuilderAt(human, project.Position, 1.5, project.Id,
                new BuildRequest(project.Id, human.Human!.DailyBehavior.ConstructionWorkChunkSeconds));

        // A stable individual preference keeps a prospective toolmaker committed while collecting inputs.
        var toolPreference = new DeterministicRandom(unchecked(observation.Seed ^ human.Id * 214013 ^ 0x415845));
        var wantsAxe = inventory.Quantities.GetValueOrDefault(FoodType.StoneAxe) == 0 &&
            missing.Any(pair => pair.Key == FoodType.Wood) &&
            toolPreference.NextDouble() < human.Human.CraftAxePreference;
        if (wantsAxe)
        {
            var recipe = Recipes.Find(RecipeKind.StoneAxe)!;
            if (recipe.Inputs.All(pair => inventory.Quantities.GetValueOrDefault(pair.Key) >= pair.Value))
                return Decision(AnimalBehaviorState.None with { Kind = AnimalBehavior.Builder },
                    new CraftRequest(RecipeKind.StoneAxe));
            foreach (var (resource, required) in recipe.Inputs.OrderBy(pair => pair.Key))
            {
                var quantity = required - inventory.Quantities.GetValueOrDefault(resource);
                if (quantity > 0 && AcquireBuilderMaterial(builders, observation, human, resource, quantity) is { } acquire)
                    return acquire;
            }
        }

        foreach (var (resource, required) in missing)
        {
            var remaining = required - project.DeliveredMaterials.GetValueOrDefault(resource);
            var carried = inventory.Quantities.GetValueOrDefault(resource);
            if (carried > 0)
                return BuilderAt(human, project.Position, 1.5, project.Id,
                    new DeliverMaterialRequest(project.Id, resource, Math.Min(carried, remaining)));
        }
        foreach (var (resource, required) in missing)
        {
            var remaining = required - project.DeliveredMaterials.GetValueOrDefault(resource);
            if (AcquireBuilderMaterial(builders, observation, human, resource, remaining) is { } acquire)
                return acquire;
        }
        return DepositSurplusMaterials(builders, human);
    }

    private static AnimalDecision? AcquireBuilderMaterial(BuilderObservation builders, WorldObservation observation,
        AnimalState human, FoodType resource, int desired)
    {
        var inventory = human.Inventory!;
        var food = inventory.Quantities.Where(pair => human.CompatibleFoodTypes.Contains(pair.Key)).Sum(pair => pair.Value);
        var capacity = inventory.Available - Math.Max(0, human.Human!.DesiredFoodReserve - food);
        if (capacity <= 0) return null;
        var container = builders.MaterialStorages.Concat(observation.Containers ?? [])
            .Where(container => container.Inventory.Quantities.GetValueOrDefault(resource) > 0)
            .DistinctBy(container => container.Id)
            .OrderBy(container => human.Position.DistanceTo(container.Position)).ThenBy(container => container.Id)
            .FirstOrDefault();
        var source = builders.Sources.Where(source => source.Resource == resource && source.Available > 0)
            .OrderBy(source => human.Position.DistanceTo(source.Position)).ThenBy(source => source.Id).FirstOrDefault();
        if (container is not null && (source is null ||
            human.Position.DistanceTo(container.Position) <= human.Position.DistanceTo(source.Position)))
            return BuilderAt(human, container.Position, container.InteractionRange, container.Id,
                new WithdrawRequest(container.Id, resource,
                    Math.Min(desired, Math.Min(capacity, container.Inventory.Quantities.GetValueOrDefault(resource)))));
        return source is null ? null : BuilderAt(human, source.Position, source.InteractionRange, source.Id,
            new GatherMaterialRequest(source.Id));
    }

    private static AnimalDecision? DepositSurplusMaterials(BuilderObservation builders, AnimalState human)
    {
        foreach (var (resource, quantity) in human.Inventory!.Quantities.Where(pair => pair.Key.IsMaterial()).OrderBy(pair => pair.Key))
        {
            var storage = builders.MaterialStorages.Where(storage => storage.Inventory.Available > 0 &&
                    storage.Inventory.AcceptedTypes.Contains(resource))
                .OrderBy(storage => human.Position.DistanceTo(storage.Position)).ThenBy(storage => storage.Id).FirstOrDefault();
            if (storage is not null)
                return BuilderAt(human, storage.Position, storage.InteractionRange, storage.Id,
                    new DepositRequest(storage.Id, resource, Math.Min(quantity, storage.Inventory.Available)));
        }
        return null;
    }

    private static AnimalDecision BuilderAt(AnimalState human, Position position, double range, int targetId,
        ActivityRequest<EcosystemActorContext> activity)
    {
        var state = AnimalBehaviorState.None with { Kind = AnimalBehavior.Builder, Destination = position, TargetId = targetId };
        return human.Position.DistanceTo(position) <= range
            ? Decision(state, activity)
            : Decision(state, new MoveToRequest(position, MovementMode.Forage, range, targetId), activity);
    }

    private static AnimalDecision? RestInAvailableShelter(WorldObservation observation, AnimalState human, double duration)
    {
        if (human.Human is null || observation.Builders is not { } builders || human.HomeSettlementId is not int homeId)
            return null;
        var shelter = builders.Shelters.Where(shelter => shelter.SettlementId == homeId &&
                (shelter.OccupantIds.Contains(human.Id) || shelter.OccupantIds.Count < shelter.Capacity))
            .OrderByDescending(shelter => shelter.Id == human.ShelterId)
            .ThenBy(shelter => human.Position.DistanceTo(shelter.Position)).ThenBy(shelter => shelter.Id).FirstOrDefault();
        if (shelter is null) return null;
        var state = AnimalBehaviorState.None with
        {
            Kind = AnimalBehavior.ShelterRest, Destination = shelter.Position, TargetId = shelter.Id
        };
        if (human.ShelterId == shelter.Id)
            return Decision(state, new RestInShelterRequest(shelter.Id, duration));
        return human.Position.DistanceTo(shelter.Position) <= shelter.InteractionRange
            ? Decision(state, new EnterShelterRequest(shelter.Id), new RestInShelterRequest(shelter.Id, duration))
            : Decision(state, new MoveToRequest(shelter.Position, MovementMode.Forage, shelter.InteractionRange, shelter.Id),
                new EnterShelterRequest(shelter.Id), new RestInShelterRequest(shelter.Id, duration));
    }
}
