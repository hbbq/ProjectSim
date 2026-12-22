using System.Collections.ObjectModel;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public static class ResourceTypes
{
    public static bool IsMaterial(this FoodType resource) => resource is FoodType.Wood or FoodType.Stone;
    public static bool IsFood(this FoodType resource) => resource is FoodType.Apple or FoodType.Berry or FoodType.Meat or FoodType.RootVegetable;
}

public sealed record MaterialSourceConfig
{
    public FoodType Resource { get; init; } = FoodType.Wood;
    public Position Position { get; init; }
    public int Capacity { get; init; } = 8;
    public double GatherDurationSeconds { get; init; } = 30;
    public double? ReplenishmentSeconds { get; init; } = 3600;
    public double InteractionRange { get; init; } = 1.5;
}

public sealed class MaterialSource(int id, MaterialSourceConfig config, int available, double? nextReplenishmentAt) : Entity(id), ISpatial
{
    public MaterialSourceConfig Config { get; } = config;
    public Position Position => Config.Position;
    public int Available { get; private set; } = available;
    public int Reservations { get; private set; }
    public double? NextReplenishmentAt { get; private set; } = nextReplenishmentAt;
    internal bool Reserve()
    {
        if (Available == 0) return false;
        Available--;
        Reservations++;
        return true;
    }
    internal void RestoreReservation() => Reservations++;
    internal void Release(bool completed)
    {
        Reservations--;
        if (!completed) Available++;
    }
    internal void Advance(double now)
    {
        if (Config.ReplenishmentSeconds is not double interval || NextReplenishmentAt is not double next || now + 1e-9 < next) return;
        var intervals = Math.Floor(Math.Max(0, now - next) / interval) + 1;
        Available += (int)Math.Min(Config.Capacity - Available - Reservations, intervals);
        NextReplenishmentAt = next + intervals * interval;
    }
    public MaterialSourceState Observe() => new(Id, Config.Resource, Position, Available, Config.Capacity,
        Config.GatherDurationSeconds, Config.ReplenishmentSeconds, NextReplenishmentAt, Config.InteractionRange);
}

public enum RecipeKind { StoneAxe }
public sealed record Recipe(RecipeKind Kind, IReadOnlyDictionary<FoodType, int> Inputs, FoodType Output,
    int OutputQuantity, double WorkSeconds, bool RequiresShelter = false);
public static class Recipes
{
    public static Recipe StoneAxe { get; } = new(RecipeKind.StoneAxe,
        new ReadOnlyDictionary<FoodType, int>(new Dictionary<FoodType, int> { [FoodType.Wood] = 2, [FoodType.Stone] = 2 }), FoodType.StoneAxe, 1, 120);
    public static Recipe? Find(RecipeKind kind) => kind == RecipeKind.StoneAxe ? StoneAxe : null;
}

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<BuildingKind>))]
public enum BuildingKind { Shelter, FarmPlot, Well }
public sealed class ConstructionProject(int id, Position position, int settlementId, BuildingKind result,
    IReadOnlyDictionary<FoodType, int> requiredMaterials, double requiredWorkSeconds, double interactionRange = 1.5) : Entity(id), ISpatial
{
    private readonly Dictionary<FoodType, int> delivered = new();
    public Position Position { get; } = position;
    public int SettlementId { get; } = settlementId;
    public BuildingKind Result { get; } = result;
    public IReadOnlyDictionary<FoodType, int> RequiredMaterials { get; } = new ReadOnlyDictionary<FoodType, int>(new Dictionary<FoodType, int>(requiredMaterials));
    public IReadOnlyDictionary<FoodType, int> DeliveredMaterials => new ReadOnlyDictionary<FoodType, int>(delivered);
    public double RequiredWorkSeconds { get; } = requiredWorkSeconds;
    public double InteractionRange { get; } = interactionRange;
    public double CompletedWorkSeconds { get; internal set; }
    public bool Completed { get; internal set; }
    public bool MaterialsReady => RequiredMaterials.All(pair => delivered.GetValueOrDefault(pair.Key) == pair.Value);
    internal bool Deliver(Inventory inventory, FoodType resource, int quantity)
    {
        if (Completed || quantity <= 0 || !RequiredMaterials.TryGetValue(resource, out var required) ||
            quantity > required - delivered.GetValueOrDefault(resource) || !inventory.TryRemove(resource, quantity)) return false;
        delivered[resource] = delivered.GetValueOrDefault(resource) + quantity;
        return true;
    }
    internal void RestoreDelivery(IReadOnlyDictionary<FoodType, int> quantities)
    {
        foreach (var pair in quantities) delivered.Add(pair.Key, pair.Value);
    }
    public ConstructionProjectState Observe() => new(Id, Position, SettlementId, Result, RequiredMaterials,
        new ReadOnlyDictionary<FoodType, int>(new Dictionary<FoodType, int>(delivered)), RequiredWorkSeconds, CompletedWorkSeconds, Completed, InteractionRange);
}
public sealed class Shelter(int id, Position position, int settlementId, int capacity = 2) : Entity(id), ISpatial
{
    internal readonly HashSet<int> occupants = [];
    public Position Position { get; } = position;
    public int SettlementId { get; } = settlementId;
    public int Capacity { get; } = capacity;
    public double InteractionRange => 1.5;
    public ShelterState Observe() => new(Id, Position, SettlementId, Capacity, Array.AsReadOnly(occupants.Order().ToArray()), InteractionRange);
}
public sealed record MaterialSourceState(int Id, FoodType Resource, Position Position, int Available, int Capacity,
    double GatherDurationSeconds, double? ReplenishmentSeconds, double? NextReplenishmentAt, double InteractionRange);
