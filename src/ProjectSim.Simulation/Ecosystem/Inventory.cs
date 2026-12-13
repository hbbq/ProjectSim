using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

/// <summary>Resource quantities and capacity, independent of movement, life and agency.</summary>
public sealed class Inventory
{
    private readonly Dictionary<FoodType, int> quantities = new();
    private readonly IReadOnlyList<FoodType> acceptedTypes;
    private readonly IReadOnlyDictionary<FoodType, int>? acceptanceLimits;
    private int occupied;
    private int reservedSlots;

    public Inventory(int capacity, IEnumerable<FoodType> acceptedTypes, IReadOnlyDictionary<FoodType, int>? acceptanceLimits = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        Capacity = capacity;
        this.acceptedTypes = Array.AsReadOnly(acceptedTypes.Distinct().Order().ToArray());
        if (this.acceptedTypes.Count == 0 || !this.acceptedTypes.All(Enum.IsDefined))
            throw new ArgumentException("Specify valid resource types.", nameof(acceptedTypes));
        if (acceptanceLimits is not null)
        {
            if (acceptanceLimits.Any(pair => !Accepts(pair.Key) || pair.Value < 0 || pair.Value > capacity))
                throw new ArgumentException("Invalid resource acceptance limits.", nameof(acceptanceLimits));
            this.acceptanceLimits = new ReadOnlyDictionary<FoodType, int>(new Dictionary<FoodType, int>(acceptanceLimits));
        }
    }

    public int Capacity { get; }
    internal int UnreservedUnits => occupied;
    public int Occupied => occupied + reservedSlots;
    public int Available => Capacity - Occupied;
    public int Quantity(FoodType type) => quantities.GetValueOrDefault(type);
    public bool Accepts(FoodType type) => acceptedTypes.Contains(type);

    public InventoryState Observe() => Observe(includeStock: true);

    internal InventoryState Observe(bool includeStock) => new(Capacity, includeStock ? Occupied : 0,
        includeStock ? Available : 0, includeStock
            ? new ReadOnlyDictionary<FoodType, int>(new Dictionary<FoodType, int>(quantities))
            : ReadOnlyDictionary<FoodType, int>.Empty, acceptedTypes, acceptanceLimits);

    internal bool TryAdd(FoodType type, int amount)
    {
        if (amount <= 0 || amount > AvailableFor(type)) return false;
        quantities[type] = Quantity(type) + amount;
        occupied += amount;
        return true;
    }

    private int AvailableFor(FoodType type) => Accepts(type)
        ? Math.Max(0, Math.Min(Available, (acceptanceLimits?.GetValueOrDefault(type, Capacity) ?? Capacity) - Quantity(type)))
        : 0;

    internal bool TryRemove(FoodType type, int amount)
    {
        var current = Quantity(type);
        if (amount <= 0 || amount > current) return false;
        if (amount == current) quantities.Remove(type);
        else quantities[type] = current - amount;
        occupied -= amount;
        return true;
    }

    internal bool TryTransferTo(Inventory destination, FoodType type, int amount)
    {
        if (ReferenceEquals(this, destination) || amount <= 0 || amount > Quantity(type) ||
            amount > destination.AvailableFor(type)) return false;
        TryRemove(type, amount);
        destination.TryAdd(type, amount);
        return true;
    }

    internal bool TryReserveSlot(FoodType type)
    {
        if (AvailableFor(type) == 0) return false;
        reservedSlots++;
        return true;
    }

    internal bool TryReserveUnit(FoodType type, int quantity = 1)
    {
        if (!TryRemove(type, quantity)) return false;
        reservedSlots += quantity;
        return true;
    }

    internal void ReleaseSlot(FoodType type, bool fill)
    {
        if (reservedSlots <= 0) throw new InvalidOperationException("No inventory reservation to release.");
        reservedSlots--;
        if (fill && !TryAdd(type, 1)) throw new InvalidOperationException("Could not fill a reserved inventory slot.");
    }

    internal InventoryCheckpoint Capture() => new(new(quantities));

    internal void Restore(InventoryCheckpoint state)
    {
        if (state.Quantities is null || state.Quantities.Any(pair => !Accepts(pair.Key) || pair.Value <= 0) ||
            state.Quantities.Sum(pair => (long)pair.Value) > Capacity)
            throw new InvalidDataException("Invalid inventory resources or capacity.");

        // Admission limits govern new deposits. Historically accepted units remain recoverable.
        foreach (var (type, quantity) in state.Quantities)
        {
            quantities.Add(type, quantity);
            occupied += quantity;
        }
    }
}

public sealed record InventoryState(int Capacity, int Occupied, int Available,
    IReadOnlyDictionary<FoodType, int> Quantities, IReadOnlyList<FoodType> AcceptedTypes,
    IReadOnlyDictionary<FoodType, int>? AcceptanceLimits = null)
{
    public int AvailableFor(FoodType type) => AcceptedTypes.Contains(type)
        ? Math.Max(0, Math.Min(Available, (AcceptanceLimits?.GetValueOrDefault(type, Capacity) ?? Capacity) - Quantities.GetValueOrDefault(type)))
        : 0;
}

public sealed record InventoryCheckpoint(Dictionary<FoodType, int> Quantities);

public sealed record HumanConfig
{
    public int InventoryCapacity { get; init; } = 10;
    public double BuilderPreference { get; init; } = .65;
    public double CraftAxePreference { get; init; } = .35;
    public int DesiredFoodReserve { get; init; } = 3;
    public int SharedStorageTarget { get; init; } = 12;
    public int? DesignatedStorageIndex { get; init; }
    public double GatherDurationSeconds { get; init; } = 3;
    public HumanDailyBehaviorConfig DailyBehavior { get; init; } = new();
}

public sealed record StorageConfig
{
    public Position Position { get; init; }
    public int Capacity { get; init; } = 50;
    public double InteractionRange { get; init; } = 1.5;
    public FoodType[] AcceptedTypes { get; init; } = [FoodType.Apple, FoodType.Berry];
    public IReadOnlyDictionary<FoodType, int>? AcceptanceLimits { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<InventoryContainerKind>))]
public enum InventoryContainerKind { Storage, DroppedResources }

public sealed class InventoryContainer(int id, Position position, double interactionRange, Inventory inventory,
    InventoryContainerKind kind) : Entity(id), ISpatial
{
    public Position Position { get; } = position;
    public double InteractionRange { get; } = interactionRange;
    public Inventory Inventory { get; } = inventory;
    public InventoryContainerKind Kind { get; } = kind;

    public InventoryContainerState Observe() => Observe(includeStock: true);

    internal InventoryContainerState Observe(bool includeStock) =>
        new(Id, Position, InteractionRange, Kind, Inventory.Observe(includeStock));
}

public sealed record InventoryContainerState(int Id, Position Position, double InteractionRange,
    InventoryContainerKind Kind, InventoryState Inventory);

public sealed record InventoryContainerCheckpoint(int Id, InventoryCheckpoint Inventory, Position? DroppedPosition = null,
    int? DroppedCapacity = null);

public sealed record ResourceActivityTotals(long Gathered = 0, long Consumed = 0, long Deposited = 0, long Withdrawn = 0);

public sealed record HumanResourceStatistics(int Living, int Births, int Deaths, long Spawned, int CarriedFood,
    int SharedFood, int Gathering, int Consuming, int Depositing, int Withdrawing, ResourceActivityTotals Totals);
