using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record BurrowConfig(Position Position, int Capacity = 3, double DetectionRange = 12, double InteractionRange = 1)
{
    public const string ResidentSpecies = "Species B";
    internal bool IsValid(WorldBounds bounds) => bounds.Contains(Position) && Capacity is >= 1 and <= 10000 &&
        double.IsFinite(DetectionRange) && double.IsFinite(InteractionRange) && InteractionRange > 0 && DetectionRange >= InteractionRange;

    public static BurrowConfig[] Distributed(double width, double height) =>
        [new(new Position(.13 * width, .18 * height)), new(new Position(.36 * width, .16 * height)),
         new(new Position(.65 * width, .19 * height)), new(new Position(.86 * width, .30 * height)),
         new(new Position(.20 * width, .51 * height)), new(new Position(.44 * width, .53 * height)),
         new(new Position(.29 * width, .81 * height)), new(new Position(.67 * width, .76 * height))];

    public static EcosystemCheckpoint Introduce(EcosystemCheckpoint saved)
    {
        if (saved.Config.Burrows.Length > 0 || saved.Burrows is { Length: > 0 })
            throw new InvalidOperationException("The world already has burrows.");
        var config = Distributed(saved.Config.Width, saved.Config.Height);
        var lastId = saved.LastAllocatedEntityId;
        var features = config.Select(_ => new BurrowCheckpoint(checked(++lastId), new())).ToArray();
        return saved with { Config = saved.Config with { Burrows = config }, Burrows = features, LastAllocatedEntityId = lastId };
    }
}

public sealed record BurrowTotals(long Attempts = 0, long Entries = 0, long Exits = 0, double OccupiedSeconds = 0)
{
    internal bool IsValid => Attempts >= 0 && Entries >= 0 && Exits >= 0 &&
        double.IsFinite(OccupiedSeconds) && OccupiedSeconds >= 0;
}

public sealed record BurrowCheckpoint(int Id, BurrowTotals Totals);
public sealed record BurrowState(int Id, Position Position, int Capacity, double DetectionRange, double InteractionRange,
    IReadOnlyList<int>? OccupantIds, BurrowTotals Totals);

public sealed class Burrow(int id, BurrowConfig config) : Entity(id), ISpatial
{
    internal SortedSet<int> Occupants { get; } = [];
    public Position Position => config.Position;
    public BurrowConfig Config => config;
    public BurrowTotals Totals { get; internal set; } = new();

    internal BurrowState Observe(bool visible) => new(Id, Position, Config.Capacity, Config.DetectionRange,
        Config.InteractionRange, visible ? Array.AsReadOnly(Occupants.ToArray()) : null, new());
    internal BurrowState Inspect() => Observe(true) with { Totals = Totals };
}

public sealed record EnterBurrowRequest(int BurrowId) : ActivityRequest<EcosystemActorContext>
{
    public override string Label => $"Enter burrow {BurrowId}";
    public override Activity<EcosystemActorContext> Create() => new EnterBurrowActivity(BurrowId);
}

public sealed class EnterBurrowActivity(int burrowId) : Activity<EcosystemActorContext>("EnterBurrow", 0)
{
    public override int? TargetId => burrowId;
    protected override ActivityOutcome OnStart(EcosystemActorContext context) =>
        context.IsEligible && context.Actor is Animal animal && context.World.TryEnterBurrow(animal, burrowId)
            ? ActivityOutcome.Complete : ActivityOutcome.Fail;
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}

public sealed record LeaveBurrowRequest : ActivityRequest<EcosystemActorContext>
{
    public override string Label => "Leave burrow";
    public override Activity<EcosystemActorContext> Create() => new LeaveBurrowActivity();
}

public sealed class LeaveBurrowActivity() : Activity<EcosystemActorContext>("LeaveBurrow", 0)
{
    protected override ActivityOutcome OnStart(EcosystemActorContext context) =>
        context.IsEligible && context.Actor is Animal animal && context.World.TryLeaveBurrow(animal)
            ? ActivityOutcome.Complete : ActivityOutcome.Fail;
    protected override ActivityOutcome OnTick(EcosystemActorContext context, double seconds) => ActivityOutcome.Complete;
}

public sealed partial class EcosystemSimulation
{
    private const int BurrowMemoryCapacity = 4;
    private const double BurrowReentrySeconds = 25;
    private readonly Dictionary<int, Burrow> burrows = [];
    public IReadOnlyCollection<Burrow> Burrows => burrows.Values;
    public IReadOnlyList<BurrowState> ObserveBurrows() =>
        Array.AsReadOnly(burrows.Values.Select(burrow => burrow.Inspect()).ToArray());
    internal bool HasBurrow(int id) => burrows.ContainsKey(id);

