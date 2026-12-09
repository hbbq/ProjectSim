using System.Text.Json.Serialization;
using ProjectSim.Mechanisms;
namespace ProjectSim.AppleWorld;

[JsonConverter(typeof(JsonStringEnumConverter<TreeDistribution>))]
public enum TreeDistribution { Uniform, Clustered, Ring }
public sealed record AppleWorldConfig
{
    public int Seed { get; init; } = 42;
    public double Width { get; init; } = 40;
    public double Height { get; init; } = 30;
    public double TickSeconds { get; init; } = 0.1;
    public int TreeCount { get; init; } = 10;
    public int AnimalCount { get; init; } = 3;
    public int InitialApples { get; init; } = 3;
    public int AppleCapacity { get; init; } = 8;
    public double ProductionIntervalSeconds { get; init; } = 12;
    public double ProductionVariationSeconds { get; init; } = 3;
    public double AppleEnergy { get; init; } = 25;
    public double AnimalSpeed { get; init; } = 2;
    public double InitialSatiety { get; init; } = 70;
    public double MaxSatiety { get; init; } = 100;
    public double HungerThreshold { get; init; } = 75;
    public double BasalEnergyPerSecond { get; init; } = 0.5;
    public double MovementEnergyPerMeter { get; init; } = 0.2;
    public double InteractionRange { get; init; } = 1;
    public double EatingDurationSeconds { get; init; } = 2;
    public double RestDurationSeconds { get; init; } = 5;
    public double WaitDurationSeconds { get; init; } = 1;
    public double DecisionIntervalSeconds { get; init; } = 2;
    public double DecisionLatencySeconds { get; init; } = 1;
    public DecisionTimingPolicy DecisionPolicy { get; init; } = DecisionTimingPolicy.Synchronous;
    public double DemoDecisionDelaySeconds { get; init; }
    public double DecisionTimeoutWallSeconds { get; init; } = 30;
    public TreeDistribution TreeDistribution { get; init; } = TreeDistribution.Uniform;
    [JsonIgnore] public DecisionSettings DecisionSettings => new(DecisionPolicy, DecisionIntervalSeconds, DecisionLatencySeconds, DecisionTimeoutWallSeconds);
    public AppleWorldConfig Validate()
    {
        static void Check(bool condition, string message) { if (!condition) throw new ArgumentException(message); }
        static bool In(double x, double min, double max) => double.IsFinite(x) && x >= min && x <= max;
        Check(In(Width,1,10000) && In(Height,1,10000), "World dimensions must be 1..10000 meters.");
        Check(In(TickSeconds,0.001,60), "TickSeconds must be 0.001..60.");
        Check(TreeCount is >= 0 and <= 500 && AnimalCount is >= 0 and <= 100, "TreeCount must be 0..500 and AnimalCount 0..100.");
        Check(AppleCapacity is >= 1 and <= 100000 && InitialApples >= 0 && InitialApples <= AppleCapacity, "Initial apples must fit capacity (1..100000).");
        Check(In(ProductionIntervalSeconds,0.001,1000000) && In(ProductionVariationSeconds,0,ProductionIntervalSeconds) && ProductionVariationSeconds < ProductionIntervalSeconds, "Production variation must be nonnegative and smaller than the positive interval.");
        Check(In(MaxSatiety,0.001,1000000) && In(InitialSatiety,0,MaxSatiety) && In(HungerThreshold,0,MaxSatiety), "Satiety and threshold must fit MaxSatiety.");
        Check(In(AppleEnergy,0,1000000) && In(AnimalSpeed,0,10000) && In(BasalEnergyPerSecond,0,1000000) && In(MovementEnergyPerMeter,0,1000000), "Energy, speed and costs must be finite and nonnegative within supported limits.");
        Check(In(InteractionRange,0,1), "InteractionRange must be 0..1 meter.");
        Check(In(EatingDurationSeconds,0,1000000) && In(RestDurationSeconds,0.001,1000000) && In(WaitDurationSeconds,0.001,1000000), "Activity durations must be finite; rest/wait must be positive.");
        Check(In(DemoDecisionDelaySeconds,0,120), "Demonstration delay must be 0..120 wall-clock seconds.");
        Check(Enum.IsDefined(TreeDistribution), "Unknown tree distribution.");
        ValidateSettings(DecisionSettings); return this;
    }
    public static void ValidateSettings(DecisionSettings settings)
    {
        if (!Enum.IsDefined(settings.Policy) || !double.IsFinite(settings.IntervalSeconds) || settings.IntervalSeconds <= 0 || settings.IntervalSeconds > 1000000
            || !double.IsFinite(settings.LatencySeconds) || settings.LatencySeconds < 0 || settings.LatencySeconds > 1000000
            || !double.IsFinite(settings.TimeoutWallSeconds) || settings.TimeoutWallSeconds <= 0 || settings.TimeoutWallSeconds > 300)
            throw new ArgumentException("Decision interval must be positive, latency nonnegative, and wall timeout 0..300 seconds (exclusive zero).");
    }
}
