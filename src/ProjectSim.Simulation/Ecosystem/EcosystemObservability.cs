using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public enum AttackRejectionReason
{
    HunterUnavailable, HunterCannotAttack, HunterSatiated, PreyUnavailable, IncompatiblePrey, PreyUndetectable, PreyOutOfRange
}

public sealed record IndividualDiagnosticsConfig
{
    public double WindowSeconds { get; init; } = 300;
    public double SampleIntervalSeconds { get; init; } = 10;
    public int Capacity { get; init; } = 128;
    public double CriticalReserveFraction { get; init; } = .1;

    public void Validate()
    {
        if (!double.IsFinite(WindowSeconds) || WindowSeconds < 1 || WindowSeconds > 3600 ||
            !double.IsFinite(SampleIntervalSeconds) || SampleIntervalSeconds < 1 || SampleIntervalSeconds > WindowSeconds ||
            Capacity is < 2 or > 1024 || !double.IsFinite(CriticalReserveFraction) || CriticalReserveFraction <= 0 || CriticalReserveFraction >= 1)
            throw new ArgumentException("Invalid individual diagnostics settings.");
    }
}

public sealed record LifetimeStatistics(
    double InstrumentedSinceSeconds, bool FullLifetime, double ObservedSeconds, double DistanceTraveled,
    Dictionary<string, double> IntentionSeconds, Dictionary<string, double> ActivitySeconds,
    double HungrySeconds, double ThirstySeconds, double CriticalSatietySeconds, double CriticalHydrationSeconds,
    Dictionary<FoodType, long> FoodConsumed, long CompletedDrinks, double HydrationReceived,
    int[] OffspringIds, Dictionary<string, long> HuntingOutcomes,
    Dictionary<FoodType, long> Gathered, Dictionary<FoodType, long> Deposited, Dictionary<FoodType, long> Withdrawn,
    double HomeSeconds, double AwaySeconds, long ToolsCrafted = 0, double ConstructionWorkSeconds = 0,
    long BuildingsCompleted = 0, double ShelterOccupiedSeconds = 0, double ShelterRestingSeconds = 0, FarmingTotals? Agriculture = null)
{
    public SurvivalTotals Survival { get; init; } = new();
    public BurrowTotals Burrows { get; init; } = new();
    public long WellsInitiated { get; init; }
    public long WellsCompleted { get; init; }
    public Dictionary<int, WaterUseTotal>? WaterBySource { get; init; }
    public EnduranceTotals Endurance { get; init; }
}

public sealed record IndividualDiagnostic(double SimulatedSeconds, Position Position, double Satiety, double Hydration,
    AnimalBehavior Intention, string? Activity, string Kind, string? Reason, int[] ThreatIds, bool Hungry, bool Thirsty,
    bool CriticalSatiety = false, bool CriticalHydration = false, double? ThreatDistance = null, int? DestinationId = null,
    double? Endurance = null, bool Exhausted = false);

public sealed record IndividualDeath(double SimulatedSeconds, double AgeSeconds, DeathCause Cause, Position Position,
    double Satiety, double Hydration, AnimalBehavior Intention, string? Activity, int? AttackerId, int? CarcassId,
    int? HomeSettlementId, string? ActivityStatus = null, string? ActivityReason = null,
    double? MaxSatiety = null, double? MaxHydration = null, double? HungerThreshold = null, double? ThirstThreshold = null,
    double? ThreatDistance = null, double? FoodDistance = null, double? WaterDistance = null,
    double? RememberedFoodDistance = null, double? RememberedWaterDistance = null);

public sealed record IndividualHistory(int Id, string Species, AnimalOrigin Origin, double BirthSimulatedSeconds,
    int[] ParentIds, int? SpawnerId, LifetimeStatistics Lifetime, IndividualDiagnostic[] Diagnostics,
    IndividualDeath? Death = null, Position? BirthPosition = null, bool ParentageKnown = true, string? DisplayName = null);

