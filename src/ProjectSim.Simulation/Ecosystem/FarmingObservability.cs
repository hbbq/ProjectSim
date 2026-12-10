namespace ProjectSim.Ecosystem;

public sealed record FarmingTotals(long SeedsGathered = 0, long PlotsEstablished = 0, long CropsSown = 0,
    long CropsMatured = 0, long FoodHarvested = 0, long SeedsHarvested = 0, double WorkSeconds = 0,
    long FoodProduced = 0, long RootVegetablesConsumed = 0, long Deposited = 0, long Withdrawn = 0)
{
    internal FarmingTotals Plus(FarmingTotals change) => new(SeedsGathered + change.SeedsGathered,
        PlotsEstablished + change.PlotsEstablished, CropsSown + change.CropsSown, CropsMatured + change.CropsMatured,
        FoodHarvested + change.FoodHarvested, SeedsHarvested + change.SeedsHarvested, WorkSeconds + change.WorkSeconds,
        FoodProduced + change.FoodProduced, RootVegetablesConsumed + change.RootVegetablesConsumed,
        Deposited + change.Deposited, Withdrawn + change.Withdrawn);

    internal bool Valid => SeedsGathered >= 0 && PlotsEstablished >= 0 && CropsSown >= 0 && CropsMatured >= 0 &&
        FoodHarvested >= 0 && SeedsHarvested >= 0 && double.IsFinite(WorkSeconds) && WorkSeconds >= 0 &&
        FoodProduced >= 0 && RootVegetablesConsumed >= 0 && Deposited >= 0 && Withdrawn >= 0;
}

public sealed record FarmingMilestone(string Type, long Tick, double SimulatedSeconds, int IndividualId,
    string? DisplayName, int PlotId, int SettlementId);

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
            Require(milestone.Type is "FirstFarmPlotEstablished" or "FirstCropSown" or "FirstCultivatedCropHarvested" &&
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

    internal void RecordCropHarvested(Animal animal, FarmPlot plot, FoodType resource)
    {
        if (AgricultureTotals.FoodHarvested + AgricultureTotals.SeedsHarvested == 0)
            RecordAgricultureMilestone("FirstCultivatedCropHarvested", animal, plot);
        var food = resource == plot.Crop.FoodResource;
        RecordFarming(animal, new(FoodHarvested: food ? 1 : 0, SeedsHarvested: food ? 0 : 1));
        RecordIndividualGather(animal, resource);
        if (food) RecordGather();
    }

    private void RecordAgricultureMilestone(string type, Animal animal, FarmPlot plot)
    {
        agricultureEvents.Add(new(type, Clock.Tick, Clock.SimulatedSeconds, animal.Id, animal.DisplayName, plot.Id, plot.SettlementId));
        Log($"{type}: {animal.DisplayName ?? animal.Species.Name} ({animal.Id}), farm plot {plot.Id}.");
    }
}
