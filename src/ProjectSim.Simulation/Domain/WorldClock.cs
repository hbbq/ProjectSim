using System.Text.Json.Serialization;

namespace ProjectSim.Domain;

[JsonConverter(typeof(JsonStringEnumConverter<DaylightPhase>))]
public enum DaylightPhase { Dawn, Day, Dusk, Night }

public sealed record WorldTime(double DayNumber, double TimeOfDaySeconds, double DayProgress,
    DaylightPhase Phase, double Darkness);

public sealed record WorldClockConfig
{
    private const double SecondsPerClockDay = 86400;
    public double DayLengthSeconds { get; init; } = SecondsPerClockDay;
    public double DawnHour { get; init; } = 5;
    public double DayHour { get; init; } = 7;
    public double DuskHour { get; init; } = 18;
    public double NightHour { get; init; } = 20;

    public void Validate()
    {
        if (!double.IsFinite(DayLengthSeconds) || DayLengthSeconds < 1 ||
            !(0 <= DawnHour && DawnHour < DayHour && DayHour < DuskHour && DuskHour < NightHour && NightHour < 24))
            throw new ArgumentException("Day length must be at least one simulated second and phase hours must be ordered within the clock day.");
    }

    public WorldTime At(double simulatedSeconds)
    {
        var withinDay = simulatedSeconds % DayLengthSeconds;
        var progress = withinDay / DayLengthSeconds;
        var day = Math.Floor(simulatedSeconds / DayLengthSeconds) + 1;
        var timeOfDay = withinDay * (SecondsPerClockDay / DayLengthSeconds);
        var hour = timeOfDay / 3600;
        if (hour < DawnHour || hour >= NightHour)
            return new(day, timeOfDay, progress, DaylightPhase.Night, 1);
        if (hour < DayHour)
            return new(day, timeOfDay, progress, DaylightPhase.Dawn, (DayHour - hour) / (DayHour - DawnHour));
        if (hour < DuskHour)
            return new(day, timeOfDay, progress, DaylightPhase.Day, 0);
        return new(day, timeOfDay, progress, DaylightPhase.Dusk, (hour - DuskHour) / (NightHour - DuskHour));
    }
}
