using System.Collections.ObjectModel;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed partial class EcosystemSimulation
{
    private const double GroundInteractionRange = 1.5;
    private readonly List<InventoryContainer> storages = [];
    private readonly List<InventoryContainer> droppedResources = [];
    private IReadOnlyDictionary<FoodType, FoodSourceConfig> storedFood = null!;

    public ResourceActivityTotals ResourceTotals { get; private set; } = new();

    public IReadOnlyList<InventoryContainerState> ObserveContainers() =>
        Array.AsReadOnly(storages.Concat(droppedResources).Select(container => container.Observe()).ToArray());

    private IReadOnlyList<InventoryContainerState> ObserveContainers(Animal animal)
    {
        if (animal.Inventory is null) return Array.Empty<InventoryContainerState>();
        var range = animal.Species.Perception.PlantFood;
        return Array.AsReadOnly(storages.Concat(droppedResources)
            .Where(container => Within(animal.Position, container.Position, Math.Max(range, container.InteractionRange)))
            .Select(container => container.Observe()).ToArray());
    }

    private InventoryContainerState ObserveKnownStorage(InventoryContainer storage, Animal? observer) =>
        storage.Observe(includeStock: observer is null || Within(observer.Position, storage.Position,
            Math.Max(observer.Species.Perception.PlantFood, storage.InteractionRange)));

    private InventoryContainer? DesignatedStorage(Animal animal) =>
        animal.Species.Human?.DesignatedStorageIndex is int index ? storages[index] : null;

    private static StorageConfig DetachStorage(StorageConfig config) => config with
    {
        AcceptedTypes = config.AcceptedTypes.ToArray(),
        AcceptanceLimits = config.AcceptanceLimits is null ? null :
            new ReadOnlyDictionary<FoodType, int>(new Dictionary<FoodType, int>(config.AcceptanceLimits))
    };

    private static InventoryContainer CreateStorage(int id, StorageConfig config) =>
        new(id, config.Position, config.InteractionRange, new Inventory(config.Capacity, config.AcceptedTypes, config.AcceptanceLimits), InventoryContainerKind.Storage);

    private static InventoryContainer CreateDroppedResources(int id, Position position, int capacity) =>
        new(id, position, GroundInteractionRange, new Inventory(capacity, Enum.GetValues<FoodType>()), InventoryContainerKind.DroppedResources);

    internal FoodSourceConfig? FindStoredFood(FoodType type) => storedFood.GetValueOrDefault(type);

    private InventoryContainer? FindContainer(int id) =>
        storages.Find(container => container.Id == id) ?? droppedResources.Find(container => container.Id == id);

    internal bool HasInventoryTarget(int id) => FindContainer(id) is not null ||
        animalById.TryGetValue(id, out var animal) && animal.IsAlive && animal.Inventory is not null;

    internal Inventory? InventoryInRange(Animal actor, int id, bool deposit)
    {
        if (id == actor.Id) return null;
        if (FindContainer(id) is { } container)
            return (container.Kind != InventoryContainerKind.Storage || !container.Inventory.Accepts(FoodType.Wood) || HomeOf(actor)?.AssociatedEntityIds.Contains(container.Id) == true) &&
                (!deposit || container.Kind == InventoryContainerKind.Storage) &&
                actor.Position.DistanceTo(container.Position) <= container.InteractionRange ? container.Inventory : null;
        if (animalById.TryGetValue(id, out var other) && other.IsAlive &&
            actor.Position.DistanceTo(other.Position) <= GroundInteractionRange) return other.Inventory;
        return null;
    }

    private void DropInventory(Animal animal)
    {
        if (animal.Inventory is not { Occupied: > 0 } inventory) return;
        var dropped = CreateDroppedResources(checked(++nextEntityId), animal.Position, inventory.Occupied);
        foreach (var (type, quantity) in inventory.Observe().Quantities)
            if (!inventory.TryTransferTo(dropped.Inventory, type, quantity))
                throw new InvalidOperationException("Could not preserve carried resources.");
        droppedResources.Add(dropped);
    }

    internal void RecordGather() => ResourceTotals = ResourceTotals with { Gathered = ResourceTotals.Gathered + 1 };
    internal void RecordInventoryMeal() => ResourceTotals = ResourceTotals with { Consumed = ResourceTotals.Consumed + 1 };

    internal void RecordTransfer(FoodType resource, bool deposit, int quantity)
    {
        if (resource.IsFood())
            ResourceTotals = deposit
                ? ResourceTotals with { Deposited = ResourceTotals.Deposited + quantity }
                : ResourceTotals with { Withdrawn = ResourceTotals.Withdrawn + quantity };
        if (!deposit) droppedResources.RemoveAll(container => container.Inventory.Occupied == 0);
    }

    private HumanResourceStatistics? HumanStatistics()
    {
        var humans = Config.Species.Where(species => species.Human is not null).ToArray();
        if (humans.Length == 0) return null;
        var living = animals.Where(animal => animal.Species.Human is not null).ToArray();
        var consuming = living.Count(animal => Actor(animal.Id).Execution.Current is ConsumeFromInventoryActivity { HasReservation: true });
        return new(living.Length, humans.Sum(species => births[species.Name]), humans.Sum(species => deaths[species.Name]),
            humans.Sum(species => spawned[species.Name]), living.Sum(animal => animal.Inventory!.Observe().Quantities.Where(pair => pair.Key.IsFood()).Sum(pair => pair.Value)) + consuming,
            storages.Sum(container => container.Inventory.Observe().Quantities.Where(pair => pair.Key.IsFood()).Sum(pair => pair.Value)),
            living.Count(animal => animal.Behavior.Kind is AnimalBehavior.Gather or AnimalBehavior.GatherForStorage), consuming,
            living.Count(animal => animal.Behavior.Kind == AnimalBehavior.Deposit),
            living.Count(animal => animal.Behavior.Kind == AnimalBehavior.Withdraw), ResourceTotals);
    }
}
