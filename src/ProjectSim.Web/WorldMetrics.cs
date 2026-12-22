using System.Collections.ObjectModel;
using System.Globalization;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;

internal sealed record WorldMetricObservation(string Metric, IReadOnlyDictionary<string, string> Dimensions, decimal Value);

internal static class WorldMetrics
{
    private static readonly IReadOnlyDictionary<string, string> NoDimensions = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>());

    internal static object Definition(EcosystemSimulation world) => new
    {
        metricDefinitionVersion = 5,
        instrumentedSince = world.ObservabilityTotals.InstrumentedSinceSeconds,
        world.Config.Diagnostics,
        world.Config.DayNight,
        agriculture = world.ObserveAgriculture()?.Settings,
        elapsed = "Individual-seconds accumulated during execution, separated by simulated daylight phase.",
        counters = "Cumulative instrumented events or quantities. Hydration is the effective gain from completed drinks.",
        sampled = "Population, resource availability and physiological averages are instantaneous observations."
    };

    internal static WorldMetricObservation[] Sample(EcosystemSimulation world)
    {
        var statistics = world.Statistics;
        var animals = world.Animals;
        var animalsBySpecies = animals.ToLookup(animal => animal.Species.Name, StringComparer.Ordinal);
        var points = new List<WorldMetricObservation>();
        var containers = world.ObserveContainers();
        var humans = world.ObserveLiving().Animals.Where(animal => animal.Human is not null).ToArray();
        var humanSpecies = statistics.Species.Where(species => world.Config.Species.Single(s => s.Name == species.Name).Human is not null).ToArray();
        Add("human.population.living", humans.Length);
        foreach (var settlement in world.ObserveSettlements())
        {
            var inhabitants = humans.Where(human => human.HomeSettlementId == settlement.Id).ToArray();
            var dimensions = Dimension("settlementId", settlement.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Add("settlement.population.human", inhabitants.Length, dimensions);
            Add("settlement.humans.at_home", inhabitants.Count(human => human.IsAtHome), dimensions);
            Add("settlement.humans.away", inhabitants.Count(human => !human.IsAtHome), dimensions);
            Add("settlement.humans.returning_home", inhabitants.Count(human => human.Behavior == AnimalBehavior.ReturnHome), dimensions);
        }
        Add("human.population.natural_births", humanSpecies.Sum(species => species.Births));
        Add("human.population.deaths", humanSpecies.Sum(species => species.Deaths));
        Add("human.population.spawned", humanSpecies.Sum(species => species.Spawned));
        Add("human.food.carried", statistics.Humans?.CarriedFood ?? 0);
        Add("storage.food.held", containers.Where(container => container.Kind == InventoryContainerKind.Storage).Sum(container => container.Inventory.Quantities.Where(pair => pair.Key.IsFood()).Sum(pair => pair.Value)));
        Add("dropped_resources.food.held", containers.Where(container => container.Kind == InventoryContainerKind.DroppedResources).Sum(container => container.Inventory.Quantities.Where(pair => pair.Key.IsFood()).Sum(pair => pair.Value)));
        Add("resources.gathered", world.ResourceTotals.Gathered);
        Add("resources.consumed", world.ResourceTotals.Consumed);
        Add("resources.deposited", world.ResourceTotals.Deposited);
        Add("resources.withdrawn", world.ResourceTotals.Withdrawn);
        foreach (var activity in new[] { "Gather", "ConsumeFromInventory", "Deposit", "Withdraw", "GatherMaterial", "Craft", "Build", "RestInShelter", "SowCrop", "HarvestCrop" })
            Add("human.activity.count", humans.Count(animal => animal.CurrentActivity is { Status: "Running" } current && current.Name == activity), Dimension("activity", activity));
        foreach (var behavior in humans.GroupBy(animal => animal.Behavior))
            Add("human.behavior.count", behavior.Count(), Dimension("behavior", behavior.Key.ToString()));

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
                var living = animalsBySpecies[species.Name];
                var introduced = living.Where(a => a.Origin == AnimalOrigin.Spawned).ToArray();
                if (introduced.Length > 0)
                    Add("spawned.average_age_seconds", (decimal)introduced.Average(a => a.AgeSeconds), dimensions);
                Add("endurance.average", (decimal)living.Average(a => a.Endurance), dimensions);
                Add("animal.average_satiety", (decimal)species.AverageSatiety, dimensions);
                Add("animal.average_hydration", (decimal)species.AverageHydration, dimensions);
                Add("animal.average_age_seconds", (decimal)animalsBySpecies[species.Name].Average(animal => animal.AgeSeconds), dimensions);
            }
        }

        foreach (var food in statistics.Food.Where(food => food.FoodType.IsFood()))
            Add("food.available", food.Available, Dimension("foodType", food.FoodType.ToString()));

        var sources = world.Sources.Concat(world.Carcasses).ToArray();
        var construction = world.ObserveBuilders();
        var agriculture = world.ObserveAgriculture();
        var plots = agriculture?.Plots;
        Add("agriculture.plots", plots?.Count ?? 0);
        Add("agriculture.target_plots", agriculture?.Settlements.Sum(s => s.TargetPlots) ?? 0);
        var burrows = world.ObserveBurrows();
        Add("burrow.attempts", burrows.Sum(b => b.Totals.Attempts));
        Add("burrow.entries", burrows.Sum(b => b.Totals.Entries));
        Add("burrow.exits", burrows.Sum(b => b.Totals.Exits));
        Add("burrow.occupied_seconds", (decimal)burrows.Sum(b => b.Totals.OccupiedSeconds));
        Add("burrow.occupants", burrows.Sum(b => b.OccupantIds?.Count ?? 0));
        Add("entity.count", burrows.Count, Dimension("entityType", "Burrow"));
        foreach (var state in Enum.GetValues<PlotState>())
            Add("agriculture.plots", plots?.Count(plot => plot.State == state) ?? 0, Dimension("state", state.ToString()));
        Add("agriculture.food.harvestable", plots?.Sum(plot => plot.RemainingFood) ?? 0);
        Add("agriculture.seeds.harvestable", plots?.Sum(plot => plot.RemainingSeeds) ?? 0);
        Add("construction.projects_active", construction.Projects.Count);
        Add("shelter.count", construction.Shelters.Count);
        Add("shelter.capacity", construction.Shelters.Sum(shelter => shelter.Capacity));
        Add("shelter.occupants", construction.Shelters.Sum(shelter => shelter.OccupantIds.Count));
        foreach (var resource in new[] { FoodType.Wood, FoodType.Stone })
            Add("materials.available", construction.Sources.Where(source => source.Resource == resource).Sum(source => source.Available),
                Dimension("resourceType", resource.ToString()));
        Add("entity.count", animals.Count + sources.Length + burrows.Count + world.WaterSources.Count + world.Spawners.Count + containers.Count + world.ObserveSettlements().Count +
            construction.Sources.Count + construction.Projects.Count + construction.Shelters.Count + (plots?.Count ?? 0));
        Add("entity.count", animals.Count, Dimension("entityType", nameof(Animal)));
        foreach (var kind in Enum.GetValues<FoodSourceKind>())
            Add("entity.count", sources.Count(source => source.Config.Kind == kind), Dimension("entityType", kind.ToString()));
        Add("entity.count", construction.Sources.Count, Dimension("entityType", "MaterialSource"));
        Add("entity.count", construction.Projects.Count, Dimension("entityType", "ConstructionProject"));
        Add("entity.count", construction.Shelters.Count, Dimension("entityType", "Shelter"));
        Add("entity.count", plots?.Count ?? 0, Dimension("entityType", "FarmPlot"));
        Add("entity.count", world.ObserveSettlements().Count, Dimension("entityType", "Settlement"));
        Add("entity.count", world.Spawners.Count, Dimension("entityType", nameof(Spawner)));
        Add("entity.count", world.WaterSources.Count, Dimension("entityType", nameof(WaterSource)));
        foreach (var kind in Enum.GetValues<InventoryContainerKind>())
            Add("entity.count", containers.Count(container => container.Kind == kind), Dimension("entityType", kind.ToString()));

        var builders = world.BuilderTotals;
        Add("well.count", world.WaterSources.Count(source => source.SettlementId.HasValue));
        Add("well.started", builders.WellsInitiated);
        Add("well.completed", builders.WellsCompleted);
        Add("water.well_drinks", builders.WellDrinks);
        Add("water.natural_drinks", statistics.CompletedDrinks - builders.WellDrinks);
        foreach (var source in world.WaterSources)
        {
            var dimension = Dimension("sourceId", source.Id.ToString(CultureInfo.InvariantCulture));
            var usage = builders.WaterBySource?.GetValueOrDefault(source.Id);
            Add("water.source_drinks", usage?.Drinks ?? 0, dimension);
            Add("water.source_hydration", (decimal)(usage?.HydrationReceived ?? 0), dimension);
        }
        Add("materials.gathered", builders.WoodGathered, Dimension("resourceType", "Wood"));
        Add("materials.gathered", builders.StoneGathered, Dimension("resourceType", "Stone"));
        Add("materials.deposited", builders.MaterialsDeposited);
        Add("materials.withdrawn", builders.MaterialsWithdrawn);
        Add("tools.crafted", builders.ToolsCrafted);
        Add("construction.projects_initiated", builders.ProjectsInitiated);
        Add("construction.work_seconds", (decimal)builders.ConstructionWorkSeconds);
        Add("buildings.completed", builders.BuildingsCompleted);
        Add("shelter.occupied_seconds", (decimal)builders.ShelterOccupiedSeconds);
        Add("shelter.resting_seconds", (decimal)builders.ShelterRestingSeconds);
        var farming = world.AgricultureTotals;
        Add("agriculture.seeds_gathered", farming.SeedsGathered);
        Add("agriculture.plots_established", farming.PlotsEstablished);
        Add("agriculture.crops_sown", farming.CropsSown);
        Add("agriculture.crops_matured", farming.CropsMatured);
        Add("agriculture.food_harvested", farming.FoodHarvested);
        Add("agriculture.seeds_harvested", farming.SeedsHarvested);
        Add("agriculture.work_seconds", (decimal)farming.WorkSeconds);
        Add("agriculture.food_produced", farming.FoodProduced);
        Add("agriculture.expanded_crops_matured", farming.ExpandedCropsMatured);
        Add("agriculture.expanded_food_harvested", farming.ExpandedFoodHarvested);
        Add("agriculture.root_vegetables_consumed", farming.RootVegetablesConsumed);
        Add("agriculture.resources_deposited", farming.Deposited);
        Add("agriculture.resources_withdrawn", farming.Withdrawn);
        Add("agriculture.wild_seeds.available", construction.Sources.Where(source => source.Resource == FoodType.RootVegetableSeed).Sum(source => source.Available));
        foreach (var resource in new[] { FoodType.Wood, FoodType.Stone, FoodType.StoneAxe, FoodType.RootVegetable, FoodType.RootVegetableSeed })
        {
            var dimensions = Dimension("resourceType", resource.ToString());
            Add("human.resources.carried", humans.Sum(human => human.Inventory?.Quantities.GetValueOrDefault(resource) ?? 0), dimensions);
            Add("storage.resources.held", containers.Where(container => container.Kind == InventoryContainerKind.Storage)
                .Sum(container => container.Inventory.Quantities.GetValueOrDefault(resource)), dimensions);
            Add("dropped_resources.held", containers.Where(container => container.Kind == InventoryContainerKind.DroppedResources)
                .Sum(container => container.Inventory.Quantities.GetValueOrDefault(resource)), dimensions);
        }
        AddObservability(world, points);
        return points.ToArray();

        void Add(string metric, decimal value, IReadOnlyDictionary<string, string>? dimensions = null) =>
            points.Add(new(metric, dimensions ?? NoDimensions, value));
    }

    private static void AddObservability(EcosystemSimulation world, List<WorldMetricObservation> points)
    {
        var observed = world.ObservabilityTotals;
        var speciesPhases = observed.Species.ToDictionary(row => (row.Species, row.Phase));
        var phases = Enum.GetValues<DaylightPhase>();
        var causes = Enum.GetValues<DeathCause>();
        var foodTypes = Enum.GetValues<FoodType>();
        Add("world.daylight_phase", 1, ("daylightPhase", world.WorldTime.Phase.ToString()));

        var survival = observed.Species.Select(row => row.Survival).ToArray();
        Add("memory.destinations", survival.Sum(s => s.MemoryDestinations));
        Add("memory.successes", survival.Sum(s => s.MemorySuccesses));
        Add("memory.misses", survival.Sum(s => s.MemoryMisses));
        Add("agriculture.seeds_withdrawn", observed.Transfers.Where(t => t.FoodType == FoodType.RootVegetableSeed).Sum(t => t.Withdrawn));
        foreach (var resource in foodTypes)
            Add("dropped_resources.recovered", survival.Sum(s => s.Recovered.GetValueOrDefault(resource)), ("resourceType", resource.ToString()));

        foreach (var species in world.Config.Species)
        {
            var rows = observed.Species.Where(row => row.Species == species.Name).ToArray();
            var dimension = ("species", species.Name);
            foreach (var intention in Enum.GetNames<AnimalBehavior>())
                Add("animal.intention_seconds", (decimal)rows.Sum(row => row.IntentionSeconds.GetValueOrDefault(intention)),
                    dimension, ("intention", intention));
            Add("threat.aware_seconds", (decimal)rows.Sum(row => row.Survival.AwareSeconds), dimension);
            Add("threat.avoidance_seconds", (decimal)rows.Sum(row => row.Survival.AvoidanceSeconds), dimension);
            Add("threat.critical_seconds", (decimal)rows.Sum(row => row.Survival.CriticalSeconds), dimension);
            Add("threat.critical_flee_seconds", (decimal)rows.Sum(row => row.Survival.CriticalFleeSeconds), dimension);
            Add("threat.food_interruptions", rows.Sum(row => row.Survival.FoodInterruptions), dimension);
            Add("threat.water_interruptions", rows.Sum(row => row.Survival.WaterInterruptions), dimension);
            Add("endurance.observed_seconds", (decimal)rows.Sum(row => row.Endurance.ObservedSeconds), dimension);
            Add("endurance.reserve_seconds", (decimal)rows.Sum(row => row.Endurance.ReserveUnitSeconds), dimension);
            Add("endurance.exhausted_seconds", (decimal)rows.Sum(row => row.Endurance.ExhaustedSeconds), dimension);
            Add("endurance.sprint_seconds", (decimal)rows.Sum(row => row.Endurance.SprintSeconds), dimension);
            Add("endurance.recovery_seconds", (decimal)rows.Sum(row => row.Endurance.RecoverySeconds), dimension);
            Add("spawned.deaths", rows.Sum(row => row.SpawnedDeaths), dimension);
            Add("spawned.survival_seconds", (decimal)rows.Sum(row => row.SpawnedSurvivalSeconds), dimension);
            Add("spawner.predator_deferrals", world.Spawners.Where(s => s.Config.Species == species.Name).Sum(s => s.PredatorDeferrals), dimension);
            Add("spawner.cooldown_restrictions", world.Spawners.Where(s => s.Config.Species == species.Name).Sum(s => s.CooldownRestrictions), dimension);

            foreach (var cause in causes)
                Add("population.deaths", observed.Species.Where(row => row.Species == species.Name)
                    .Sum(row => row.Deaths.GetValueOrDefault(cause)), ("species", species.Name), ("cause", cause.ToString()));

            foreach (var phase in phases)
            {
                var totals = speciesPhases.GetValueOrDefault((species.Name, phase));
                var dimensions = Dimensions(("species", species.Name), ("daylightPhase", phase.ToString()));
                points.Add(new("animal.observed_seconds", dimensions, (decimal)(totals?.ObservedSeconds ?? 0)));
                points.Add(new("animal.hungry_seconds", dimensions, (decimal)(totals?.HungrySeconds ?? 0)));
                points.Add(new("animal.thirsty_seconds", dimensions, (decimal)(totals?.ThirstySeconds ?? 0)));
                points.Add(new("animal.critical_satiety_seconds", dimensions, (decimal)(totals?.CriticalSatietySeconds ?? 0)));
                points.Add(new("animal.critical_hydration_seconds", dimensions, (decimal)(totals?.CriticalHydrationSeconds ?? 0)));
                points.Add(new("population.natural_births", dimensions, totals?.NaturalBirths ?? 0));
                points.Add(new("population.spawned", dimensions, totals?.ArtificialSpawns ?? 0));
                points.Add(new("population.deaths", dimensions, totals?.Deaths.Values.Sum() ?? 0));
                points.Add(new("water.drinks_completed", dimensions, totals?.CompletedDrinks ?? 0));
                points.Add(new("water.hydration_received", dimensions, (decimal)(totals?.HydrationReceived ?? 0)));
                foreach (var foodType in species.CompatibleFoodTypes)
                    Add("food.consumed", totals?.FoodConsumed.GetValueOrDefault(foodType) ?? 0,
                        ("species", species.Name), ("daylightPhase", phase.ToString()), ("foodType", foodType.ToString()));
                foreach (var cause in causes)
                    Add("population.deaths", totals?.Deaths.GetValueOrDefault(cause) ?? 0,
                        ("species", species.Name), ("daylightPhase", phase.ToString()), ("cause", cause.ToString()));
                if (species.Predator is null && totals?.HuntingOutcomes.Count is not > 0) continue;
                points.Add(new("hunting.attacks_succeeded", dimensions, totals?.HuntingOutcomes.GetValueOrDefault("Successful") ?? 0));
                points.Add(new("hunting.attacks_failed_probability", dimensions, totals?.HuntingOutcomes.GetValueOrDefault("Missed") ?? 0));
                foreach (var reason in Enum.GetNames<AttackRejectionReason>())
                    Add("hunting.attacks_rejected", totals?.HuntingOutcomes.GetValueOrDefault("Rejected." + reason) ?? 0,
                        ("species", species.Name), ("daylightPhase", phase.ToString()), ("reason", reason));
            }
        }

        foreach (var storage in world.ObserveContainers().Where(container => container.Kind == InventoryContainerKind.Storage))
        {
            var storageId = storage.Id.ToString(CultureInfo.InvariantCulture);
            foreach (var phase in phases)
            foreach (var food in foodTypes)
            {
                var matching = observed.Transfers.Where(row => row.StorageEntityId == storage.Id && row.FoodType == food &&
                    row.Phase == phase).ToArray();
                AddTransfer("Deposit", matching.Sum(row => row.Deposited));
                AddTransfer("Withdraw", matching.Sum(row => row.Withdrawn));
                void AddTransfer(string direction, long quantity) => Add("storage.transferred", quantity,
                    ("storageId", storageId), ("daylightPhase", phase.ToString()),
                    ("direction", direction), ("foodType", food.ToString()));
            }
        }

        void Add(string metric, decimal value, params (string Name, string Value)[] dimensions) =>
            points.Add(new(metric, Dimensions(dimensions), value));
    }

    private static IReadOnlyDictionary<string, string> Dimensions(params (string Name, string Value)[] dimensions) =>
        dimensions.ToDictionary(pair => pair.Name, pair => pair.Value, StringComparer.Ordinal);

    internal static IReadOnlyDictionary<string, int> LivingPopulations(EcosystemSimulation world)
    {
        var counts = world.Config.Species.ToDictionary(species => species.Name, _ => 0, StringComparer.Ordinal);
        foreach (var animal in world.Animals) counts[animal.Species.Name]++;
        return counts;
    }

    private static IReadOnlyDictionary<string, string> Dimension(string name, string value) =>
        new ReadOnlyDictionary<string, string>(new Dictionary<string, string> { [name] = value });
}