public sealed record ConstructionProjectState(int Id, Position Position, int SettlementId, BuildingKind Result,
    IReadOnlyDictionary<FoodType, int> RequiredMaterials, IReadOnlyDictionary<FoodType, int> DeliveredMaterials,
    double RequiredWorkSeconds, double CompletedWorkSeconds, bool Completed, double InteractionRange = 1.5);
public sealed record ShelterState(int Id, Position Position, int SettlementId, int Capacity, IReadOnlyList<int> OccupantIds, double InteractionRange);
public sealed record SettlementBuilderState(int Id, int Population, int PlannedCapacity, bool NeedsWell = false);
public sealed record BuilderObservation(IReadOnlyList<MaterialSourceState> Sources, IReadOnlyList<ConstructionProjectState> Projects,
    IReadOnlyList<ShelterState> Shelters, IReadOnlyList<SettlementBuilderState> Settlements, IReadOnlyList<InventoryContainerState> MaterialStorages,
    bool ShelterConstructionEnabled = true);
public sealed record MaterialSourceCheckpoint(int Id, int Available, double? NextReplenishmentAt);
public sealed record ConstructionProjectCheckpoint(int Id, Position Position, int SettlementId, BuildingKind Result,
    Dictionary<FoodType, int> RequiredMaterials, Dictionary<FoodType, int> DeliveredMaterials,
    double RequiredWorkSeconds, double CompletedWorkSeconds);
public sealed record ShelterCheckpoint(int Id, Position Position, int SettlementId, int Capacity);
public sealed record BuilderCheckpoint(MaterialSourceCheckpoint[] Sources, ConstructionProjectCheckpoint[] Projects, ShelterCheckpoint[] Shelters, WellCheckpoint[]? Wells = null);

