using System.Collections.ObjectModel;
using ProjectSim.Ecosystem;

internal sealed record WorldMetricObservation(string Metric, IReadOnlyDictionary<string, string> Dimensions, decimal Value);

internal static class WorldMetrics
{
    private static readonly IReadOnlyDictionary<string, string> NoDimensions = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>());

    internal static WorldMetricObservation[] Sample(EcosystemSimulation world)
    {
        var statistics = world.Statistics;
        var animals = world.Animals;
        var animalsBySpecies = animals.ToLookup(animal => animal.Species.Name, StringComparer.Ordinal);
        var points = new List<WorldMetricObservation>();

        Add("population.living", statistics.LivingAnimals);
        Add("population.natural_births", statistics.Births);
        Add("population.spawned", statistics.Spawned);
        Add("population.deaths", statistics.Deaths);
        Add("population.deaths", statistics.StarvationDeaths, Dimension("cause", nameof(DeathCause.Starvation)));
        Add("population.deaths", statistics.OldAgeDeaths, Dimension("cause", nameof(DeathCause.OldAge)));
        Add("population.deaths", statistics.PredationDeaths, Dimension("cause", nameof(DeathCause.Predation)));
        Add("population.deaths", statistics.DehydrationDeaths, Dimension("cause", nameof(DeathCause.Dehydration)));
        Add("water.drinks_completed", statistics.CompletedDrinks);
        Add("hunting.attacks_succeeded", statistics.SuccessfulAttacks);
        Add("hunting.attacks_failed", statistics.FailedAttacks);
        Add("hunting.attacks_failed_probability", statistics.AttackProbabilityFailures);
        Add("hunting.attacks_failed_eligibility", statistics.AttackEligibilityFailures);
        Add("carcass.count", statistics.CarcassCount);
        if (animals.Count > 0)
        {
            Add("animal.average_satiety", (decimal)animals.Average(animal => animal.Satiety));
            Add("animal.average_age_seconds", (decimal)animals.Average(animal => animal.AgeSeconds));
        }

        foreach (var species in statistics.Species)
        {
            var dimensions = Dimension("species", species.Name);
            Add("population.living", species.Living, dimensions);
            Add("population.natural_births", species.Births, dimensions);
            Add("population.spawned", species.Spawned, dimensions);
            Add("population.deaths", species.Deaths, dimensions);
            if (species.Behavior is { } behavior)
            {
                Add("animal.behavior.resting", behavior.Resting, dimensions);
                Add("animal.behavior.wandering", behavior.Wandering, dimensions);
                Add("animal.behavior.socializing", behavior.Socializing, dimensions);
                Add("animal.behavior.foraging", behavior.Foraging, dimensions);
                Add("animal.activity.eating", behavior.Eating, dimensions);
                Add("animal.behavior.searching", behavior.Searching, dimensions);
                Add("animal.behavior.scavenging", behavior.Scavenging, dimensions);
                Add("animal.behavior.hunting", behavior.Hunting, dimensions);
                Add("animal.behavior.fleeing", behavior.Fleeing, dimensions);
                Add("animal.behavior.seeking_water", behavior.SeekingWater, dimensions);
                Add("animal.activity.drinking", behavior.Drinking, dimensions);
            }
            Add("animal.thirsty", species.Thirsty, dimensions);
            if (species.Living > 0)
            {
                Add("animal.average_satiety", (decimal)species.AverageSatiety, dimensions);
                Add("animal.average_hydration", (decimal)species.AverageHydration, dimensions);
                Add("animal.average_age_seconds", (decimal)animalsBySpecies[species.Name].Average(animal => animal.AgeSeconds), dimensions);
            }
        }

        foreach (var food in statistics.Food)
            Add("food.available", food.Available, Dimension("foodType", food.FoodType.ToString()));

        var sources = world.Sources.Concat(world.Carcasses).ToArray();
        Add("entity.count", animals.Count + sources.Length + world.WaterSources.Count + world.Spawners.Count);
        Add("entity.count", animals.Count, Dimension("entityType", nameof(Animal)));
        foreach (var kind in Enum.GetValues<FoodSourceKind>())
            Add("entity.count", sources.Count(source => source.Config.Kind == kind), Dimension("entityType", kind.ToString()));
        Add("entity.count", world.Spawners.Count, Dimension("entityType", nameof(Spawner)));
        Add("entity.count", world.WaterSources.Count, Dimension("entityType", nameof(WaterSource)));

        return points.ToArray();

        void Add(string metric, decimal value, IReadOnlyDictionary<string, string>? dimensions = null) =>
            points.Add(new(metric, dimensions ?? NoDimensions, value));
    }

    internal static IReadOnlyDictionary<string, int> LivingPopulations(EcosystemSimulation world)
    {
        var counts = world.Config.Species.ToDictionary(species => species.Name, _ => 0, StringComparer.Ordinal);
        foreach (var animal in world.Animals) counts[animal.Species.Name]++;
        return counts;
    }

    private static IReadOnlyDictionary<string, string> Dimension(string name, string value) =>
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string> { [name] = value });
}
