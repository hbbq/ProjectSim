using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record CropDefinition
{
    public FoodType SeedResource { get; init; } = FoodType.RootVegetableSeed;
    public int RequiredSeeds { get; init; } = 2;
    public double GrowthDurationSeconds { get; init; } = 172800;
    public FoodType FoodResource { get; init; } = FoodType.RootVegetable;
    public int FoodYield { get; init; } = 12;
    public int SeedYield { get; init; } = 4;
    public double SowingSeconds { get; init; } = 30;
    public double HarvestSecondsPerUnit { get; init; } = 10;
}

public sealed record AgricultureConfig
{
    public CropDefinition Crop { get; init; } = new();
    public int HumansPerPlot { get; init; } = 2;
    public double SeedReserveMultiplier { get; init; } = 2;
    public double Preference { get; init; } = .45;
    public double EstablishmentSeconds { get; init; } = 180;

    internal void Validate()
    {
        static bool Duration(double seconds) => double.IsFinite(seconds) && seconds is >= .001 and <= 1000000;
        if (HumansPerPlot is < 1 or > 10000 || !double.IsFinite(Preference) || Preference is < 0 or > 1 ||
            !double.IsFinite(SeedReserveMultiplier) || SeedReserveMultiplier is < 0 or > 100 ||
            !Duration(EstablishmentSeconds) || Crop is not { SeedResource: FoodType.RootVegetableSeed, FoodResource: FoodType.RootVegetable,
                RequiredSeeds: >= 1 and <= 100000, FoodYield: >= 1 and <= 100000, SeedYield: >= 1 and <= 100000 } ||
            !Duration(Crop.SowingSeconds) || !Duration(Crop.GrowthDurationSeconds) || !Duration(Crop.HarvestSecondsPerUnit))
            throw new ArgumentException("Invalid agriculture configuration.");
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<PlotState>))]
public enum PlotState { Prepared, Growing, ReadyToHarvest }

public sealed class FarmPlot(int id, Position position, int settlementId, CropDefinition crop) : Entity(id), ISpatial
{
    public const double Size = 2;
    public const double InteractionRange = 1.5;
    public Position Position { get; } = position;
    public int SettlementId { get; } = settlementId;
    public CropDefinition Crop { get; } = crop;
    public PlotState State { get; private set; }
    public double? SownAt { get; private set; }
    public int? SownById { get; private set; }
    internal bool SowingReserved { get; set; }
    private int foodLeft;
    private int seedsLeft;
    private int foodReserved;
    private int seedsReserved;
    internal int AvailableFood => foodLeft - foodReserved;

    internal void Sow(double now, int sower)
    {
        State = PlotState.Growing;
        SownAt = now;
        SownById = sower;
    }

    internal bool Mature(double now)
    {
        if (State != PlotState.Growing || now + 1e-9 < SownAt!.Value + Crop.GrowthDurationSeconds) return false;
        State = PlotState.ReadyToHarvest;
        foodLeft = Crop.FoodYield;
        seedsLeft = Crop.SeedYield;
        return true;
    }

    internal bool ReserveHarvest(FoodType resource)
    {
        if (State != PlotState.ReadyToHarvest) return false;
        if (resource == Crop.FoodResource && foodReserved < foodLeft)
        {
            foodReserved++;
            return true;
        }
        if (resource != Crop.SeedResource || seedsReserved >= seedsLeft) return false;
        seedsReserved++;
        return true;
    }

    internal void ReleaseHarvest(FoodType resource, bool collected)
    {
        if (resource == Crop.FoodResource)
        {
            foodReserved--;
            if (collected) foodLeft--;
        }
        else
        {
            seedsReserved--;
            if (collected) seedsLeft--;
        }
        if (foodLeft + seedsLeft != 0) return;
        State = PlotState.Prepared;
        SownAt = null;
        SownById = null;
    }

    internal FarmPlotState Observe(double now)
    {
        var elapsed = SownAt is double at ? Math.Max(0, now - at) : 0;
        var progress = State == PlotState.ReadyToHarvest ? 1 : Math.Clamp(elapsed / Crop.GrowthDurationSeconds, 0, 1);
        return new(Id, Position, SettlementId, Crop.FoodResource, State, SownAt, elapsed, progress,
            State == PlotState.Growing ? Math.Max(0, Crop.GrowthDurationSeconds - elapsed) : null,
            foodLeft - foodReserved, seedsLeft - seedsReserved, InteractionRange, SowingReserved, Size);
    }

