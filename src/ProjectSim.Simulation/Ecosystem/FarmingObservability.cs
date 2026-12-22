namespace ProjectSim.Ecosystem;

public sealed record FarmingTotals(long SeedsGathered = 0, long PlotsEstablished = 0, long CropsSown = 0,
    long CropsMatured = 0, long FoodHarvested = 0, long SeedsHarvested = 0, double WorkSeconds = 0,
    long FoodProduced = 0, long RootVegetablesConsumed = 0, long Deposited = 0, long Withdrawn = 0, long ExpandedCropsMatured = 0, long ExpandedFoodHarvested = 0)
{
    internal FarmingTotals Plus(FarmingTotals change) => new(SeedsGathered + change.SeedsGathered,
        PlotsEstablished + change.PlotsEstablished, CropsSown + change.CropsSown, CropsMatured + change.CropsMatured,
        FoodHarvested + change.FoodHarvested, SeedsHarvested + change.SeedsHarvested, WorkSeconds + change.WorkSeconds,
        FoodProduced + change.FoodProduced, RootVegetablesConsumed + change.RootVegetablesConsumed,
        Deposited + change.Deposited, Withdrawn + change.Withdrawn, ExpandedCropsMatured + change.ExpandedCropsMatured,
        ExpandedFoodHarvested + change.ExpandedFoodHarvested);

    internal bool Valid => SeedsGathered >= 0 && PlotsEstablished >= 0 && CropsSown >= 0 && CropsMatured >= 0 &&
        FoodHarvested >= 0 && SeedsHarvested >= 0 && double.IsFinite(WorkSeconds) && WorkSeconds >= 0 &&
        FoodProduced >= 0 && RootVegetablesConsumed >= 0 && Deposited >= 0 && Withdrawn >= 0 && ExpandedCropsMatured >= 0 && ExpandedFoodHarvested >= 0;
}

public sealed record FarmingMilestone(string Type, long Tick, double SimulatedSeconds, int IndividualId,
    string? DisplayName, int PlotId, int SettlementId, int? FoodYield = null);

public sealed partial class EcosystemSimulation
{
    private static readonly FarmingTotals noFarming = new();
    private readonly List<FarmingMilestone> agricultureEvents = [];
    public FarmingTotals AgricultureTotals { get; private set; } = noFarming;

    public FarmingMilestone[] DrainAgricultureEvents()
    {
        var result = agricultureEvents.ToArray();
        agricultureEvents.Clear();
        return result;
    }

    private void RestoreAgricultureObservability(ObservabilityCheckpoint saved)
    {
        AgricultureTotals = saved.Totals.Agriculture ?? noFarming;
        Require(AgricultureTotals.Valid, "Invalid agriculture measurement totals.");
        foreach (var milestone in saved.PendingAgricultureEvents ?? [])
        {
            Require(milestone.Type is "FirstFarmPlotEstablished" or "FirstCropSown" or "FirstCultivatedCropHarvested" or
                "FirstExpandedCropMatured" or "FirstExpandedCropHarvested" &&
                milestone.Tick >= 0 && milestone.Tick <= Clock.Tick && InPast(milestone.SimulatedSeconds) &&
                ValidTargetId(milestone.IndividualId) && FindFarmPlot(milestone.PlotId)?.SettlementId == milestone.SettlementId,
                "Invalid agriculture milestone.");
            agricultureEvents.Add(milestone);
        }
    }

    internal void RecordFarming(Animal? animal, FarmingTotals change)
    {
        AgricultureTotals = AgricultureTotals.Plus(change);
        if (animal is not null && individuals.TryGetValue(animal.Id, out var individual))
            individuals[animal.Id] = individual with { Lifetime = individual.Lifetime with
                { Agriculture = (individual.Lifetime.Agriculture ?? noFarming).Plus(change) } };
    }

    internal void RecordFarmingWork(Animal animal, double seconds) => RecordFarming(animal, new(WorkSeconds: Math.Max(0, seconds)));

    private void RecordFarmEstablished(Animal animal, FarmPlot plot)
    {
        if (AgricultureTotals.PlotsEstablished == 0) RecordAgricultureMilestone("FirstFarmPlotEstablished", animal, plot);
        RecordFarming(animal, new(PlotsEstablished: 1));
    }

    internal void RecordCropSown(Animal animal, FarmPlot plot)
    {
        if (AgricultureTotals.CropsSown == 0) RecordAgricultureMilestone("FirstCropSown", animal, plot);
        RecordFarming(animal, new(CropsSown: 1));
    }

    private void RecordCropMatured(FarmPlot plot)
    {
        var yield = plot.FoodYieldAtSowing!.Value;
        var expanded = yield >= AgriculturalExpansion.ExpandedYield;
        var sowerId = plot.SownById!.Value;
        if (expanded && AgricultureTotals.ExpandedCropsMatured == 0)
            RecordAgricultureMilestone("FirstExpandedCropMatured", sowerId,
                individuals.GetValueOrDefault(sowerId)?.DisplayName, plot, yield);
        RecordFarming(animalById.GetValueOrDefault(sowerId),
            new(CropsMatured: 1, FoodProduced: yield, ExpandedCropsMatured: expanded ? 1 : 0));
    }

    internal void RecordCropHarvested(Animal animal, FarmPlot plot, FoodType resource, int yield)
    {
        if (AgricultureTotals.FoodHarvested + AgricultureTotals.SeedsHarvested == 0)
            RecordAgricultureMilestone("FirstCultivatedCropHarvested", animal, plot);
        var food = resource == plot.Crop.FoodResource;
        var expanded = food && yield >= AgriculturalExpansion.ExpandedYield;
        if (expanded && AgricultureTotals.ExpandedFoodHarvested == 0)
            RecordAgricultureMilestone("FirstExpandedCropHarvested", animal.Id, animal.DisplayName, plot, yield);
        RecordFarming(animal, new(FoodHarvested: food ? 1 : 0, SeedsHarvested: food ? 0 : 1,
            ExpandedFoodHarvested: expanded ? 1 : 0));
        RecordIndividualGather(animal, resource);
        if (food) RecordGather();
    }

    private void RecordAgricultureMilestone(string type, Animal animal, FarmPlot plot) =>
        RecordAgricultureMilestone(type, animal.Id, animal.DisplayName, plot);

    private void RecordAgricultureMilestone(string type, int individualId, string? displayName, FarmPlot plot, int? yield = null)
    {
        agricultureEvents.Add(new(type, Clock.Tick, Clock.SimulatedSeconds, individualId, displayName, plot.Id, plot.SettlementId, yield));
        Log($"{type}: {displayName} ({individualId}), farm plot {plot.Id}.");
    }
}
