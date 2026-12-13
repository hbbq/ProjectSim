using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record SurvivalTotals(double AwareSeconds = 0, double AvoidanceSeconds = 0,
    double CriticalSeconds = 0, double CriticalFleeSeconds = 0, long FoodInterruptions = 0,
    long WaterInterruptions = 0, long MemoryDestinations = 0, long MemorySuccesses = 0, long MemoryMisses = 0)
{
    public Dictionary<FoodType, long> Recovered { get; init; } = [];

    internal SurvivalTotals Detach() => this with { Recovered = new(Recovered) };

    internal SurvivalTotals Advance(bool aware, bool avoiding, bool fleeing, double span, double critical) =>
        !aware && !fleeing ? this : this with
        {
            AwareSeconds = AwareSeconds + (aware ? span : 0),
            AvoidanceSeconds = AvoidanceSeconds + (avoiding ? span : 0),
            CriticalSeconds = CriticalSeconds + (aware ? critical : 0),
            CriticalFleeSeconds = CriticalFleeSeconds + (fleeing ? critical : 0)
        };
}

public sealed partial class EcosystemSimulation
{
    // At death IsPrey already excludes the observer. Use the same species and distance
    // tests while retaining the last position, including for a just-killed prey animal.
    private double? NearestThreat(Animal animal)
    {
        var radius = animal.Species.Perception.Predators;
        if (radius <= 0) return null;
        double? nearest = null;
        foreach (var other in animals)
        {
            if (other == animal || !other.IsAlive) continue;
            var threat = animal.Species.ThreatSpecies?.Contains(other.Species.Name)
                ?? other.Species.Predator?.PreySpecies.Contains(animal.Species.Name) == true;
            if (!threat) continue;
            var distance = animal.Position.DistanceTo(other.Position);
            if (distance <= radius && (nearest is null || distance < nearest)) nearest = distance;
        }
        return nearest;
    }

    private IndividualDeath DeathDistances(Animal animal, IndividualDeath death)
    {
        var remembered = RememberedDistances(animal);
        var food = FoodDetections(animal).Where(d => d.Source.Food > 0 && d.Source.AnimalId != animal.Id)
            .Select(d => d.Source.Position);
        if (animal.Inventory is { } inventory)
        {
            bool Edible(InventoryState state) => state.Quantities.Any(pair =>
                pair.Value > 0 && animal.Species.CompatibleFoodTypes.Contains(pair.Key));
            if (inventory.Available == 0) food = [];
            if (Edible(inventory.Observe())) food = food.Append(animal.Position);
            if (inventory.Available > 0)
                food = food.Concat(ObserveContainers(animal).Where(c => Edible(c.Inventory)).Select(c => c.Position))
                    .Concat(farmPlots.Where(p => p.SettlementId == animal.HomeSettlementId && p.AvailableFood > 0 &&
                        animal.Species.CompatibleFoodTypes.Contains(p.Crop.FoodResource) &&
                        Within(animal.Position, p.Position, animal.Species.Perception.PlantFood)).Select(p => p.Position));
        }
        return death with
        {
            ThreatDistance = NearestThreat(animal),
            FoodDistance = food.Select(p => (double?)animal.Position.DistanceTo(p)).Min(),
            WaterDistance = WaterDetections(animal).Select(s => (double?)animal.Position.DistanceTo(s.Position)).Min(),
            RememberedFoodDistance = remembered.Food, RememberedWaterDistance = remembered.Water
        };
    }

    private void UpdateSurvival(Animal animal, Func<SurvivalTotals, SurvivalTotals> update)
    {
        var individual = individuals[animal.Id];
        individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
            { Survival = update(individual.Lifetime.Survival) } };
        var phase = WorldTime.Phase;
        var totals = SpeciesTotals(animal, phase);
        observabilitySpecies[(animal.Species.Name, phase)] = totals with { Survival = update(totals.Survival) };
    }

    private void RecordMemoryVisit(Animal animal, bool? success)
    {
        UpdateSurvival(animal, totals => success switch
        {
            true => totals with { MemorySuccesses = totals.MemorySuccesses + 1 },
            false => totals with { MemoryMisses = totals.MemoryMisses + 1 },
            null => totals with { MemoryDestinations = totals.MemoryDestinations + 1 }
        });
        CaptureDiagnostic(animal, success switch { true => "MemoryHit", false => "MemoryMiss", null => "MemoryDestination" });
    }

    private void RecordThreatInterruption(Animal animal)
    {
        var activity = Actor(animal.Id).Execution.Current;
        if (activity is not { Status: ActivityStatus.Running }) return;
        var water = activity is DrinkActivity || animal.Behavior.Kind is AnimalBehavior.SeekWater or AnimalBehavior.SearchForWater;
        if (!water && !Eating(Actor(animal.Id).Execution) && activity is not GatherActivity &&
            animal.Behavior.Kind is not (AnimalBehavior.Forage or AnimalBehavior.Scavenge or AnimalBehavior.SearchForFood or AnimalBehavior.Gather or
                AnimalBehavior.GatherForStorage or AnimalBehavior.Withdraw or AnimalBehavior.ConsumeInventory)) return;
        UpdateSurvival(animal, totals => water
            ? totals with { WaterInterruptions = totals.WaterInterruptions + 1 }
            : totals with { FoodInterruptions = totals.FoodInterruptions + 1 });
        CaptureDiagnostic(animal, "ThreatInterruption", water ? "Water" : "Food");
    }
}