public sealed partial class EcosystemSimulation
{
    private readonly List<MaterialSource> materialSources = [];
    private readonly List<ConstructionProject> projects = [];
    private readonly List<Shelter> shelters = [];
    public IReadOnlyList<MaterialSource> MaterialSources => materialSources.AsReadOnly();
    public IReadOnlyList<ConstructionProject> ConstructionProjects => projects.AsReadOnly();
    public IReadOnlyList<Shelter> Shelters => shelters.AsReadOnly();
    internal MaterialSource? FindMaterialSource(int id) => materialSources.Find(source => source.Id == id);
    internal ConstructionProject? FindProject(int id) => projects.Find(project => project.Id == id);
    internal Shelter? FindShelter(int id) => shelters.Find(shelter => shelter.Id == id);
    internal bool HasBuilderTarget(int id) => FindMaterialSource(id) is not null || FindProject(id) is not null || FindShelter(id) is not null || FindSettlement(id) is not null || FindFarmPlot(id) is not null;
    public BuilderObservation ObserveBuilders() => ObserveBuilders(null);
    private BuilderObservation ObserveBuilders(Animal? observer) => new(
        Array.AsReadOnly(materialSources.Where(source => observer is null ||
            Within(observer.Position, source.Position, Math.Max(observer.Species.Perception.PlantFood, source.Config.InteractionRange)))
            .Select(source => source.Observe()).ToArray()),
        Array.AsReadOnly(projects.Where(project => observer is null || project.Result == BuildingKind.Shelter ||
            observer.HomeSettlementId == project.SettlementId).Select(project => project.Observe()).ToArray()),
        Array.AsReadOnly(shelters.Select(shelter => shelter.Observe()).ToArray()),
        Array.AsReadOnly(settlements.Select(home => new SettlementBuilderState(home.Id,
            animals.Count(animal => animal.IsAlive && animal.Species.Human is not null && animal.HomeSettlementId == home.Id), PlannedShelterCapacity(home.Id), NeedsWell(home) && FindConstructionSite(home, BuildingKind.Well).HasValue)).ToArray()),
        Array.AsReadOnly(storages.Where(storage => storage.Inventory.Accepts(FoodType.Wood) &&
                (observer is null || HomeOf(observer)?.AssociatedEntityIds.Contains(storage.Id) == true))
            .Select(storage => ObserveKnownStorage(storage, observer)).ToArray()),
        materialSources.Any(source => source.Config.Resource.IsMaterial()));
    private int PlannedShelterCapacity(int homeId) => shelters.Where(shelter => shelter.SettlementId == homeId).Sum(shelter => shelter.Capacity) + 2 * projects.Count(project => project.SettlementId == homeId && project.Result == BuildingKind.Shelter);
    internal static bool HasMaterialRoom(Animal animal, int quantity = 1)
    {
        if (animal.Inventory is not { } inventory || animal.Species.Human is not { } human) return false;
        var food = inventory.Observe().Quantities.Where(pair => pair.Key.IsFood()).Sum(pair => pair.Value);
        return quantity > 0 && inventory.Available - quantity >= Math.Max(0, human.DesiredFoodReserve - food);
    }
    internal bool TryStartConstruction(Animal animal, int settlementId, BuildingKind result)
    {
        var home = FindSettlement(settlementId);
        if (animal.Species.Human is null || animal.HomeSettlementId != settlementId || home is null ||
            !home.Contains(animal.Position) || !Enum.IsDefined(result) ||
            projects.Any(project => project.Result == result && project.SettlementId == settlementId)) return false;
        var farm = result == BuildingKind.FarmPlot;
        var well = result == BuildingKind.Well ? Config.Wells : null;
        if (farm)
        {
            if (Config.Agriculture is not { } settings ||
                PlannedFarmPlots(settlementId) >= settings.TargetPlots(HomePopulation(settlementId))) return false;
        }
        else if (result == BuildingKind.Well)
        {
            if (well is null || !NeedsWell(home)) return false;
        }
        else if (PlannedShelterCapacity(settlementId) >= animals.Count(other => other.IsAlive && other.HomeSettlementId == settlementId)) return false;
        if (FindConstructionSite(home, result) is not Position position) return false;
        var project = new ConstructionProject(checked(++nextEntityId), position, settlementId, result,
            farm ? [] : well?.Materials() ?? new() { [FoodType.Wood] = 12, [FoodType.Stone] = 4 },
            farm ? Config.Agriculture!.EstablishmentSeconds : well?.WorkSeconds ?? 600, well?.InteractionRange ?? 1.5);
        projects.Add(project);
        if (!farm) RecordConstructionStarted(animal, project);
        return true;
    }
    private Position? FindConstructionSite(Settlement home, BuildingKind result)
    {
        var well = result == BuildingKind.Well;
        var farmRadius = result == BuildingKind.FarmPlot ? Config.Agriculture!.PlacementRadiusMultiplier : 1;
        var rings = well ? 15 : farmRadius > 1 ? 18 : 8;
        var radiusSpan = well ? 1.25 : farmRadius - .35;
        for (var index = 0; index < rings * 8; index++)
        {
            var radius = home.Radius * (.25 + radiusSpan * (index / 8) / (rings - 1));
            var angle = index * Math.PI * (3 - Math.Sqrt(5));
            var candidate = Bounds.Clamp(new(home.Position.X + radius * Math.Cos(angle), home.Position.Y + radius * Math.Sin(angle)));
            var suitable = result switch
            {
                BuildingKind.FarmPlot => CanPlaceFarmPlot(candidate, home),
                BuildingKind.Well => NearWellSettlement(candidate, home) && ClearsWellSite(candidate),
                _ => home.Contains(candidate) && ClearsStructures(candidate)
            };
            if (suitable) return candidate;
        }
        return null;
    }

