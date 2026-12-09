using System.Collections.ObjectModel;
using ProjectSim.Domain;

namespace ProjectSim.Ecosystem;

public sealed partial class EcosystemSimulation
{
    private static SpeciesDefinition DetachSpecies(SpeciesDefinition species) => species with
    {
        CompatibleFoodTypes = species.CompatibleFoodTypes.ToArray(),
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
            source.Config.ConsumptionDurationSeconds, source.Config.InteractionRange, source.ExpiresAt);

    private FoodSource CreateCarcass(int id, Position position, int food, double expiresAt)
    {
        var settings = Config.Carcass!;
        var config = new FoodSourceConfig
        {
            Kind = FoodSourceKind.Carcass, FoodType = FoodType.Meat, Position = position,
            Capacity = settings.MeatUnits, EnergyPerUnit = settings.EnergyPerUnit,
            ConsumptionDurationSeconds = settings.ConsumptionDurationSeconds, InteractionRange = settings.InteractionRange
        };
        return new FoodSource(id, config, food, 0, expiresAt);
    }

    private void AddCarcass(Position position) => carcasses.Add(CreateCarcass(checked(++nextEntityId), position,
        Config.Carcass!.MeatUnits, Clock.SimulatedSeconds + Config.Carcass.DecaySeconds));

    private void RemoveSpentCarcasses() => carcasses.RemoveAll(source =>
        source.Reservations == 0 && (source.Food == 0 || source.IsExpired(Clock.SimulatedSeconds)));

    private static bool Within(Position origin, Position target, double range) =>
        range > 0 && origin.DistanceTo(target) <= range;

    private static bool IsPrey(Animal predator, Animal candidate) =>
        predator.Id != candidate.Id && candidate.IsAlive && predator.Species.Predator is { } hunt &&
        hunt.PreySpecies.Contains(candidate.Species.Name, StringComparer.Ordinal);

    internal Animal? DetectablePrey(Animal predator, int id) =>
        animalById.TryGetValue(id, out var candidate) && IsPrey(predator, candidate) &&
        Within(predator.Position, candidate.Position, predator.Species.Perception.Prey) ? candidate : null;

    private static bool IsPredatorOf(Animal other, Animal animal) => IsPrey(other, animal) && other.IsAlive;

    private bool HasDetectablePredator(Animal animal) => animal.Species.Perception.Predators > 0 &&
        animals.Any(other => IsPredatorOf(other, animal) &&
            Within(animal.Position, other.Position, animal.Species.Perception.Predators));

    internal bool TryAttack(Animal prey, double probability)
    {
        if (executionRandom.NextDouble() >= probability)
        {
            failedAttacks++;
            return false;
        }
        successfulAttacks++;
        prey.KillByPredation();
        HandleDeath(prey);
        return true;
    }

    internal void RecordInvalidatedAttack() => failedAttacks++;

    private IEnumerable<(Animal Animal, DetectionKind Kind)> AnimalDetections(Animal observer)
    {
        var ranges = observer.Species.Perception;
        foreach (var other in animals)
        {
            if (other.Id == observer.Id || !other.IsAlive) continue;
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

    private AnimalState InspectAnimal(Animal animal) => AnimalSnapshot(animal,
        Array.AsReadOnly(AnimalDetections(animal).Select(d => new DetectedEntity(d.Animal.Id, d.Kind))
            .Concat(FoodDetections(animal).Select(d => new DetectedEntity(d.Source.Id, d.Kind))).ToArray()));

    public WorldObservation ObserveForAnimal(int actorId)
    {
        var observer = animalById.TryGetValue(actorId, out var animal) ? animal : throw new ArgumentException($"No active animal {actorId}.");
        var contacts = AnimalDetections(observer).ToArray();
        var food = FoodDetections(observer).ToArray();
        var detected = Array.AsReadOnly(contacts.Select(d => new DetectedEntity(d.Animal.Id, d.Kind))
            .Concat(food.Select(d => new DetectedEntity(d.Source.Id, d.Kind))).ToArray());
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

        var visibleAnimals = contacts.Select(d => d.Animal).DistinctBy(a => a.Id).Select(a => AnimalSnapshot(a) with
        {
            Activity = "Detected", TargetSourceId = null, CurrentActivity = null, HasPlan = false,
            RemainingPlan = Array.Empty<string>(), Behavior = AnimalBehavior.None, BehaviorDestination = null,
            BehaviorRemainingSeconds = null, BehaviorExpiresAt = null, BehaviorTargetId = null,
            SocialNeighbors = Array.Empty<int>(), SocialCenter = null, Perception = null, DecisionError = null
        });
        var settings = new ReadOnlyDictionary<string, AnimalBehaviorConfig>(
            new Dictionary<string, AnimalBehaviorConfig> { [observer.Species.Name] = observer.Species.Behavior });
        return new(Array.AsReadOnly(food.Select(d => SourceSnapshot(d.Source)).ToArray()),
            Array.AsReadOnly(visibleAnimals.Append(self).OrderBy(a => a.Id).ToArray()), Config.WaitDurationSeconds,
            settings, Bounds, Config.Seed, observer.Species.Predator);
    }
}