public sealed record IndividualLifecycleRecord(string Type, double SimulatedSeconds, IndividualHistory Individual, long Tick = 0);

public sealed record SpeciesObservabilityTotals(string Species, DaylightPhase Phase, double ObservedSeconds,
    double HungrySeconds, double ThirstySeconds, double CriticalSatietySeconds, double CriticalHydrationSeconds,
    Dictionary<FoodType, long> FoodConsumed, long CompletedDrinks, double HydrationReceived,
    Dictionary<string, long> HuntingOutcomes, long NaturalBirths, long ArtificialSpawns, Dictionary<DeathCause, long> Deaths)
{
    public SurvivalTotals Survival { get; init; } = new();
    public long SpawnedDeaths { get; init; }
    public double SpawnedSurvivalSeconds { get; init; }
    public Dictionary<string, double> IntentionSeconds { get; init; } = [];
    public EnduranceTotals Endurance { get; init; }
}

public sealed record ResourceTransferTotal(int StorageEntityId, FoodType FoodType, long Deposited, long Withdrawn,
    string Species, DaylightPhase Phase);
public sealed record ObservabilityTotals(double InstrumentedSinceSeconds, SpeciesObservabilityTotals[] Species,
    ResourceTransferTotal[] Transfers, BuilderObservabilityTotals? Builders = null, FarmingTotals? Agriculture = null);
public sealed record ObservabilityCheckpoint(ObservabilityTotals Totals, IndividualLifecycleRecord[] PendingLifecycleRecords,
    BuilderMilestone[]? PendingBuilderEvents = null, FarmingMilestone[]? PendingAgricultureEvents = null,
    string[]? RecoveryFirsts = null, RecoveryEvent[]? PendingRecoveryEvents = null);

public sealed record RecoveryEvent(string Type, long Tick, double SimulatedSeconds, int EntityId, int? AnimalId);

public sealed partial class EcosystemSimulation
{
    private readonly HashSet<string> recoveryFirsts = new(StringComparer.Ordinal);
    private readonly List<RecoveryEvent> recoveryEvents = [];

    internal void RecoveryMilestone(string type, int entityId, int? animalId = null)
    {
        if (recoveryFirsts.Add(type))
            recoveryEvents.Add(new(type, Clock.Tick, Clock.SimulatedSeconds, entityId, animalId));
    }

    public RecoveryEvent[] DrainRecoveryEvents()
    {
        var result = recoveryEvents.ToArray();
        recoveryEvents.Clear();
        return result;
    }

    private readonly Dictionary<int, IndividualHistory> individuals = [];
    private readonly Dictionary<int, double> nextDiagnosticAt = [];
    private readonly List<IndividualLifecycleRecord> lifecycleRecords = [];
    private readonly Dictionary<(string Species, DaylightPhase Phase), SpeciesObservabilityTotals> observabilitySpecies = [];
    private readonly Dictionary<(int Id, FoodType Type, string Species, DaylightPhase Phase), ResourceTransferTotal> observabilityTransfers = [];
    private double instrumentedSinceSeconds;

    public ObservabilityTotals ObservabilityTotals => new(instrumentedSinceSeconds,
        observabilitySpecies.Values.OrderBy(row => row.Species, StringComparer.Ordinal).ThenBy(row => row.Phase)
            .Select(row => DetachSpeciesTotals(row) with { Endurance = enduranceBySpecies.GetValueOrDefault((row.Species, row.Phase)) })
            .ToArray(),
        observabilityTransfers.Values.OrderBy(row => row.StorageEntityId).ThenBy(row => row.FoodType)
            .ThenBy(row => row.Species, StringComparer.Ordinal).ThenBy(row => row.Phase).ToArray(), BuilderTotals,
        Config.Agriculture is null ? null : AgricultureTotals);

