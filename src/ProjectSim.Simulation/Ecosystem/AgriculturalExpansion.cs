using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public static class AgriculturalExpansion
{
    public const int ExpandedYield = 48;

    public static AgricultureConfig Expand(AgricultureConfig farming) => farming with
    {
        MinimumPlots = 2,
        PlacementRadiusMultiplier = 1.75,
        Crop = farming.Crop with { FoodYield = ExpandedYield }
    };

    public static EcosystemCheckpoint Introduce(EcosystemCheckpoint saved)
    {
        if (saved.Config.Agriculture is not { } farming || saved.Agriculture is not { } plots)
            throw new InvalidDataException("Agricultural expansion requires the existing farm configuration and plot state.");

        return saved with
        {
            Config = saved.Config with
            {
                Agriculture = Expand(farming),
                Wells = new()
            },
            Animals = saved.Animals.Select(PreservePendingSowing).ToArray(),
            Agriculture = plots.Select(plot => plot.State == PlotState.Prepared ? plot : plot with
            {
                FoodYieldAtSowing = plot.FoodYieldAtSowing ?? farming.Crop.FoodYield
            }).ToArray()
        };

        AnimalCheckpoint PreservePendingSowing(AnimalCheckpoint animal)
        {
            var plan = animal.Actor.Plan;
            if (plan.Current is not
                { Request: SowCropCheckpoint, Status: ActivityStatus.Running, HoldsResourceReservation: true } sowing)
                return animal;
            return animal with
            {
                Actor = animal.Actor with
                {
                    Plan = plan with
                    {
                        Current = sowing with { CommittedCropYield = sowing.CommittedCropYield ?? farming.Crop.FoodYield }
                    }
                }
            };
        }
    }
}
