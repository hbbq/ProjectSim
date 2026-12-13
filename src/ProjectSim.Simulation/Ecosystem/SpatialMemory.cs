using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<SpatialResourceCategory>))]
public enum SpatialResourceCategory { Water, Food, Material, WildSeed, DroppedResource }

public sealed record SpatialMemoryRecord(int EntityId, SpatialResourceCategory Category, FoodType? Resource,
    Position Position, double LastObservedAt, int? LastObservedAvailability, double DetectionRange)
{
    internal const int Capacity = 64;
    internal const double RetentionSeconds = 172800;
    internal bool IsUsable => Category == SpatialResourceCategory.Water || LastObservedAvailability > 0;
    internal (int, FoodType?) Key => (EntityId, Resource);
}

public sealed partial class EcosystemSimulation
{
    private WorldObservation ObserveForDecision(int actorId) => ObserveForAnimal(actorId, remember: true);

    private AnimalState ObserveMemory(Animal animal, AnimalState snapshot) => animal.SpatialMemory is { } records
        ? snapshot with
        {
            SpatialMemory = Array.AsReadOnly(records.Values.OrderBy(record => record.EntityId).ThenBy(record => record.Resource).ToArray()),
            MemoryDestinationId = animal.MemoryDestination?.EntityId
        }
        : snapshot;

    private void RememberObservations(Animal animal, WorldObservation observation)
    {
        if (animal.SpatialMemory is not { } records) return;
        var now = Clock.SimulatedSeconds;
        // A visible location must be confirmed again in this observation. This also removes
        // old entries for dropped containers that disappeared or no longer hold a resource.
        foreach (var record in records.Values.Where(record => now - record.LastObservedAt > SpatialMemoryRecord.RetentionSeconds ||
                     Within(animal.Position, record.Position, record.DetectionRange)).ToArray())
            records.Remove(record.Key);

        var plantRange = animal.Species.Perception.PlantFood;
        foreach (var source in observation.Sources)
            Remember(source.Id, SpatialResourceCategory.Food, source.FoodType, source.Position, source.Food,
                source.Kind == FoodSourceKind.Carcass ? animal.Species.Perception.Carcasses : plantRange);
        foreach (var source in observation.WaterSources)
            Remember(source.Id, SpatialResourceCategory.Water, null, source.Position, null, animal.Species.Hydration.DetectionRange);
        foreach (var source in observation.Builders?.Sources ?? [])
        {
            var range = Math.Max(plantRange, source.InteractionRange);
            if (Within(animal.Position, source.Position, range))
                Remember(source.Id, source.Resource == FoodType.RootVegetableSeed
                    ? SpatialResourceCategory.WildSeed : SpatialResourceCategory.Material, source.Resource,
                    source.Position, source.Available, range);
        }
        foreach (var container in (observation.Containers ?? []).Where(container => container.Kind == InventoryContainerKind.DroppedResources))
        {
            foreach (var (resource, quantity) in container.Inventory.Quantities)
                Remember(container.Id, SpatialResourceCategory.DroppedResource, resource, container.Position, quantity,
                    Math.Max(plantRange, container.InteractionRange));
        }

        if (records.Count > SpatialMemoryRecord.Capacity)
            foreach (var record in records.Values.OrderBy(record => record.LastObservedAt)
                         .ThenBy(record => record.IsUsable)
                         .ThenByDescending(record => animal.Position.DistanceTo(record.Position))
                         .ThenBy(record => record.EntityId).ThenBy(record => record.Resource)
                         .Take(records.Count - SpatialMemoryRecord.Capacity).ToArray())
                records.Remove(record.Key);

        void Remember(int id, SpatialResourceCategory category, FoodType? resource, Position position, int? available, double range)
        {
            var record = new SpatialMemoryRecord(id, category, resource, position, now, available, range);
            records[record.Key] = record;
        }
    }

    private bool TryApplyMemoryDestination(Animal animal, AnimalDecision proposal)
    {
        if (proposal.MemoryDestination is not { } destination)
        {
            if (proposal.Plan is not null) animal.MemoryDestination = null;
            return true;
        }

        if (animal.SpatialMemory is not { } records || !records.TryGetValue(destination.Key, out var remembered) ||
            remembered.Category != destination.Category || remembered.Position != destination.Position ||
            !remembered.IsUsable || Clock.SimulatedSeconds - remembered.LastObservedAt > SpatialMemoryRecord.RetentionSeconds ||
            Within(animal.Position, destination.Position, destination.DetectionRange))
            return false;

        if (animal.MemoryDestination is { } current && current.Key == remembered.Key && current.Position == remembered.Position)
            return true;
        animal.MemoryDestination = remembered;
        RecordMemoryVisit(animal, null);
        return true;
    }