    public IndividualHistory? InspectIndividual(int id) => individuals.TryGetValue(id, out var individual)
        ? DetachIndividual(WithEnduranceHistory(individual, animalById[id])) : null;

    private static IndividualHistory WithEnduranceHistory(IndividualHistory individual, Animal animal) =>
        individual with { Lifetime = individual.Lifetime with { Endurance = animal.EnduranceHistory } };

    public IndividualLifecycleRecord[] DrainLifecycleRecords()
    {
        var result = lifecycleRecords.ToArray();
        lifecycleRecords.Clear();
        return result;
    }

    private static LifetimeStatistics EmptyLifetime(double since, bool full) =>
        new(since, full, 0, 0, [], [], 0, 0, 0, 0, [], 0, 0, [], [], [], [], [], 0, 0);

    private static IndividualHistory DetachIndividual(IndividualHistory individual) => individual with
    {
        ParentIds = individual.ParentIds.ToArray(),
        Lifetime = individual.Lifetime with
        {
            Survival = individual.Lifetime.Survival.Detach(),
            WaterBySource = individual.Lifetime.WaterBySource is { } uses ? new(uses) : null,
            IntentionSeconds = new(individual.Lifetime.IntentionSeconds), ActivitySeconds = new(individual.Lifetime.ActivitySeconds),
            FoodConsumed = new(individual.Lifetime.FoodConsumed), OffspringIds = individual.Lifetime.OffspringIds.ToArray(),
            HuntingOutcomes = new(individual.Lifetime.HuntingOutcomes), Gathered = new(individual.Lifetime.Gathered),
            Deposited = new(individual.Lifetime.Deposited), Withdrawn = new(individual.Lifetime.Withdrawn)
        },
        Diagnostics = individual.Diagnostics.Select(row => row with { ThreatIds = row.ThreatIds.ToArray() }).ToArray()
    };

    private static SpeciesObservabilityTotals DetachSpeciesTotals(SpeciesObservabilityTotals row) => row with
    {
        Survival = row.Survival.Detach(), IntentionSeconds = new(row.IntentionSeconds),
        FoodConsumed = new(row.FoodConsumed), HuntingOutcomes = new(row.HuntingOutcomes), Deaths = new(row.Deaths)
    };

    private SpeciesObservabilityTotals SpeciesTotals(Animal animal, DaylightPhase phase)
    {
        var key = (animal.Species.Name, phase);
        if (!observabilitySpecies.TryGetValue(key, out var totals))
            observabilitySpecies.Add(key, totals = new(animal.Species.Name, phase, 0, 0, 0, 0, 0, [], 0, 0, [], 0, 0, []));
        return totals;
    }

    private void StartIndividual(Animal animal, int? parentId, int? spawnerId)
    {
        var individual = new IndividualHistory(animal.Id, animal.Species.Name, animal.Origin, Clock.SimulatedSeconds,
            parentId is int parent ? [parent] : [], spawnerId, EmptyLifetime(Clock.SimulatedSeconds, true), [],
            BirthPosition: animal.Position, DisplayName: animal.DisplayName);
        individuals.Add(animal.Id, individual);
        nextDiagnosticAt[animal.Id] = Clock.SimulatedSeconds;
        if (parentId is int id && individuals.TryGetValue(id, out var parentHistory))
            individuals[id] = parentHistory with { Lifetime = parentHistory.Lifetime with
                { OffspringIds = [..parentHistory.Lifetime.OffspringIds, animal.Id] } };
        var type = animal.Origin switch
        {
            AnimalOrigin.NaturalBirth => "NaturalBirth", AnimalOrigin.Spawned => "ArtificialSpawn", _ => "InitialPopulation"
        };
        lifecycleRecords.Add(new(type, Clock.SimulatedSeconds, DetachIndividual(individual), Clock.Tick));
        var totals = SpeciesTotals(animal, WorldTime.Phase);
        observabilitySpecies[(animal.Species.Name, WorldTime.Phase)] = totals with
        {
            NaturalBirths = totals.NaturalBirths + (animal.Origin == AnimalOrigin.NaturalBirth ? 1 : 0),
            ArtificialSpawns = totals.ArtificialSpawns + (animal.Origin == AnimalOrigin.Spawned ? 1 : 0)
        };
    }

