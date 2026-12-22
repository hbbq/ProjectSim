using System.Collections.ObjectModel;
using ProjectSim.Domain;

namespace ProjectSim.Ecosystem;

public sealed partial class EcosystemSimulation
{
    private static SpeciesDefinition DetachSpecies(SpeciesDefinition species) => species with
    {
        CompatibleFoodTypes = species.CompatibleFoodTypes.ToArray(),
        ThreatSpecies = species.ThreatSpecies?.ToArray(),
        Predator = species.Predator is { } predator
            ? predator with { PreySpecies = Array.AsReadOnly(predator.PreySpecies.ToArray()) }
            : null
    };

    private IEnumerable<FoodSource> VisibleCarcasses() =>
        carcasses.Where(source => !source.IsExpired(Clock.SimulatedSeconds));

    private IEnumerable<FoodSource> VisibleSources() => sources.Concat(VisibleCarcasses());

    internal FoodSource? FindFood(int id) => sources.Find(source => source.Id == id) ?? carcasses.Find(source => source.Id == id);

    private static FoodSourceState SourceSnapshot(FoodSource source) =>
        new(source.Id, source.Config.Kind, source.FoodType, source.Position.X, source.Position.Y, source.Food, source.Capacity,
            source.ExpiresAt is null ? source.NextProductionAt : null, source.Config.EnergyPerUnit,
            source.Config.ConsumptionDurationSeconds, source.Config.InteractionRange, source.ExpiresAt, source.Config.HydrationPerUnit,
            source.AnimalId, source.Species, source.DeathCause);

    private FoodSource CreateCarcass(int id, Position position, int food, double expiresAt,
        int? capacity = null, int? animalId = null, string? species = null, DeathCause? deathCause = null)
    {
        var settings = Config.Carcass!;
        var config = new FoodSourceConfig
        {
            Kind = FoodSourceKind.Carcass, FoodType = FoodType.Meat, Position = position,
            Capacity = capacity ?? settings.MeatUnits, EnergyPerUnit = settings.EnergyPerUnit, HydrationPerUnit = settings.HydrationPerUnit,
            ConsumptionDurationSeconds = settings.ConsumptionDurationSeconds, InteractionRange = settings.InteractionRange
        };
        return new FoodSource(id, config, food, 0, expiresAt, animalId, species, deathCause);
    }

    private void AddCarcass(Animal animal)
    {
        var settings = Config.Carcass!;
        var multiplier = animal.DeathCause switch
        {
            DeathCause.Predation => settings.PredationMeatMultiplier,
            DeathCause.OldAge => settings.OldAgeMeatMultiplier,
            DeathCause.Dehydration => settings.DehydrationMeatMultiplier,
            DeathCause.Starvation => settings.StarvationMeatMultiplier,
            _ => throw new InvalidOperationException("A living animal cannot leave a carcass.")
        };
        var capacity = Math.Max(1, (int)Math.Round((animal.Species.CarcassMeatUnits ?? settings.MeatUnits) * multiplier,
            MidpointRounding.AwayFromZero));
        carcasses.Add(CreateCarcass(checked(++nextEntityId), animal.Position, capacity,
            Clock.SimulatedSeconds + settings.DecaySeconds, capacity, animal.Id, animal.Species.Name, animal.DeathCause));
    }

    private void RemoveSpentCarcasses() => carcasses.RemoveAll(source =>
        source.Reservations == 0 && (source.Food == 0 || source.IsExpired(Clock.SimulatedSeconds)));

    private static bool Within(Position origin, Position target, double range) =>
        range > 0 && origin.DistanceTo(target) <= range;

    private static bool IsPrey(Animal predator, Animal candidate) =>
        predator.Id != candidate.Id && candidate.IsAlive && predator.Species.Predator is { } hunt &&
        hunt.PreySpecies.Contains(candidate.Species.Name, StringComparer.Ordinal);

    internal Animal? DetectablePrey(Animal predator, int id) =>
        animalById.TryGetValue(id, out var candidate) && candidate.BurrowId is null && IsPrey(predator, candidate) &&
        Within(predator.Position, candidate.Position, predator.Species.Perception.Prey) ? candidate : null;