    private void RestoreBurrows(BurrowCheckpoint[]? saved, Action<int> addId)
    {
        Require((saved?.Length ?? 0) == Config.Burrows.Length, "Missing or unexpected burrows.");
        foreach (var (state, config) in (saved ?? []).Zip(Config.Burrows))
        {
            addId(state.Id);
            Require(state.Totals is { IsValid: true }, "Invalid burrow totals.");
            burrows.Add(state.Id, new(state.Id, config) { Totals = state.Totals! });
        }
    }

    private void RestoreBurrowOccupancy(Animal animal, AnimalCheckpoint saved)
    {
        var memory = saved.KnownBurrowIds ?? [];
        Require(memory.Length <= BurrowMemoryCapacity && memory.Distinct().Count() == memory.Length && memory.All(HasBurrow) &&
            (animal.Species.Name == BurrowConfig.ResidentSpecies || (memory.Length == 0 && saved.BurrowId is null && saved.BurrowReentryAt == 0)) &&
            double.IsFinite(saved.BurrowReentryAt) && saved.BurrowReentryAt >= 0 &&
            saved.BurrowReentryAt <= Clock.SimulatedSeconds + BurrowReentrySeconds + 1e-9 &&
            saved.BurrowEntryAt.HasValue == saved.BurrowId.HasValue, $"Invalid burrow memory or state for {animal.Id}.");
        animal.KnownBurrowIds = memory.ToArray();
        animal.BurrowReentryAt = saved.BurrowReentryAt;
        if (saved.BurrowId is not int id) return;
        var burrow = burrows.GetValueOrDefault(id);
        Require(burrow is not null && animal.ShelterId is null && animal.Position.DistanceTo(burrow.Position) <= burrow.Config.InteractionRange + 1e-9 &&
            burrow.Occupants.Count < burrow.Config.Capacity &&
            saved.BurrowEntryAt is double entered && double.IsFinite(entered) && entered >= 0 && entered <= Clock.SimulatedSeconds,
            $"Invalid burrow occupant {animal.Id}.");
        burrow!.Occupants.Add(animal.Id);
        animal.BurrowId = id;
        animal.BurrowEntryAt = saved.BurrowEntryAt;
    }

    private IReadOnlyList<BurrowState>? ObserveBurrows(Animal animal, bool remember)
    {
        if (animal.Species.Name != BurrowConfig.ResidentSpecies || burrows.Count == 0) return null;
        var visible = burrows.Values.Where(burrow => Within(animal.Position, burrow.Position, burrow.Config.DetectionRange))
            .OrderBy(burrow => animal.Position.DistanceTo(burrow.Position)).ThenBy(burrow => burrow.Id)
            .Select(burrow => burrow.Id).ToArray();
        if (remember)
            animal.KnownBurrowIds = visible.Concat(animal.KnownBurrowIds).Distinct().Take(BurrowMemoryCapacity).ToArray();
        return Array.AsReadOnly(visible.Concat(animal.KnownBurrowIds).Distinct()
            .Select(id => burrows[id].Observe(visible.Contains(id))).ToArray());
    }

    private bool CanApproachBurrow(Animal animal, Burrow burrow) =>
        animal.Species.Name == BurrowConfig.ResidentSpecies && animal.BurrowId is null &&
        Clock.SimulatedSeconds >= animal.BurrowReentryAt &&
        (Within(animal.Position, burrow.Position, burrow.Config.DetectionRange) || animal.KnownBurrowIds.Contains(burrow.Id));

    internal bool TryEnterBurrow(Animal animal, int id)
    {
        if (!animal.IsAlive || !IsActive(animal) || animal.ShelterId is not null ||
            !burrows.TryGetValue(id, out var burrow) || !CanApproachBurrow(animal, burrow) ||
            burrow.Occupants.Count >= burrow.Config.Capacity ||
            animal.Position.DistanceTo(burrow.Position) > burrow.Config.InteractionRange + 1e-9)
            return false;
        burrow.Occupants.Add(animal.Id);
        animal.BurrowId = id;
        animal.BurrowEntryAt = Clock.SimulatedSeconds;
        RecordBurrow(animal, burrow, totals => totals with { Entries = totals.Entries + 1 });
        RecoveryMilestone("FirstBurrowEntry", burrow.Id, animal.Id);
        return true;
    }

    internal bool TryLeaveBurrow(Animal animal)
    {
        if (!animal.IsAlive || !IsActive(animal) || animal.BurrowId is null) return false;
        var id = animal.BurrowId.Value;
        ReleaseBurrow(animal);
        RecoveryMilestone("FirstBurrowExit", id, animal.Id);
        animal.BurrowReentryAt = Clock.SimulatedSeconds + BurrowReentrySeconds;
        animal.Behavior = AnimalBehaviorState.None;
        return true;
    }