    // Metabolic decay is continuous within an executed interval. Movement, nutrition and reproduction
    // change reserves at their existing execution boundaries and affect the following interval.
    private void AccumulateIndividualInterval(Animal animal, double from, double seconds, double metabolism)
    {
        if (!animal.IsAlive || !individuals.TryGetValue(animal.Id, out var individual)) return;
        var lifetime = individual.Lifetime;
        var energyRate = animal.BasalEnergyPerSecond * metabolism;
        var waterRate = animal.Species.Hydration.BasalWaterPerSecond * metabolism;
        Add(lifetime.IntentionSeconds, animal.Behavior.Kind.ToString(), seconds);
        var hungry = BelowDuration(animal.Satiety, energyRate, animal.Species.HungerThreshold, seconds);
        var thirsty = BelowDuration(animal.Hydration, waterRate, animal.Species.Hydration.ThirstThreshold, seconds);
        var criticalSatiety = BelowDuration(animal.Satiety, energyRate, animal.MaxSatiety * Config.Diagnostics.CriticalReserveFraction, seconds);
        var criticalHydration = BelowDuration(animal.Hydration, waterRate,
            animal.Species.Hydration.MaxHydration * Config.Diagnostics.CriticalReserveFraction, seconds);
        var distance = NearestThreat(animal);
        var ranges = ForagingController.ThreatRanges(animal.Species);
        var avoidance = distance <= ranges.Avoidance && distance > ranges.Escape;
        var fleeing = animal.Behavior.Kind == AnimalBehavior.Flee;
        var home = HomeOf(animal);
        var atHome = home?.Contains(animal.Position) == true;
        individuals[animal.Id] = individual with { Lifetime = lifetime with
        {
            Survival = lifetime.Survival.Advance(distance.HasValue, avoidance, fleeing, seconds, Math.Max(criticalSatiety, criticalHydration)),
            ObservedSeconds = lifetime.ObservedSeconds + seconds,
            HungrySeconds = lifetime.HungrySeconds + hungry, ThirstySeconds = lifetime.ThirstySeconds + thirsty,
            CriticalSatietySeconds = lifetime.CriticalSatietySeconds + criticalSatiety,
            CriticalHydrationSeconds = lifetime.CriticalHydrationSeconds + criticalHydration,
            HomeSeconds = lifetime.HomeSeconds + (atHome ? seconds : 0),
            AwaySeconds = lifetime.AwaySeconds + (home is not null && !atHome ? seconds : 0)
        } };
        // Split at phase boundaries, including custom short days and intervals spanning midnight.
        var remaining = seconds;
        var cursor = from;
        while (remaining > 1e-9)
        {
            var phase = Config.DayNight.At(cursor + 1e-8).Phase;
            var day = Config.DayNight.DayLengthSeconds;
            var within = cursor % day;
            var boundary = NextPhaseBoundary(within, day);
            var span = Math.Min(remaining, boundary - within);
            var elapsed = cursor - from;
            var totals = SpeciesTotals(animal, phase);
            Add(totals.IntentionSeconds, animal.Behavior.Kind.ToString(), span);
            // Both critical intervals are suffixes of this metabolic interval.
            var critical = Math.Clamp(elapsed + span - (seconds - Math.Max(criticalSatiety, criticalHydration)), 0, span);
            observabilitySpecies[(animal.Species.Name, phase)] = totals with
            {
                Survival = totals.Survival.Advance(distance.HasValue, avoidance, fleeing, span, critical),
                ObservedSeconds = totals.ObservedSeconds + span,
                HungrySeconds = totals.HungrySeconds + BelowDuration(animal.Satiety - energyRate * elapsed,
                    energyRate, animal.Species.HungerThreshold, span),
                ThirstySeconds = totals.ThirstySeconds + BelowDuration(animal.Hydration - waterRate * elapsed,
                    waterRate, animal.Species.Hydration.ThirstThreshold, span),
                CriticalSatietySeconds = totals.CriticalSatietySeconds + BelowDuration(animal.Satiety - energyRate * elapsed,
                    energyRate, animal.MaxSatiety * Config.Diagnostics.CriticalReserveFraction, span),
                CriticalHydrationSeconds = totals.CriticalHydrationSeconds + BelowDuration(animal.Hydration - waterRate * elapsed,
                    waterRate, animal.Species.Hydration.MaxHydration * Config.Diagnostics.CriticalReserveFraction, span)
            };
            remaining -= span;
            cursor += span;
        }
    }