    private static bool IsPredatorOf(Animal other, Animal animal) => other.IsAlive &&
        (animal.Species.ThreatSpecies is { } threats
            ? threats.Contains(other.Species.Name, StringComparer.Ordinal)
            : IsPrey(other, animal));



    internal AttackRejectionReason? AttackRejection(Animal? hunter, int preyId)
    {
        if (hunter is null || !hunter.IsAlive || !IsActive(hunter)) return AttackRejectionReason.HunterUnavailable;
        if (hunter.Species.Predator is not { } settings) return AttackRejectionReason.HunterCannotAttack;
        if (hunter.Satiety >= hunter.Species.HungerThreshold) return AttackRejectionReason.HunterSatiated;
        if (!animalById.TryGetValue(preyId, out var prey) || !prey.IsAlive || prey.BurrowId is not null) return AttackRejectionReason.PreyUnavailable;
        if (!IsPrey(hunter, prey)) return AttackRejectionReason.IncompatiblePrey;
        if (!Within(hunter.Position, prey.Position, hunter.Species.Perception.Prey)) return AttackRejectionReason.PreyUndetectable;
        if (hunter.Position.DistanceTo(prey.Position) > settings.AttackRange) return AttackRejectionReason.PreyOutOfRange;
        return null;
    }

    internal bool TryAttack(Animal hunter, Animal prey, double probability)
    {
        if (executionRandom.NextDouble() >= probability)
        {
            RecordHunt(hunter, "Missed");
            attackProbabilityFailures++;
            failedAttacks++;
            return false;
        }
        RecordHunt(hunter, "Successful");
        successfulAttacks++;
        prey.KillByPredation();
        HandleDeath(prey, hunter.Id);
        return true;
    }

    internal void RecordInvalidatedAttack(Animal? hunter, AttackRejectionReason reason)
    {
        if (hunter is not null) RecordHunt(hunter, "Rejected." + reason);
        attackEligibilityFailures++;
        failedAttacks++;
    }

    private IEnumerable<(Animal Animal, DetectionKind Kind)> AnimalDetections(Animal observer)
    {
        var ranges = observer.Species.Perception;
        foreach (var other in animals)
        {
            if (other.Id == observer.Id || !other.IsAlive || other.BurrowId is not null) continue;
            var distance = observer.Position.DistanceTo(other.Position);
            if (other.Species.Name == observer.Species.Name && ranges.SameSpecies > 0 && distance <= ranges.SameSpecies)
                yield return (other, DetectionKind.SameSpecies);
            if (ranges.Predators > 0 && distance <= ranges.Predators && IsPredatorOf(other, observer))
                yield return (other, DetectionKind.Predator);
            if (ranges.Prey > 0 && distance <= ranges.Prey && IsPrey(observer, other))
                yield return (other, DetectionKind.Prey);
        }
    }

    private IEnumerable<(FoodSource Source, DetectionKind Kind)> FoodDetections(Animal animal)
    {
        var ranges = animal.Species.Perception;
        foreach (var source in VisibleSources())
        {
            if (!animal.Species.CompatibleFoodTypes.Contains(source.FoodType)) continue;
            var carcass = source.ExpiresAt is not null;
            if (Within(animal.Position, source.Position, carcass ? ranges.Carcasses : ranges.PlantFood))
                yield return (source, carcass ? DetectionKind.Carcass : DetectionKind.PlantFood);
        }
    }

    private IEnumerable<WaterSource> WaterDetections(Animal animal) =>
        waterSources.Where(source => Within(animal.Position, source.Position, animal.Species.Hydration.DetectionRange));

    private IEnumerable<DetectedEntity> SeedDetections(Animal animal) =>
        animal.Species.Human is null ? [] : materialSources
            .Where(source => source.Config.Resource == FoodType.RootVegetableSeed &&
                Within(animal.Position, source.Position, Math.Max(animal.Species.Perception.PlantFood, source.Config.InteractionRange)))
            .Select(source => new DetectedEntity(source.Id, DetectionKind.PlantFood));

    private AnimalState InspectAnimal(Animal animal) => ObserveMemory(animal, AnimalSnapshot(animal,
        Array.AsReadOnly(AnimalDetections(animal).Select(d => new DetectedEntity(d.Animal.Id, d.Kind))
            .Concat(FoodDetections(animal).Select(d => new DetectedEntity(d.Source.Id, d.Kind)))
            .Concat(WaterDetections(animal).Select(source => new DetectedEntity(source.Id, DetectionKind.WaterSource)))
            .Concat(SeedDetections(animal)).ToArray())));

