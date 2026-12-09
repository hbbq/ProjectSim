using System.Text.Json.Serialization;

namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<MovementMode>))]
public enum MovementMode { Socialize, Wander, Forage, Run, Flee }

public sealed record MovementModeParameters(double SpeedMultiplier, double EnergyCostPerMeterMultiplier, double WaterCostPerMeterMultiplier = 1);

public sealed record MovementModeConfig
{
    public MovementModeParameters Socialize { get; init; } = new(.50, .80);
    public MovementModeParameters Wander { get; init; } = new(.65, .90);
    public MovementModeParameters Forage { get; init; } = new(1, 1);
    public MovementModeParameters Run { get; init; } = new(1.50, 1.80, 1.5);
    public MovementModeParameters Flee { get; init; } = new(2, 3, 2);

    public MovementModeParameters For(MovementMode mode) => mode switch
    {
        MovementMode.Socialize => Socialize,
        MovementMode.Wander => Wander,
        MovementMode.Forage => Forage,
        MovementMode.Run => Run,
        MovementMode.Flee => Flee,
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    public void Validate()
    {
        foreach (var mode in Enum.GetValues<MovementMode>())
        {
            var parameters = For(mode);
            if (parameters is null || !double.IsFinite(parameters.SpeedMultiplier) ||
                parameters.SpeedMultiplier <= 0 || parameters.SpeedMultiplier > 100 ||
                !double.IsFinite(parameters.EnergyCostPerMeterMultiplier) ||
                parameters.EnergyCostPerMeterMultiplier < 0 || parameters.EnergyCostPerMeterMultiplier > 100 ||
                !double.IsFinite(parameters.WaterCostPerMeterMultiplier) ||
                parameters.WaterCostPerMeterMultiplier < 0 || parameters.WaterCostPerMeterMultiplier > 100)
                throw new ArgumentException("Movement mode speed must be positive and energy and water costs nonnegative, with multipliers at most 100.");
        }
    }
}
