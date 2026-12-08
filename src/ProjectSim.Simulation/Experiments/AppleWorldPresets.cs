using ProjectSim.AppleWorld;
namespace ProjectSim.Experiments;
public sealed record ExperimentPreset(string Name, AppleWorldConfig Config);
public static class AppleWorldPresets
{
    public static IReadOnlyList<ExperimentPreset> All { get; } = Array.AsReadOnly(new[]
    {
        new ExperimentPreset("Abundant", new()),
        new ExperimentPreset("Starvation", new() { TreeCount = 1, InitialApples = 0, ProductionIntervalTicks = 400, ProductionVariationTicks = 0, BasalEnergyPerSecond = 1 }),
        new ExperimentPreset("Clustered", new() { TreeDistribution = TreeDistribution.Clustered }),
        new ExperimentPreset("Ring", new() { TreeDistribution = TreeDistribution.Ring }),
        new ExperimentPreset("Costly travel", new() { AnimalSpeed = 0.5, MovementEnergyPerMeter = 4 }),
        new ExperimentPreset("Fast travel", new() { AnimalSpeed = 5, MovementEnergyPerMeter = 0.05 })
    });
}