    private double NextPhaseBoundary(double within, double day)
    {
        var clock = Config.DayNight;
        if (within + 1e-9 < clock.DawnHour / 24 * day) return clock.DawnHour / 24 * day;
        if (within + 1e-9 < clock.DayHour / 24 * day) return clock.DayHour / 24 * day;
        if (within + 1e-9 < clock.DuskHour / 24 * day) return clock.DuskHour / 24 * day;
        if (within + 1e-9 < clock.NightHour / 24 * day) return clock.NightHour / 24 * day;
        return day;
    }

    private void AccumulateActivityTime(Animal animal, Activity<EcosystemActorContext>? activity, double seconds)
    {
        if (activity is { Status: ActivityStatus.Running } && individuals.TryGetValue(animal.Id, out var individual))
            Add(individual.Lifetime.ActivitySeconds, activity.Name, seconds);
    }

    private static double BelowDuration(double reserve, double rate, double threshold, double seconds) =>
        reserve < threshold ? seconds : rate > 0 ? Math.Clamp(seconds - (reserve - threshold) / rate, 0, seconds) : 0;

    private static void Add<TKey>(Dictionary<TKey, long> values, TKey key, long quantity) where TKey : notnull =>
        values[key] = values.GetValueOrDefault(key) + quantity;
    private static void Add(Dictionary<string, double> values, string key, double seconds) =>
        values[key] = values.GetValueOrDefault(key) + seconds;

    internal void RecordDistance(Animal animal, double distance)
    {
        if (individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
                { DistanceTraveled = individual.Lifetime.DistanceTraveled + distance } };
    }

    internal void RecordMeal(Animal animal, FoodType type)
    {
        if (!individuals.TryGetValue(animal.Id, out var individual)) return;
        Add(individual.Lifetime.FoodConsumed, type, 1);
        Add(SpeciesTotals(animal, WorldTime.Phase).FoodConsumed, type, 1);
        if (type == FoodType.RootVegetable) RecordFarming(animal, new(RootVegetablesConsumed: 1));
    }