    public WorldObservation ObserveForAnimal(int actorId) => ObserveForAnimal(actorId, remember: false);

    private WorldObservation ObserveForAnimal(int actorId, bool remember)
    {
        var observer = animalById.TryGetValue(actorId, out var animal) ? animal : throw new ArgumentException($"No active animal {actorId}.");
        var contacts = AnimalDetections(observer).ToArray();
        var food = FoodDetections(observer).ToArray();
        var water = WaterDetections(observer).ToArray();
        var detected = Array.AsReadOnly(contacts.Select(d => new DetectedEntity(d.Animal.Id, d.Kind))
            .Concat(food.Select(d => new DetectedEntity(d.Source.Id, d.Kind)))
            .Concat(water.Select(source => new DetectedEntity(source.Id, DetectionKind.WaterSource)))
            .Concat(SeedDetections(observer)).ToArray());
        var self = AnimalSnapshot(observer, detected);
        // Keep the actor's current intention, and expose social observations only while their neighbors are visible.
        if (self.SocialNeighbors.Any(id => !contacts.Any(d => d.Animal.Id == id)))
            self = self with { SocialNeighbors = Array.Empty<int>(), SocialCenter = null };
        if (self.Behavior == AnimalBehavior.Hunt && self.BehaviorTargetId is int target &&
            !contacts.Any(d => d.Animal.Id == target && d.Kind == DetectionKind.Prey))
            self = self with
            {
                BehaviorDestination = null,
                CurrentActivity = self.CurrentActivity is { } activity ? activity with { Destination = null } : null,
                RemainingPlan = Array.Empty<string>()
            };

        if (self.Behavior == AnimalBehavior.SeekWater && self.BehaviorTargetId is int waterTarget &&
            !water.Any(source => source.Id == waterTarget))
            self = self with
            {
                BehaviorDestination = null, BehaviorTargetId = null, TargetSourceId = null,
                CurrentActivity = self.CurrentActivity is { } waterActivity ? waterActivity with { Destination = null, TargetId = null } : null,
                RemainingPlan = Array.Empty<string>()
            };

        var visibleAnimals = contacts.Select(d => d.Animal).DistinctBy(a => a.Id).Select(a => AnimalSnapshot(a) with
        {
            Activity = "Detected", TargetSourceId = null, CurrentActivity = null, HasPlan = false,
            RemainingPlan = Array.Empty<string>(), Behavior = AnimalBehavior.None, BehaviorDestination = null,
            BehaviorRemainingSeconds = null, BehaviorExpiresAt = null, BehaviorTargetId = null,
            FleeUntil = null, LastThreatPosition = null, WanderLegsRemaining = 0,
            SocialNeighbors = Array.Empty<int>(), SocialCenter = null, Perception = null, DecisionError = null,
            Inventory = null, Human = null, DesignatedStorageId = null, DesignatedStoragePosition = null,
            HomeSettlementId = null, HomeSettlement = null, DistanceFromHome = null, SecondsAwayFromHome = null, IsAtHome = false
        });
        var settings = new ReadOnlyDictionary<string, AnimalBehaviorConfig>(
            new Dictionary<string, AnimalBehaviorConfig> { [observer.Species.Name] = observer.Species.Behavior });
        var observation = new WorldObservation(Array.AsReadOnly(food.Select(d => SourceSnapshot(d.Source)).ToArray()),
            [], Config.WaitDurationSeconds,
            settings, Bounds, Config.Seed, Array.AsReadOnly(water.Select(WaterSnapshot).ToArray()), observer.Species.Predator, Containers: ObserveContainers(observer), WorldTime: WorldTime,
            Builders: observer.Species.Human is null ? null : ObserveBuilders(observer), Agriculture: ObserveAgriculture(observer))
            { Burrows = ObserveBurrows(observer, remember) };
        if (remember) RememberObservations(observer, observation);
        return observation with
        {
            Animals = Array.AsReadOnly(visibleAnimals.Append(ObserveMemory(observer, self)).OrderBy(a => a.Id).ToArray())
        };
    }
}
