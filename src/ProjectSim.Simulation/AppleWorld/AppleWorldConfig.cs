using System.Text.Json.Serialization;
namespace ProjectSim.AppleWorld;

[JsonConverter(typeof(JsonStringEnumConverter<TreeDistribution>))]
public enum TreeDistribution { Uniform, Clustered, Ring }

public sealed record AppleWorldConfig
{
    public int Seed { get; init; } = 42;
    public double Width { get; init; } = 40;
    public double Height { get; init; } = 30;
    public double TickSeconds { get; init; } = 1;
    public int TreeCount { get; init; } = 10;
    public int AnimalCount { get; init; } = 3;
    public int InitialApples { get; init; } = 3;
    public int AppleCapacity { get; init; } = 8;
    public int ProductionIntervalTicks { get; init; } = 12;
    public int ProductionVariationTicks { get; init; } = 3;
    public double AppleEnergy { get; init; } = 25;
    public double AnimalSpeed { get; init; } = 2;
    public double InitialSatiety { get; init; } = 70;
    public double MaxSatiety { get; init; } = 100;
    public double HungerThreshold { get; init; } = 75;
    public double BasalEnergyPerSecond { get; init; } = 0.5;
    public double MovementEnergyPerMeter { get; init; } = 0.2;
    public double InteractionRange { get; init; } = 1;
    public TreeDistribution TreeDistribution { get; init; } = TreeDistribution.Uniform;

    public AppleWorldConfig Validate()
    {
        static void Check(bool valid, string message) { if (!valid) throw new ArgumentException(message); }
        static bool In(double x, double min, double max) => double.IsFinite(x) && x >= min && x <= max;
        Check(In(Width, 1, 10000) && In(Height, 1, 10000), "World dimensions must be finite and between 1 and 10000 meters.");
        Check(In(TickSeconds, 0.001, 3600), "TickSeconds must be between 0.001 and 3600.");
        Check(TreeCount is >= 0 and <= 500 && AnimalCount is >= 0 and <= 100, "TreeCount must be 0..500 and AnimalCount 0..100.");
        Check(AppleCapacity is >= 1 and <= 100000 && InitialApples >= 0 && InitialApples <= AppleCapacity, "Initial apples must fit capacity (1..100000).");
        Check(ProductionIntervalTicks is >= 1 and <= 1000000 && ProductionVariationTicks >= 0 && ProductionVariationTicks < ProductionIntervalTicks, "Production variation must be nonnegative and smaller than the interval (1..1000000).");
        Check(In(MaxSatiety, 0.001, 1000000) && In(InitialSatiety, 0, MaxSatiety) && In(HungerThreshold, 0, MaxSatiety), "Satiety and threshold must fit finite positive MaxSatiety.");
        Check(In(AppleEnergy, 0, 1000000) && In(AnimalSpeed, 0, 10000) && In(BasalEnergyPerSecond, 0, 1000000) && In(MovementEnergyPerMeter, 0, 1000000), "Energy, speed and costs must be finite and nonnegative within supported limits.");
        Check(In(InteractionRange, 0, 1), "InteractionRange must be between zero and one meter.");
        Check(Enum.IsDefined(TreeDistribution), "Unknown tree distribution.");
        return this;
    }
}
