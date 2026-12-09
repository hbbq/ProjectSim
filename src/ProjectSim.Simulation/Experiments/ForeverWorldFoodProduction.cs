using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public sealed record FoodProductionAdjustment(FoodType FoodType, int Sources,
    double PreviousIntervalSeconds, double PreviousVariationSeconds,
    double IntervalSeconds, double VariationSeconds);

public sealed record FoodProductionAdjustmentResult(EcosystemCheckpoint Checkpoint, FoodProductionAdjustment[] Food);

public static class ForeverWorldFoodProduction
{
    public static FoodProductionAdjustmentResult Reduce(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var adjustments = new[]
        {
            new FoodProductionAdjustment(FoodType.Apple, 16, 192, 32, 256, 43),
            new FoodProductionAdjustment(FoodType.Berry, 12, 184, 28, 245, 37)
        };
        foreach (var adjustment in adjustments)
        {
            var sources = checkpoint.Config.Sources.Where(source => source.FoodType == adjustment.FoodType).ToArray();
            if (sources.Length != adjustment.Sources || sources.Any(source =>
                source.ProductionIntervalSeconds != adjustment.PreviousIntervalSeconds ||
                source.ProductionVariationSeconds != adjustment.PreviousVariationSeconds))
                throw new InvalidDataException("Food production adjustment requires the expanded Forever World production settings.");
        }
        var config = checkpoint.Config with
        {
            Sources = checkpoint.Config.Sources.Select(source =>
            {
                var adjustment = adjustments.Single(value => value.FoodType == source.FoodType);
                return source with
                {
                    ProductionIntervalSeconds = adjustment.IntervalSeconds,
                    ProductionVariationSeconds = adjustment.VariationSeconds
                };
            }).ToArray()
        };
        config.Validate();
        // Existing deadlines retain their phase. New intervals apply after the next production attempt.
        return new(checkpoint with { Config = config }, adjustments);
    }
}
