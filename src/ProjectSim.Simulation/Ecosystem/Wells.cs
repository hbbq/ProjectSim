using ProjectSim.Domain;

namespace ProjectSim.Ecosystem;

public sealed record WellConfig
{
    public int Stone { get; init; } = 16;
    public int Wood { get; init; } = 8;
    public double WorkSeconds { get; init; } = 900;
    public double InteractionRange { get; init; } = 1.5;
    public double PreferredWaterDistance { get; init; } = 3;

    internal void Validate()
    {
        if (Stone is < 1 or > 100000 || Wood is < 1 or > 100000 ||
            !double.IsFinite(WorkSeconds) || WorkSeconds is < .001 or > 1000000 ||
            !double.IsFinite(InteractionRange) || InteractionRange is < .001 or > 10000 ||
            !double.IsFinite(PreferredWaterDistance) || PreferredWaterDistance is < .001 or > 10000)
            throw new ArgumentException("Invalid well construction settings.");
    }

    internal Dictionary<FoodType, int> Materials() => new() { [FoodType.Stone] = Stone, [FoodType.Wood] = Wood };

    internal WaterSource Complete(int id, Position position, int settlementId) =>
        new(id, new() { Position = position, InteractionRange = InteractionRange }, settlementId);
}

public sealed record WellCheckpoint(int Id, Position Position, int SettlementId);

public sealed partial class EcosystemSimulation
{
    private bool NeedsWell(Settlement home) => Config.Wells is { } wells &&
        !projects.Any(project => project.Result == BuildingKind.Well && project.SettlementId == home.Id) &&
        waterSources.All(source => source.SettlementId != home.Id &&
            source.Position.DistanceTo(home.Position) > wells.PreferredWaterDistance);

    private bool ClearsStructures(Position candidate, int? exceptProject = null) =>
        ClearsFarmFootprints(candidate) && shelters.All(shelter => shelter.Position.DistanceTo(candidate) >= 2) &&
        projects.All(project => project.Id == exceptProject || project.Position.DistanceTo(candidate) >= 2) &&
        storages.All(storage => storage.Position.DistanceTo(candidate) >= 2) &&
        waterSources.All(source => source.Position.DistanceTo(candidate) >= 2) &&
        sources.All(source => source.Position.DistanceTo(candidate) >= 2) &&
        materialSources.All(source => source.Position.DistanceTo(candidate) >= 2);

    private static bool NearWellSettlement(Position position, Settlement home) =>
        position.DistanceTo(home.Position) <= home.Radius * 1.5;

    private bool ClearsWellSite(Position candidate, int? exceptProject = null) =>
        ClearsStructures(candidate, exceptProject) && Config.Burrows.All(burrow => burrow.Position.DistanceTo(candidate) >= 2);

    private void RestoreWells(WellCheckpoint[]? wells, Action<int> addId)
    {
        foreach (var state in wells ?? [])
        {
            addId(state.Id);
            Require(Config.Wells is not null && FindSettlement(state.SettlementId) is { } home &&
                Bounds.Contains(state.Position) && NearWellSettlement(state.Position, home) && ClearsWellSite(state.Position) &&
                waterSources.All(source => source.SettlementId != home.Id) &&
                projects.All(project => project.Result != BuildingKind.Well || project.SettlementId != state.SettlementId),
                "Invalid completed well.");
            waterSources.Add(Config.Wells!.Complete(state.Id, state.Position, state.SettlementId));
        }
    }
}