    private void ReleaseBurrow(Animal animal)
    {
        if (animal.BurrowId is not int id) return;
        var burrow = burrows[id];
        burrow.Occupants.Remove(animal.Id);
        animal.BurrowId = null;
        animal.BurrowEntryAt = null;
        RecordBurrow(animal, burrow, totals => totals with { Exits = totals.Exits + 1 });
    }

    private void CountBurrowOccupancy(Animal animal, double seconds)
    {
        if (animal.BurrowId is int id)
            RecordBurrow(animal, burrows[id], totals => totals with { OccupiedSeconds = totals.OccupiedSeconds + seconds });
    }

    private void RecordBurrow(Animal animal, Burrow burrow, Func<BurrowTotals, BurrowTotals> update)
    {
        burrow.Totals = update(burrow.Totals);
        if (individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with
            {
                Lifetime = individual.Lifetime with { Burrows = update(individual.Lifetime.Burrows) }
            };
    }

    private Decision<EcosystemActorContext> ApplyBurrowDecision(Animal animal, PlanExecutor<EcosystemActorContext> execution,
        AnimalDecision proposal, bool immediate, bool critical)
    {
        if (animal.BurrowId is not null)
        {
            if (proposal.Plan is null or [LeaveBurrowRequest] or [WaitRequest { Name: "HideInBurrow" }])
                return proposal;
        }
        else if (proposal.Behavior.TargetId is int id && burrows.TryGetValue(id, out var burrow) &&
            CanApproachBurrow(animal, burrow) && (immediate || !critical && animal.Behavior.Kind == AnimalBehavior.BurrowRefuge))
        {
            if (proposal.Plan is null && execution.HasPlan && animal.Behavior.TargetId == id)
                return proposal;
            if (proposal.Plan is not null && (burrow.Occupants.Count < burrow.Config.Capacity ||
                !Within(animal.Position, burrow.Position, burrow.Config.DetectionRange)))
            {
                if (execution.HasPlan) RecordThreatInterruption(animal);
                execution.Abort("Seeking burrow refuge");
                animal.MemoryDestination = null;
                animal.Behavior = proposal.Behavior;
                RecordBurrow(animal, burrow, totals => totals with { Attempts = totals.Attempts + 1 });
                RecoveryMilestone("FirstBurrowEscapeAttempt", id, animal.Id);
                return proposal;
            }
        }
        execution.Reconsider = true;
        return Decision<EcosystemActorContext>.Keep();
    }
}

public sealed partial class ForagingController
{
    private static AnimalDecision? ChooseBurrow(WorldObservation world, AnimalState animal, bool immediate,
        IReadOnlyList<Position> threats, double now)
    {
        if (animal.BurrowId is int occupied)
        {
            var elapsed = now - (animal.BurrowEntryAt ?? now);
            var lowReserves = animal.Satiety < .25 * animal.MaxSatiety ||
                animal.Hydration < .25 * animal.HydrationSettings.MaxHydration;
            var state = new AnimalBehaviorState(AnimalBehavior.BurrowRefuge, null, null, [], null, occupied);
            if (elapsed >= 4 && lowReserves || elapsed >= 20 && threats.Count == 0 || elapsed >= 90)
                return Decision(state, new LeaveBurrowRequest());
            return animal.HasPlan && animal.Activity == "HideInBurrow"
                ? new(null, state) : Decision(state, new WaitRequest(5, "HideInBurrow"));
        }
        if (now < animal.BurrowReentryAt || world.Burrows is not { Count: > 0 } options) return null;
        var activeApproach = animal.Behavior == AnimalBehavior.BurrowRefuge && animal.HasPlan && animal.Activity == "MoveTo";
        if (!immediate && !activeApproach) return null;
        var refuge = options.Where(burrow => burrow.OccupantIds is null || burrow.OccupantIds.Count < burrow.Capacity)
            .Where(burrow => animal.Position.DistanceTo(burrow.Position) <= burrow.DetectionRange * 1.5)
            .Where(burrow => threats.All(threat => threat.DistanceTo(burrow.Position) >
                Math.Max(burrow.InteractionRange, animal.Position.DistanceTo(burrow.Position) - burrow.InteractionRange)))
            .OrderBy(burrow => animal.Position.DistanceTo(burrow.Position)).ThenBy(burrow => burrow.Id).FirstOrDefault();
        if (refuge is null) return null;
        var escape = new AnimalBehaviorState(AnimalBehavior.BurrowRefuge, null, refuge.Position, [], null, refuge.Id);
        if (activeApproach && animal.BehaviorTargetId == refuge.Id) return new(null, escape);
        if (!immediate) return null;

        var entry = new EnterBurrowRequest(refuge.Id);
        return animal.Position.DistanceTo(refuge.Position) <= refuge.InteractionRange
            ? Decision(escape, entry)
            : Decision(escape, new MoveToRequest(refuge.Position, MovementMode.Flee, refuge.InteractionRange, refuge.Id), entry);
    }
}