    internal void RecordIndividualDrink(Animal animal, double received)
    {
        if (!individuals.TryGetValue(animal.Id, out var individual)) return;
        individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
        { CompletedDrinks = individual.Lifetime.CompletedDrinks + 1, HydrationReceived = individual.Lifetime.HydrationReceived + received } };
        var totals = SpeciesTotals(animal, WorldTime.Phase);
        observabilitySpecies[(animal.Species.Name, WorldTime.Phase)] = totals with
        { CompletedDrinks = totals.CompletedDrinks + 1, HydrationReceived = totals.HydrationReceived + received };
    }

    internal void RecordIndividualGather(Animal animal, FoodType type)
    {
        if (individuals.TryGetValue(animal.Id, out var individual)) Add(individual.Lifetime.Gathered, type, 1);
    }

    internal void RecordIndividualTransfer(Animal animal, int targetId, FoodType type, bool deposit, int quantity)
    {
        if (individuals.TryGetValue(animal.Id, out var individual))
            Add(deposit ? individual.Lifetime.Deposited : individual.Lifetime.Withdrawn, type, quantity);
        var container = FindContainer(targetId);
        if (!deposit && container?.Kind == InventoryContainerKind.DroppedResources && individual is not null)
        {
            Add(individual.Lifetime.Survival.Recovered, type, quantity);
            Add(SpeciesTotals(animal, WorldTime.Phase).Survival.Recovered, type, quantity);
        }
        if (container?.Kind != InventoryContainerKind.Storage) return;
        if (type.IsMaterial()) RecordMaterialStorageTransfer(deposit, quantity);
        if (type is FoodType.RootVegetable or FoodType.RootVegetableSeed)
            RecordFarming(animal, new(Deposited: deposit ? quantity : 0, Withdrawn: deposit ? 0 : quantity));
        var key = (targetId, type, animal.Species.Name, WorldTime.Phase);
        var total = observabilityTransfers.GetValueOrDefault(key) ?? new(targetId, type, 0, 0, animal.Species.Name, WorldTime.Phase);
        observabilityTransfers[key] = total with
        { Deposited = total.Deposited + (deposit ? quantity : 0), Withdrawn = total.Withdrawn + (deposit ? 0 : quantity) };
    }

    private void RecordHunt(Animal animal, string outcome)
    {
        if (individuals.TryGetValue(animal.Id, out var individual)) Add(individual.Lifetime.HuntingOutcomes, outcome, 1);
        Add(SpeciesTotals(animal, WorldTime.Phase).HuntingOutcomes, outcome, 1);
    }

    private void CaptureDiagnostic(Animal animal, string kind, string? reason = null)
    {
        if (!individuals.TryGetValue(animal.Id, out var individual)) return;
        var current = Actor(animal.Id).Execution.Current;
        var diagnostic = new IndividualDiagnostic(Clock.SimulatedSeconds, animal.Position, animal.Satiety, animal.Hydration,
            animal.Behavior.Kind, current?.Name, kind, reason,
            AnimalDetections(animal).Where(contact => contact.Kind == DetectionKind.Predator).Select(contact => contact.Animal.Id).Take(8).ToArray(),
            animal.Satiety < animal.Species.HungerThreshold, animal.Hydration < animal.Species.Hydration.ThirstThreshold,
            animal.Satiety < animal.MaxSatiety * Config.Diagnostics.CriticalReserveFraction,
            animal.Hydration < animal.Species.Hydration.MaxHydration * Config.Diagnostics.CriticalReserveFraction,
            NearestThreat(animal), animal.MemoryDestination?.EntityId ?? animal.Behavior.TargetId, animal.Endurance, animal.Exhausted);
        var cutoff = Clock.SimulatedSeconds - Config.Diagnostics.WindowSeconds;
        individuals[animal.Id] = individual with
        { Diagnostics = individual.Diagnostics.Where(row => row.SimulatedSeconds >= cutoff).Append(diagnostic).TakeLast(Config.Diagnostics.Capacity).ToArray() };
    }

    private void SampleIndividual(Animal animal)
    {
        var individual = individuals[animal.Id];
        var last = individual.Diagnostics.LastOrDefault();
        var activity = Actor(animal.Id).Execution.Current;
        var changed = last is not null && (last.Intention != animal.Behavior.Kind || last.Activity != activity?.Name ||
            last.Exhausted != animal.Exhausted);
        if (changed || Clock.SimulatedSeconds + 1e-9 >= nextDiagnosticAt.GetValueOrDefault(animal.Id))
        {
            CaptureDiagnostic(animal, changed ? "Transition" : "Sample", activity?.Reason);
            nextDiagnosticAt[animal.Id] = Clock.SimulatedSeconds + Config.Diagnostics.SampleIntervalSeconds;
        }
        else if (individual.Diagnostics.Length > 0 && individual.Diagnostics[0].SimulatedSeconds < Clock.SimulatedSeconds - Config.Diagnostics.WindowSeconds)
        {
            individuals[animal.Id] = individual with { Diagnostics = individual.Diagnostics
                .Where(row => row.SimulatedSeconds >= Clock.SimulatedSeconds - Config.Diagnostics.WindowSeconds).ToArray() };
        }
    }

    private void RecordActorDiagnostic(int id, string message)
    {
        if (animalById.TryGetValue(id, out var animal) && individuals.ContainsKey(id))
            CaptureDiagnostic(animal, "Activity", message);
    }

    private void RecordIndividualDeath(Animal animal, IndividualDeath death)
    {
        CaptureDiagnostic(animal, "Death", animal.DeathCause?.ToString());
        var individual = WithEnduranceHistory(individuals[animal.Id], animal) with { Death = DeathDistances(animal, death) };
        lifecycleRecords.Add(new("Death", Clock.SimulatedSeconds, DetachIndividual(individual), Clock.Tick));
        var totals = SpeciesTotals(animal, WorldTime.Phase);
        Add(totals.Deaths, death.Cause, 1);
        if (animal.Origin == AnimalOrigin.Spawned)
            observabilitySpecies[(animal.Species.Name, WorldTime.Phase)] = totals with
            {
                SpawnedDeaths = totals.SpawnedDeaths + 1,
                SpawnedSurvivalSeconds = totals.SpawnedSurvivalSeconds + death.AgeSeconds
            };
        individuals.Remove(animal.Id);
        nextDiagnosticAt.Remove(animal.Id);
    }

    private void RestoreObservability(ObservabilityCheckpoint? saved)
    {
        instrumentedSinceSeconds = saved?.Totals.InstrumentedSinceSeconds ?? Clock.SimulatedSeconds;
        if (saved is null) return;
        recoveryFirsts.UnionWith(saved.RecoveryFirsts ?? []);
        recoveryEvents.AddRange(saved.PendingRecoveryEvents ?? []);
        RestoreBuilderObservability(saved);
        foreach (var row in saved.Totals.Species)
        {
            var key = (row.Species, row.Phase);
            observabilitySpecies.Add(key, DetachSpeciesTotals(row));
            enduranceBySpecies.Add(key, row.Endurance);
        }
        foreach (var row in saved.Totals.Transfers) observabilityTransfers.Add((row.StorageEntityId, row.FoodType, row.Species, row.Phase), row);
        lifecycleRecords.AddRange(saved.PendingLifecycleRecords.Select(record => record with { Individual = DetachIndividual(record.Individual) }));
    }

    private void RestoreIndividual(Animal animal, IndividualHistory? saved)
    {
        var individual = saved is null
            ? new IndividualHistory(animal.Id, animal.Species.Name, animal.Origin, Clock.SimulatedSeconds - animal.AgeSeconds,
                [], null, EmptyLifetime(Clock.SimulatedSeconds, false), [], ParentageKnown: false, DisplayName: animal.DisplayName)
            : DetachIndividual(saved);
        if (individual.Id != animal.Id || individual.Species != animal.Species.Name || individual.DisplayName != animal.DisplayName || individual.Death is not null ||
            !double.IsFinite(individual.BirthSimulatedSeconds) || individual.BirthSimulatedSeconds < 0 ||
            individual.BirthSimulatedSeconds > Clock.SimulatedSeconds || individual.Lifetime.InstrumentedSinceSeconds > Clock.SimulatedSeconds ||
            individual.Diagnostics.Length > Config.Diagnostics.Capacity)
            throw new InvalidDataException($"Invalid individual history for animal {animal.Id}.");
        ValidateIndividual(individual, animal);
        animal.EnduranceHistory = individual.Lifetime.Endurance;
        individuals.Add(animal.Id, individual);
        nextDiagnosticAt[animal.Id] = individual.Diagnostics.LastOrDefault()?.SimulatedSeconds + Config.Diagnostics.SampleIntervalSeconds ?? Clock.SimulatedSeconds;
    }

    private void ValidateIndividual(IndividualHistory individual, Animal animal)
    {
        var lifetime = individual.Lifetime;
        Require(lifetime.Agriculture is null or { Valid: true }, "Invalid individual agriculture totals.");
        Require(lifetime.WellsInitiated >= 0 && lifetime.WellsCompleted >= 0 && ValidWaterUses(lifetime.WaterBySource),
            "Invalid individual well or water use totals.");
        double[] durations = [lifetime.InstrumentedSinceSeconds, lifetime.ObservedSeconds, lifetime.DistanceTraveled,
            lifetime.HungrySeconds, lifetime.ThirstySeconds, lifetime.CriticalSatietySeconds, lifetime.CriticalHydrationSeconds,
            lifetime.HydrationReceived, lifetime.HomeSeconds, lifetime.AwaySeconds, lifetime.ConstructionWorkSeconds,
            lifetime.ShelterOccupiedSeconds, lifetime.ShelterRestingSeconds, lifetime.Endurance.ObservedSeconds,
            lifetime.Endurance.ReserveUnitSeconds, lifetime.Endurance.SprintSeconds, lifetime.Endurance.ExhaustedSeconds,
            lifetime.Endurance.RecoverySeconds];
        // Lifetime adds fractional ticks repeatedly. The clock multiplies tick by duration.
        // Allow sub-millisecond roundoff on long lives, always below a fraction of a tick.
        var elapsed = Clock.SimulatedSeconds - lifetime.InstrumentedSinceSeconds;
        var tolerance = Math.Max(1e-8, Math.Min(Clock.TickSeconds / 100, elapsed * 1e-9));
        Require(durations.All(Nonnegative) && lifetime.InstrumentedSinceSeconds >= individual.BirthSimulatedSeconds - 1e-8 &&
            lifetime.ObservedSeconds <= elapsed + tolerance &&
            lifetime.CompletedDrinks >= 0 && lifetime.ToolsCrafted >= 0 && lifetime.BuildingsCompleted >= 0 && individual.Origin == animal.Origin &&
            (individual.BirthPosition is null || Bounds.Contains(individual.BirthPosition.Value)) &&
            (individual.SpawnerId is null || ValidTargetId(individual.SpawnerId.Value)) &&
            individual.ParentIds.Concat(lifetime.OffspringIds).All(id => ValidTargetId(id) && id != animal.Id) &&
            lifetime.IntentionSeconds.Values.Concat(lifetime.ActivitySeconds.Values).All(Nonnegative) &&
            lifetime.HuntingOutcomes.Values.All(value => value >= 0), $"Invalid lifetime statistics for animal {animal.Id}.");
        foreach (var amounts in new[] { lifetime.FoodConsumed, lifetime.Gathered, lifetime.Deposited, lifetime.Withdrawn })
            Require(amounts.All(pair => Enum.IsDefined(pair.Key) && pair.Value >= 0), $"Invalid lifetime resource count for animal {animal.Id}.");
        var previous = double.NegativeInfinity;
        foreach (var diagnostic in individual.Diagnostics)
        {
            Require(Nonnegative(diagnostic.SimulatedSeconds) && diagnostic.SimulatedSeconds >= previous &&
                diagnostic.SimulatedSeconds <= Clock.SimulatedSeconds && Bounds.Contains(diagnostic.Position) &&
                Nonnegative(diagnostic.Satiety) && Nonnegative(diagnostic.Hydration) && Enum.IsDefined(diagnostic.Intention) &&
                (diagnostic.Endurance is not double reserve || Nonnegative(reserve)) &&
                diagnostic.ThreatIds.All(ValidTargetId), $"Invalid diagnostic history for animal {animal.Id}.");
            previous = diagnostic.SimulatedSeconds;
        }
    }
}
