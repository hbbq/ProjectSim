using ProjectSim.Domain;

namespace ProjectSim.Ecosystem;

public sealed record HumanDailyWeights(double Rest, double Wander, double Socialize, double ReturnHome)
{
    public HumanDailyWeights Validate()
    {
        var weights = new[] { Rest, Wander, Socialize, ReturnHome };
        if (weights.Any(weight => !double.IsFinite(weight) || weight < 0 || weight > 1000000) ||
            Rest + Wander + Socialize <= 0)
            throw new ArgumentException("Human daily weights require nonnegative finite weights and some leisure behavior.");
        return this;
    }
}

public sealed record HumanDailyBehaviorConfig
{
    public HumanDailyWeights Day { get; init; } = new(35, 25, 25, 15);
    public HumanDailyWeights Dusk { get; init; } = new(40, 10, 20, 80);
    public HumanDailyWeights Night { get; init; } = new(80, 5, 10, 100);
    public double HomeSeekingWeight { get; init; } = 1;
    public double HomeDistanceScaleMeters { get; init; } = 30;
    public double HomeAwayTimeScaleSeconds { get; init; } = 3600;
    public double ConstructionWorkChunkSeconds { get; init; } = 30;
    public double NightResourceActivityProbability { get; init; } = .15;

    public HumanDailyWeights Weights(DaylightPhase phase) => phase switch
    {
        DaylightPhase.Dusk => Dusk,
        DaylightPhase.Night => Night,
        _ => Day
    };

    public HumanDailyBehaviorConfig Validate()
    {
        if (Day is null || Dusk is null || Night is null)
            throw new ArgumentException("Human daily behavior requires all phase settings.");
        Day.Validate();
        Dusk.Validate();
        Night.Validate();
        if (!double.IsFinite(ConstructionWorkChunkSeconds) || ConstructionWorkChunkSeconds <= 0 || ConstructionWorkChunkSeconds > 600 ||
            !double.IsFinite(HomeSeekingWeight) || HomeSeekingWeight < 0 || HomeSeekingWeight > 1000000 ||
            !double.IsFinite(HomeDistanceScaleMeters) || HomeDistanceScaleMeters <= 0 ||
            !double.IsFinite(HomeAwayTimeScaleSeconds) || HomeAwayTimeScaleSeconds <= 0 ||
            !double.IsFinite(NightResourceActivityProbability) || NightResourceActivityProbability < 0 ||
            NightResourceActivityProbability > 1)
            throw new ArgumentException("Invalid human home-seeking, construction, or nightly resource activity settings.");
        return this;
    }
}
