namespace ProjectSim.Ecosystem;

public sealed record WaterUseTotal(long Drinks, double HydrationReceived);

public sealed record BuilderObservabilityTotals(long WoodGathered = 0, long StoneGathered = 0,
    long MaterialsDeposited = 0, long MaterialsWithdrawn = 0, long ToolsCrafted = 0,
    long ProjectsInitiated = 0, double ConstructionWorkSeconds = 0, long BuildingsCompleted = 0,
    double ShelterOccupiedSeconds = 0, double ShelterRestingSeconds = 0, long WellsInitiated = 0, long WellsCompleted = 0,
    long WellDrinks = 0, Dictionary<int, WaterUseTotal>? WaterBySource = null);

public sealed record BuilderMilestone(string Type, long Tick, double SimulatedSeconds, int IndividualId,
    string? DisplayName, int? ProjectId = null, int? BuildingId = null, int? SettlementId = null);

public sealed partial class EcosystemSimulation
{
    private BuilderObservabilityTotals builderTotals = new();
    private readonly List<BuilderMilestone> builderEvents = [];
    public BuilderObservabilityTotals BuilderTotals => builderTotals with
    {
        WaterBySource = builderTotals.WaterBySource is { } uses ? new(uses) : null
    };

    public BuilderMilestone[] DrainBuilderEvents()
    {
        var result = builderEvents.ToArray();
        builderEvents.Clear();
        return result;
    }

    private void RestoreBuilderObservability(ObservabilityCheckpoint saved)
    {
        var totals = saved.Totals.Builders ?? new();
        builderTotals = totals with { WaterBySource = totals.WaterBySource is { } uses ? new(uses) : null };
        Require(builderTotals.WoodGathered >= 0 && builderTotals.StoneGathered >= 0 &&
            builderTotals.MaterialsDeposited >= 0 && builderTotals.MaterialsWithdrawn >= 0 &&
            builderTotals.ToolsCrafted >= 0 && builderTotals.ProjectsInitiated >= 0 && builderTotals.BuildingsCompleted >= 0 &&
            builderTotals.WellsInitiated >= builderTotals.WellsCompleted && builderTotals.WellsCompleted >= 0 && builderTotals.WellDrinks >= 0 &&
            ValidWaterUses(builderTotals.WaterBySource) &&
            Nonnegative(builderTotals.ConstructionWorkSeconds) && Nonnegative(builderTotals.ShelterOccupiedSeconds) &&
            Nonnegative(builderTotals.ShelterRestingSeconds) && builderTotals.ShelterRestingSeconds <= builderTotals.ShelterOccupiedSeconds + 1e-8,
            "Invalid builder measurement totals.");
        foreach (var milestone in saved.PendingBuilderEvents ?? [])
        {
            Require(milestone.Type is "FirstToolCrafted" or "FirstConstructionProjectInitiated" or "FirstBuildingCompleted" or
                "FirstWellConstructionStarted" or "FirstWellCompleted" or "FirstWellDrink" &&
                milestone.Tick >= 0 && milestone.Tick <= Clock.Tick && InPast(milestone.SimulatedSeconds) &&
                ValidTargetId(milestone.IndividualId), "Invalid builder milestone.");
            builderEvents.Add(milestone);
        }
    }

    internal void RecordMaterialGather(Animal animal, FoodType resource)
    {
        RecordIndividualGather(animal, resource);
        if (resource == FoodType.RootVegetableSeed)
        {
            RecordFarming(animal, new(SeedsGathered: 1));
            return;
        }
        builderTotals = builderTotals with
        {
            WoodGathered = builderTotals.WoodGathered + (resource == FoodType.Wood ? 1 : 0),
            StoneGathered = builderTotals.StoneGathered + (resource == FoodType.Stone ? 1 : 0)
        };
    }

    private void RecordMaterialStorageTransfer(bool deposit, int quantity) => builderTotals = builderTotals with
    {
        MaterialsDeposited = builderTotals.MaterialsDeposited + (deposit ? quantity : 0),
        MaterialsWithdrawn = builderTotals.MaterialsWithdrawn + (deposit ? 0 : quantity)
    };

    internal void RecordToolCrafted(Animal animal)
    {
        if (builderTotals.ToolsCrafted == 0) RecordBuilderMilestone("FirstToolCrafted", animal);
        builderTotals = builderTotals with { ToolsCrafted = builderTotals.ToolsCrafted + 1 };
        if (individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
                { ToolsCrafted = individual.Lifetime.ToolsCrafted + 1 } };
    }