    private void RevalidateMemoryDestination(Animal animal, PlanExecutor<EcosystemActorContext> execution)
    {
        if (animal.MemoryDestination is not { } destination) return;
        if (execution.CurrentRequest is not MoveToRequest { SourceId: null, PreyId: null, Mode: MovementMode.Forage } move ||
            move.Destination != destination.Position || execution.Status is not (PlanStatus.Running or PlanStatus.Completed))
        {
            animal.MemoryDestination = null;
            return;
        }
        if (!Within(animal.Position, destination.Position, destination.DetectionRange)) return;

        // Once the last known location is within perception, check via the same observation
        // used by decisions. Avoid consulting an authoritative target while it is out of sight.
        var observation = ObserveForAnimal(animal.Id);
        RememberObservations(animal, observation);
        var available = destination.Category switch
        {
            SpatialResourceCategory.Water => observation.WaterSources.Any(source => source.Id == destination.EntityId),
            SpatialResourceCategory.Food => observation.Sources.Any(source => source.Id == destination.EntityId && source.Food > 0),
            SpatialResourceCategory.DroppedResource => (observation.Containers ?? []).Any(container =>
                container.Id == destination.EntityId && destination.Resource is FoodType type &&
                container.Inventory.Quantities.GetValueOrDefault(type) > 0),
            _ => (observation.Builders?.Sources ?? []).Any(source => source.Id == destination.EntityId && source.Available > 0 &&
                Within(animal.Position, source.Position, Math.Max(animal.Species.Perception.PlantFood, source.InteractionRange)))
        };
        RecordMemoryVisit(animal, available);
        animal.MemoryDestination = null;
        execution.Abort(available ? "Remembered resource detected" : "Remembered resource unavailable");
        execution.Reconsider = true;
    }

    private (double? Food, double? Water) RememberedDistances(Animal animal)
    {
        var usable = animal.SpatialMemory?.Values.Where(record => record.IsUsable &&
            Clock.SimulatedSeconds - record.LastObservedAt <= SpatialMemoryRecord.RetentionSeconds);
        if (usable is null) return (null, null);
        return (usable.Where(record => record.Resource is FoodType type && animal.Species.CompatibleFoodTypes.Contains(type))
                .Select(record => (double?)animal.Position.DistanceTo(record.Position)).Min(),
            usable.Where(record => record.Category == SpatialResourceCategory.Water)
                .Select(record => (double?)animal.Position.DistanceTo(record.Position)).Min());
    }

    private void RestoreSpatialMemory(Animal animal, AnimalCheckpoint saved)
    {
        var records = saved.SpatialMemory ?? [];
        Require(records.Length <= SpatialMemoryRecord.Capacity &&
            (animal.SpatialMemory is not null || records.Length == 0 && saved.MemoryDestination is null),
            $"Invalid spatial memory for animal {animal.Id}.");
        foreach (var record in records)
        {
            Require(ValidMemoryRecord(animal, record) && animal.SpatialMemory!.TryAdd(record.Key, record),
                $"Invalid or duplicate remembered resource for animal {animal.Id}.");
        }
        if (saved.MemoryDestination is not { } destination) return;

        var plan = saved.Actor.Plan;
        var request = plan.Current is { Status: ActivityStatus.Running } current ? current.Request : plan.Remaining.FirstOrDefault();
        Require(ValidMemoryRecord(animal, destination) && destination.IsUsable &&
            plan.Status == PlanStatus.Running && animal.Behavior.Destination == destination.Position &&
            animal.Behavior.Kind is AnimalBehavior.SearchForFood or AnimalBehavior.SearchForWater or AnimalBehavior.Farming or AnimalBehavior.Builder &&
            request is MoveToCheckpoint { SourceId: null, PreyId: null, Mode: MovementMode.Forage, Range: 0 } move &&
            move.Destination == destination.Position, $"Invalid spatial memory destination for animal {animal.Id}.");
        animal.MemoryDestination = destination;
    }

    private bool ValidMemoryRecord(Animal animal, SpatialMemoryRecord? record) =>
        record is not null && ValidTargetId(record.EntityId) && record.EntityId != animal.Id &&
        Bounds.Contains(record.Position) && InPast(record.LastObservedAt) &&
        double.IsFinite(record.DetectionRange) && record.DetectionRange > 0 &&
        (record.Category == SpatialResourceCategory.Water
            ? record.Resource is null && record.LastObservedAvailability is null
            : record.Resource is FoodType resource && Enum.IsDefined(resource) && record.LastObservedAvailability is >= 0 &&
                record.Category switch
                {
                    SpatialResourceCategory.Food => resource.IsFood(),
                    SpatialResourceCategory.Material => resource is FoodType.Wood or FoodType.Stone,
                    SpatialResourceCategory.WildSeed => resource == FoodType.RootVegetableSeed,
                    SpatialResourceCategory.DroppedResource => true,
                    _ => false
                });
}

public sealed partial class ForagingController
{
    private static AnimalDecision? RememberedWater(WorldObservation observation, AnimalState animal) =>
        RememberedDestination(observation, animal, AnimalBehavior.SearchForWater, record => record.Category == SpatialResourceCategory.Water);

    private static AnimalDecision? RememberedResource(WorldObservation observation, AnimalState human, AnimalBehavior kind,
        params FoodType[] resources) => RememberedDestination(observation, human, kind,
            record => record.Resource is FoodType type && resources.Contains(type));

    private static AnimalDecision? RememberedDestination(WorldObservation observation, AnimalState human, AnimalBehavior kind,
        Func<SpatialMemoryRecord, bool> matches)
    {
        var record = human.SpatialMemory?.Where(memory => memory.IsUsable && matches(memory) &&
                human.Position.DistanceTo(memory.Position) > memory.DetectionRange)
            .OrderBy(memory => ResourceTravelCost(observation, human, memory.Position))
            .ThenByDescending(memory => memory.EntityId == human.MemoryDestinationId).ThenBy(memory => memory.EntityId)
            .ThenBy(memory => memory.Resource).FirstOrDefault();
        if (record is null) return null;
        var behavior = AnimalBehaviorState.None with { Kind = kind, Destination = record.Position };
        // Use the remembered coordinates without binding to a live entity. Ordinary
        // source-bound movement would reveal disappearance before renewed perception.
        return Decision(behavior, new MoveToRequest(record.Position, MovementMode.Forage)) with { MemoryDestination = record };
    }
}