    internal FarmPlotCheckpoint Capture() => new(Id, Position, SettlementId, State, SownAt, SownById, foodLeft, seedsLeft);
    internal static FarmPlot Restore(FarmPlotCheckpoint saved, CropDefinition crop) =>
        new(saved.Id, saved.Position, saved.SettlementId, crop)
        {
            State = saved.State, SownAt = saved.SownAt, SownById = saved.SownById,
            foodLeft = saved.FoodLeft, seedsLeft = saved.SeedsLeft
        };
}

public sealed record FarmPlotState(int Id, Position Position, int SettlementId, FoodType CropType, PlotState State, double? SownAt,
    double ElapsedGrowthSeconds, double GrowthProgress, double? SecondsUntilMaturity, int RemainingFood, int RemainingSeeds,
    double InteractionRange, bool SowingReserved, double Size);
public sealed record FarmPlotCheckpoint(int Id, Position Position, int SettlementId, PlotState State, double? SownAt,
    int? SownById, int FoodLeft, int SeedsLeft);
public sealed record SettlementFarmState(int Id, int Population, int PlannedPlots, bool HasActiveProject,
    int ObservedCarriedSeeds = 0, int LargestObservedOtherSeedHolding = 0);
public sealed record AgricultureObservation(AgricultureConfig Settings, IReadOnlyList<FarmPlotState> Plots,
    IReadOnlyList<SettlementFarmState> Settlements, IReadOnlyList<ConstructionProjectState> Projects,
    IReadOnlyList<InventoryContainerState> SeedStorages);

public sealed partial class EcosystemSimulation
{
    private readonly List<FarmPlot> farmPlots = [];
    public IReadOnlyList<FarmPlot> FarmPlots => farmPlots.AsReadOnly();
    internal FarmPlot? FindFarmPlot(int id) => farmPlots.Find(plot => plot.Id == id);
    internal bool AccessibleFarmPlot(Animal animal, FarmPlot? plot) => plot is not null &&
        animal.Species.Human is not null && animal.HomeSettlementId == plot.SettlementId &&
        animal.Position.DistanceTo(plot.Position) <= FarmPlot.InteractionRange;

    private int HomePopulation(int settlementId) => animals.Count(animal =>
        animal.IsAlive && animal.Species.Human is not null && animal.HomeSettlementId == settlementId);
    private int PlannedFarmPlots(int settlementId) => farmPlots.Count(plot => plot.SettlementId == settlementId) +
        projects.Count(project => project.Result == BuildingKind.FarmPlot && project.SettlementId == settlementId);
    private bool HasActiveFarmProject(int settlementId) =>
        projects.Any(project => project.Result == BuildingKind.FarmPlot && project.SettlementId == settlementId);

    public AgricultureObservation? ObserveAgriculture() => ObserveAgriculture(null);

    private AgricultureObservation? ObserveAgriculture(Animal? observer)
    {
        if (Config.Agriculture is not { } settings || observer is { Species.Human: null }) return null;
        bool Knows(int settlementId) => observer is null || observer.HomeSettlementId == settlementId;
        var home = observer is null ? null : HomeOf(observer);
        var seedStorages = storages.Where(storage => storage.Inventory.Accepts(settings.Crop.SeedResource) &&
            (observer is null || home?.AssociatedEntityIds.Contains(storage.Id) == true))
            .Select(storage => ObserveKnownStorage(storage, observer));
        return new(settings,
            Array.AsReadOnly(farmPlots.Where(plot => Knows(plot.SettlementId)).Select(plot => plot.Observe(Clock.SimulatedSeconds)).ToArray()),
            Array.AsReadOnly(settlements.Where(settlement => Knows(settlement.Id)).Select(settlement =>
            {
                var holdings = animals.Where(human => human.IsAlive && human.HomeSettlementId == settlement.Id &&
                        human.Inventory is not null && (observer is null || human.Id == observer.Id ||
                            Within(observer.Position, human.Position, observer.Species.Perception.SameSpecies) &&
                            human.Species.Name == observer.Species.Name))
                    .Select(human => (human.Id, Seeds: human.Inventory!.Quantity(settings.Crop.SeedResource))).ToArray();
                return new SettlementFarmState(settlement.Id, HomePopulation(settlement.Id), PlannedFarmPlots(settlement.Id),
                    HasActiveFarmProject(settlement.Id), holdings.Sum(holding => holding.Seeds),
                    holdings.Where(holding => holding.Id != observer?.Id).Select(holding => holding.Seeds).DefaultIfEmpty().Max());
            }).ToArray()),
            Array.AsReadOnly(projects.Where(project => project.Result == BuildingKind.FarmPlot && Knows(project.SettlementId)).Select(project => project.Observe()).ToArray()),
            Array.AsReadOnly(seedStorages.ToArray()));
    }