    internal void RecordConstructionStarted(Animal animal, ConstructionProject project)
    {
        if (builderTotals.ProjectsInitiated == 0)
            RecordBuilderMilestone("FirstConstructionProjectInitiated", animal, project.Id, settlementId: project.SettlementId);
        var well = project.Result == BuildingKind.Well;
        if (well && builderTotals.WellsInitiated == 0)
            RecordBuilderMilestone("FirstWellConstructionStarted", animal, project.Id, settlementId: project.SettlementId);
        builderTotals = builderTotals with
        {
            ProjectsInitiated = builderTotals.ProjectsInitiated + 1,
            WellsInitiated = builderTotals.WellsInitiated + (well ? 1 : 0)
        };
        if (well && individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
                { WellsInitiated = individual.Lifetime.WellsInitiated + 1 } };
    }

    internal void RecordConstructionWork(Animal animal, double seconds)
    {
        builderTotals = builderTotals with { ConstructionWorkSeconds = builderTotals.ConstructionWorkSeconds + seconds };
        if (individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
                { ConstructionWorkSeconds = individual.Lifetime.ConstructionWorkSeconds + seconds } };
    }

    internal void RecordBuildingCompleted(Animal animal, ConstructionProject project, int buildingId)
    {
        if (builderTotals.BuildingsCompleted == 0)
            RecordBuilderMilestone("FirstBuildingCompleted", animal, project.Id, buildingId, project.SettlementId);
        var well = project.Result == BuildingKind.Well;
        if (well && builderTotals.WellsCompleted == 0)
            RecordBuilderMilestone("FirstWellCompleted", animal, project.Id, buildingId, project.SettlementId);
        builderTotals = builderTotals with
        {
            BuildingsCompleted = builderTotals.BuildingsCompleted + 1,
            WellsCompleted = builderTotals.WellsCompleted + (well ? 1 : 0)
        };
        if (individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
                { BuildingsCompleted = individual.Lifetime.BuildingsCompleted + 1,
                    WellsCompleted = individual.Lifetime.WellsCompleted + (well ? 1 : 0) } };
    }

    private bool ValidWaterUses(Dictionary<int, WaterUseTotal>? uses) => uses is null ||
        uses.All(pair => FindWater(pair.Key) is not null &&
            pair.Value is { Drinks: > 0 } && Nonnegative(pair.Value.HydrationReceived));

    internal void RecordWaterSourceDrink(Animal animal, WaterSource source, double hydration)
    {
        if (source.SettlementId is int homeId && builderTotals.WellDrinks == 0)
            RecordBuilderMilestone("FirstWellDrink", animal, buildingId: source.Id, settlementId: homeId);
        var worldUses = builderTotals.WaterBySource ?? new();
        AddWaterUse(worldUses);
        builderTotals = builderTotals with
        {
            WaterBySource = worldUses,
            WellDrinks = builderTotals.WellDrinks + (source.SettlementId.HasValue ? 1 : 0)
        };
        if (individuals.TryGetValue(animal.Id, out var individual))
        {
            var individualUses = individual.Lifetime.WaterBySource ?? new();
            AddWaterUse(individualUses);
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with { WaterBySource = individualUses } };
        }

        void AddWaterUse(Dictionary<int, WaterUseTotal> uses)
        {
            var previous = uses.GetValueOrDefault(source.Id);
            uses[source.Id] = new((previous?.Drinks ?? 0) + 1, (previous?.HydrationReceived ?? 0) + hydration);
        }
    }

    internal void RecordShelterInterval(Animal animal, double seconds, bool resting)
    {
        var rest = resting ? seconds : 0;
        builderTotals = builderTotals with
        {
            ShelterOccupiedSeconds = builderTotals.ShelterOccupiedSeconds + seconds,
            ShelterRestingSeconds = builderTotals.ShelterRestingSeconds + rest
        };
        if (individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
            {
                ShelterOccupiedSeconds = individual.Lifetime.ShelterOccupiedSeconds + seconds,
                ShelterRestingSeconds = individual.Lifetime.ShelterRestingSeconds + rest
            } };
    }

    private void RecordBuilderMilestone(string type, Animal animal, int? projectId = null, int? buildingId = null, int? settlementId = null)
    {
        builderEvents.Add(new(type, Clock.Tick, Clock.SimulatedSeconds, animal.Id, animal.DisplayName, projectId, buildingId, settlementId));
        Log($"{type}: {animal.DisplayName ?? animal.Species.Name} ({animal.Id}), project {projectId}, building {buildingId}.");
    }
}
