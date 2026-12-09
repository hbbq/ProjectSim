using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record SettlementConfig
{
    public string Name { get; init; } = "Settlement";
    public Position Position { get; init; }
    public double Radius { get; init; } = 6;
    public int[] AssociatedStorageIndexes { get; init; } = [];
}

public sealed class Settlement : Entity, ISpatial
{
    internal Settlement(int id, SettlementConfig config, IEnumerable<int> associatedEntityIds) : base(id)
    {
        Name = config.Name;
        Position = config.Position;
        Radius = config.Radius;
        AssociatedEntityIds = Array.AsReadOnly(associatedEntityIds.ToArray());
    }

    public string Name { get; }
    public Position Position { get; }
    public double Radius { get; }
    public IReadOnlyList<int> AssociatedEntityIds { get; }
    public bool Contains(Position position) => Position.DistanceTo(position) <= Radius;
    internal HomeSettlementObservation ObserveHome() => new(Id, Name, Position, Radius);
}

public sealed record HomeSettlementObservation(int Id, string Name, Position Position, double Radius);
public sealed record SettlementState(int Id, string Name, Position Position, double Radius,
    IReadOnlyList<int> AssociatedEntityIds, IReadOnlyList<int> InhabitantIds, IReadOnlyList<int> InhabitantsAtHomeIds);

public sealed partial class EcosystemSimulation
{
    private readonly List<Settlement> settlements = [];
    public IReadOnlyList<Settlement> Settlements => settlements.AsReadOnly();

    public IReadOnlyList<SettlementState> ObserveSettlements() => Array.AsReadOnly(settlements.Select(settlement =>
    {
        var inhabitants = animals.Where(animal => animal.IsAlive && animal.HomeSettlementId == settlement.Id).ToArray();
        return new SettlementState(settlement.Id, settlement.Name, settlement.Position, settlement.Radius,
            settlement.AssociatedEntityIds, Array.AsReadOnly(inhabitants.Select(animal => animal.Id).ToArray()),
            Array.AsReadOnly(inhabitants.Where(animal => settlement.Contains(animal.Position)).Select(animal => animal.Id).ToArray()));
    }).ToArray());

    private static SettlementConfig DetachSettlement(SettlementConfig config) =>
        config with { AssociatedStorageIndexes = config.AssociatedStorageIndexes.ToArray() };

    private IEnumerable<int> SettlementStorageIds(SettlementConfig config) =>
        config.AssociatedStorageIndexes.Select(index => storages[index].Id);

    private Settlement? FindSettlement(int? id) =>
        id is int settlementId ? settlements.Find(settlement => settlement.Id == settlementId) : null;

    private Settlement? HomeOf(Animal animal) => FindSettlement(animal.HomeSettlementId);

    private Settlement? ConfiguredHome(SpawnerConfig config) =>
        config.HomeSettlementIndex is int index && index >= 0 && index < settlements.Count ? settlements[index] : null;

    private void SetHome(Animal animal, int? homeSettlementId)
    {
        animal.HomeSettlementId = animal.Species.Human is null ? null : FindSettlement(homeSettlementId)?.Id;
        UpdateHomePresence(animal);
    }

    private void UpdateHomePresence(Animal animal)
    {
        if (HomeOf(animal) is { } home && !home.Contains(animal.Position))
            animal.AwayFromHomeSince ??= Clock.SimulatedSeconds;
        else
            animal.AwayFromHomeSince = null;
    }
}