    // Plot footprints are squares. Existing fixed structures and sources have a one-meter clearance from their centers.
    private static bool FarmFootprintsOverlap(Position a, Position b) =>
        Math.Abs(a.X - b.X) < FarmPlot.Size && Math.Abs(a.Y - b.Y) < FarmPlot.Size;
    private bool ClearsFarmFootprints(Position position, int? exceptProject = null) =>
        farmPlots.All(plot => !FarmFootprintsOverlap(plot.Position, position)) &&
        projects.All(project => project.Id == exceptProject || project.Result != BuildingKind.FarmPlot || !FarmFootprintsOverlap(project.Position, position));

    private bool CanPlaceFarmPlot(Position position, Settlement home, int? exceptProject = null)
    {
        var half = FarmPlot.Size / 2;
        foreach (var x in new[] { position.X - half, position.X + half })
            foreach (var y in new[] { position.Y - half, position.Y + half })
            {
                var corner = new Position(x, y);
                if (!Bounds.Contains(corner) || !home.Contains(corner)) return false;
            }
        bool Clear(Position obstacle)
        {
            var dx = Math.Max(0, Math.Abs(position.X - obstacle.X) - half);
            var dy = Math.Max(0, Math.Abs(position.Y - obstacle.Y) - half);
            return dx * dx + dy * dy >= 1;
        }
        return ClearsFarmFootprints(position, exceptProject) &&
            projects.All(project => project.Result == BuildingKind.FarmPlot || Clear(project.Position)) &&
            shelters.All(shelter => Clear(shelter.Position)) && storages.All(storage => Clear(storage.Position)) &&
            sources.All(source => Clear(source.Position)) && waterSources.All(source => Clear(source.Position)) &&
            materialSources.All(source => Clear(source.Position));
    }

    private FarmPlotCheckpoint[]? CaptureFarms() => Config.Agriculture is null ? null : farmPlots.Select(plot => plot.Capture()).ToArray();

    private void RestoreFarms(FarmPlotCheckpoint[]? farms, Action<int> addId)
    {
        Require(Config.Agriculture is not null ? farms is not null : farms is null, "Farm plots do not match agriculture configuration.");
        if (Config.Agriculture is not { Crop: var crop }) return;
        foreach (var state in farms!)
        {
            addId(state.Id);
            Require(FindSettlement(state.SettlementId) is { } home && CanPlaceFarmPlot(state.Position, home) &&
                state.FoodLeft >= 0 && state.FoodLeft <= crop.FoodYield && state.SeedsLeft >= 0 && state.SeedsLeft <= crop.SeedYield &&
                (state.State switch
                {
                    PlotState.Prepared => state.SownAt is null && state.SownById is null && state.FoodLeft + state.SeedsLeft == 0,
                    PlotState.Growing => ValidSowingHistory() && state.SownAt!.Value + crop.GrowthDurationSeconds > Clock.SimulatedSeconds + 1e-9 &&
                        state.FoodLeft + state.SeedsLeft == 0,
                    PlotState.ReadyToHarvest => ValidSowingHistory() && state.SownAt!.Value + crop.GrowthDurationSeconds <= Clock.SimulatedSeconds + 1e-9 &&
                        state.FoodLeft + state.SeedsLeft > 0,
                    _ => false
                }), "Invalid farm plot.");
            farmPlots.Add(FarmPlot.Restore(state, crop));

            bool ValidSowingHistory() => state.SownAt is double sowing && InPast(sowing) && state.SownById is int actor && ValidTargetId(actor);
        }
    }

    private void AdvanceFarms()
    {
        foreach (var plot in farmPlots)
            if (plot.Mature(Clock.SimulatedSeconds))
                RecordFarming(animalById.GetValueOrDefault(plot.SownById!.Value),
                    new(CropsMatured: 1, FoodProduced: plot.Crop.FoodYield));
    }
}
