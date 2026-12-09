using ProjectSim.AppleWorld;
using ProjectSim.Mechanisms;
namespace ProjectSim.Experiments;
public sealed record ExperimentPreset(string Name,AppleWorldConfig Config);
public static class AppleWorldPresets
{
    public static IReadOnlyList<ExperimentPreset> All { get; } = Array.AsReadOnly(new[] {
        new ExperimentPreset("Abundant",new()),
        new ExperimentPreset("Starvation",new() { TreeCount=1,InitialApples=0,ProductionIntervalSeconds=400,ProductionVariationSeconds=0,BasalEnergyPerSecond=1 }),
        new ExperimentPreset("Competition",new() { Width=8,Height=8,TreeCount=1,InitialApples=1,AppleCapacity=2,ProductionIntervalSeconds=3,ProductionVariationSeconds=.5,AppleEnergy=12,BasalEnergyPerSecond=1,HungerThreshold=85 }),
        new ExperimentPreset("Async demonstration",new() { DecisionPolicy=DecisionTimingPolicy.Asynchronous,DemoDecisionDelaySeconds=2 }),
        new ExperimentPreset("Scheduled demonstration",new() { DecisionPolicy=DecisionTimingPolicy.Scheduled,DecisionLatencySeconds=1,DemoDecisionDelaySeconds=3 }),
        new ExperimentPreset("Synchronous demonstration",new() { DecisionPolicy=DecisionTimingPolicy.Synchronous,DemoDecisionDelaySeconds=2 })
    });
}