    internal bool AccessibleProject(Animal animal, ConstructionProject? project) => project is { Completed: false } &&
        animal.Species.Human is not null && animal.HomeSettlementId == project.SettlementId && animal.Position.DistanceTo(project.Position) <= project.InteractionRange;
    internal void ContributeWork(Animal animal, ConstructionProject project, double seconds)
    {
        var contribution = Math.Min(seconds, project.RequiredWorkSeconds - project.CompletedWorkSeconds);
        project.CompletedWorkSeconds += contribution;
        var farm = project.Result == BuildingKind.FarmPlot;
        if (farm) RecordFarmingWork(animal, contribution);
        else RecordConstructionWork(animal, contribution);
        if (project.CompletedWorkSeconds + 1e-9 < project.RequiredWorkSeconds || project.Completed) return;
        project.Completed = true;
        projects.Remove(project);
        if (farm)
        {
            var plot = new FarmPlot(checked(++nextEntityId), project.Position, project.SettlementId, Config.Agriculture!.Crop);
            farmPlots.Add(plot);
            RecordFarmEstablished(animal, plot);
            return;
        }
        if (project.Result == BuildingKind.Well)
        {
            var well = Config.Wells!.Complete(checked(++nextEntityId), project.Position, project.SettlementId);
            waterSources.Add(well);
            RecordBuildingCompleted(animal, project, well.Id);
            return;
        }
        var shelter = new Shelter(checked(++nextEntityId), project.Position, project.SettlementId);
        shelters.Add(shelter);
        RecordBuildingCompleted(animal, project, shelter.Id);
    }
    internal bool TryEnterShelter(Animal animal, int id)
    {
        if (animal.Species.Human is null || FindShelter(id) is not { } shelter || animal.HomeSettlementId != shelter.SettlementId ||
            animal.Position.DistanceTo(shelter.Position) > shelter.InteractionRange ||
            animal.ShelterId != id && shelter.occupants.Count >= shelter.Capacity) return false;
        LeaveShelter(animal);
        animal.SetPosition(shelter.Position);
        shelter.occupants.Add(animal.Id);
        animal.ShelterId = id;
        return true;
    }
    internal void LeaveShelter(Animal animal)
    {
        if (animal.ShelterId is int id) FindShelter(id)?.occupants.Remove(animal.Id);
        animal.ShelterId = null;
    }
    internal bool IsSheltered(Animal animal, int id) => animal.ShelterId == id && FindShelter(id) is { } shelter &&
        shelter.occupants.Contains(animal.Id) && animal.Position == shelter.Position && animal.HomeSettlementId == shelter.SettlementId;
    internal double ShelterMetabolismMultiplier(Animal animal) => Actor(animal.Id).Execution.Current is RestInShelterActivity { Status: ActivityStatus.Running } rest && IsSheltered(animal, rest.TargetId!.Value) ? .5 : 1;
    internal BuilderCheckpoint CaptureBuilders() => new(materialSources.Select(source => new MaterialSourceCheckpoint(source.Id, source.Available, source.NextReplenishmentAt)).ToArray(),
        projects.Select(project => new ConstructionProjectCheckpoint(project.Id, project.Position, project.SettlementId, project.Result,
            new(project.RequiredMaterials), new(project.DeliveredMaterials), project.RequiredWorkSeconds, project.CompletedWorkSeconds)).ToArray(),
        shelters.Select(shelter => new ShelterCheckpoint(shelter.Id, shelter.Position, shelter.SettlementId, shelter.Capacity)).ToArray(),
        waterSources.Where(source => source.SettlementId.HasValue)
            .Select(source => new WellCheckpoint(source.Id, source.Position, source.SettlementId!.Value)).ToArray());
    internal void RestoreBuilders(BuilderCheckpoint? saved, Action<int> addId)
    {
        saved ??= new([], [], []);
        Require(saved.Sources is not null && saved.Projects is not null && saved.Shelters is not null && saved.Sources.Length == Config.MaterialSources.Length, "Missing builder state.");
        foreach (var (source, config) in saved.Sources!.Zip(Config.MaterialSources))
        {
            addId(source.Id);
            Require(source.Available >= 0 && source.Available <= config.Capacity &&
                (config.ReplenishmentSeconds is null ? source.NextReplenishmentAt is null : source.NextReplenishmentAt is double at && AtOrAfterNow(at)), "Invalid material source.");
            materialSources.Add(new(source.Id, config, source.Available, source.NextReplenishmentAt));
        }
        foreach (var state in saved.Projects!)
        {
            addId(state.Id);
            Require(FindSettlement(state.SettlementId) is { } home && Bounds.Contains(state.Position) &&
                (state.Result switch
                {
                    BuildingKind.Well => NearWellSettlement(state.Position, home),
                    BuildingKind.FarmPlot => true, // Full footprint and settlement radius are validated below.
                    _ => home.Contains(state.Position)
                }) &&
                (state.Result switch
                {
                    BuildingKind.Shelter => state.RequiredMaterials is { Count: > 0 } && state.RequiredMaterials.All(pair => pair.Key.IsMaterial() && pair.Value > 0),
                    BuildingKind.FarmPlot => Config.Agriculture is { } agriculture && state.RequiredMaterials is { Count: 0 } &&
                        state.RequiredWorkSeconds == agriculture.EstablishmentSeconds,
                    BuildingKind.Well => Config.Wells is { } well && state.RequiredMaterials is { Count: 2 } &&
                        state.RequiredMaterials.GetValueOrDefault(FoodType.Stone) == well.Stone &&
                        state.RequiredMaterials.GetValueOrDefault(FoodType.Wood) == well.Wood && state.RequiredWorkSeconds == well.WorkSeconds,
                    _ => false
                }) &&
                state.DeliveredMaterials is not null && state.DeliveredMaterials.All(pair => pair.Value > 0 && state.RequiredMaterials.GetValueOrDefault(pair.Key) >= pair.Value) &&
                Nonnegative(state.RequiredWorkSeconds) && state.RequiredWorkSeconds > 0 && Nonnegative(state.CompletedWorkSeconds) && state.CompletedWorkSeconds < state.RequiredWorkSeconds &&
                (state.CompletedWorkSeconds == 0 || state.RequiredMaterials.All(pair => state.DeliveredMaterials!.GetValueOrDefault(pair.Key) == pair.Value)) &&
                projects.All(project => (project.SettlementId != state.SettlementId || project.Result != state.Result) && project.Position.DistanceTo(state.Position) >= 2), "Invalid construction project.");
            var project = new ConstructionProject(state.Id, state.Position, state.SettlementId, state.Result, state.RequiredMaterials!, state.RequiredWorkSeconds,
                state.Result == BuildingKind.Well ? Config.Wells!.InteractionRange : 1.5) { CompletedWorkSeconds = state.CompletedWorkSeconds };
            project.RestoreDelivery(state.DeliveredMaterials!);
            projects.Add(project);
        }
        foreach (var state in saved.Shelters!)
        {
            addId(state.Id);
            Require(FindSettlement(state.SettlementId) is { } home && home.Contains(state.Position) && Bounds.Contains(state.Position) && state.Capacity == 2 &&
                shelters.All(shelter => shelter.Position.DistanceTo(state.Position) >= 2) && projects.All(project => project.Position.DistanceTo(state.Position) >= 2), "Invalid shelter.");
            shelters.Add(new(state.Id, state.Position, state.SettlementId, state.Capacity));
        }
        RestoreWells(saved.Wells, addId);
        Require(projects.Where(project => project.Result == BuildingKind.Well).All(project =>
            ClearsWellSite(project.Position, project.Id)), "Invalid well construction site.");
        Require(projects.Where(project => project.Result == BuildingKind.FarmPlot).All(project =>
            CanPlaceFarmPlot(project.Position, FindSettlement(project.SettlementId)!, project.Id)), "Invalid farm establishment site.");
    }
    internal void RestoreOccupancy(Animal animal)
    {
        if (animal.ShelterId is not int id) return;
        Require(FindShelter(id) is { } shelter && animal.Species.Human is not null && animal.HomeSettlementId == shelter.SettlementId &&
            animal.Position == shelter.Position && shelter.occupants.Count < shelter.Capacity, "Invalid shelter occupancy.");
        FindShelter(id)!.occupants.Add(animal.Id);
    }
    internal void ValidateBuilderReservations() => Require(materialSources.All(source => source.Available + source.Reservations <= source.Config.Capacity), "Invalid material gathering reservations.");
}
