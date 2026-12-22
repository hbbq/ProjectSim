using System.Runtime.InteropServices;
using ProjectSim.Domain;

namespace ProjectSim.Ecosystem;

public sealed record EnduranceConfig
{
    public double Maximum { get; init; } = 100;
    public double SprintCostPerSecond { get; init; } = 1;
    public double RestRecoveryPerSecond { get; init; } = .5;
    public double ResumeSprintFraction { get; init; } = .25;

    public void Validate()
    {
        if (!double.IsFinite(Maximum) || Maximum < .001 || Maximum > 1e6 ||
            !double.IsFinite(SprintCostPerSecond) || SprintCostPerSecond < .001 || SprintCostPerSecond > 1e6 ||
            !double.IsFinite(RestRecoveryPerSecond) || RestRecoveryPerSecond < .001 || RestRecoveryPerSecond > 1e6 ||
            !double.IsFinite(ResumeSprintFraction) || ResumeSprintFraction < .001 || ResumeSprintFraction > 1)
            throw new ArgumentException("Invalid endurance settings.");
    }
}

public readonly record struct EnduranceTotals(double ObservedSeconds, double ReserveUnitSeconds,
    double SprintSeconds, double ExhaustedSeconds, double RecoverySeconds)
{
    internal EnduranceTotals Add(EnduranceTotals value) => new(ObservedSeconds + value.ObservedSeconds,
        ReserveUnitSeconds + value.ReserveUnitSeconds, SprintSeconds + value.SprintSeconds,
        ExhaustedSeconds + value.ExhaustedSeconds, RecoverySeconds + value.RecoverySeconds);
}

// There is at most one reserve change per activity interval. The reserve is constant
// after the sprint or recovery portion ends.
internal readonly record struct EnduranceInterval(double Initial, double Rate, double ChangingSeconds,
    double ExhaustedFrom, double ExhaustedUntil)
{
    public EnduranceTotals Slice(double from, double to)
    {
        var changing = Math.Max(0, Math.Min(to, ChangingSeconds) - from);
        var exhausted = Math.Max(0, Math.Min(to, ExhaustedUntil) - Math.Max(from, ExhaustedFrom));
        var reserveFrom = Initial + Rate * Math.Min(from, ChangingSeconds);
        var reserveTo = Initial + Rate * Math.Min(to, ChangingSeconds);
        var integral = (reserveFrom + reserveTo) * .5 * changing + reserveTo * (to - from - changing);
        return new(to - from, Math.Max(0, integral), Rate < 0 ? changing : 0, exhausted, Rate > 0 ? changing : 0);
    }
}

public sealed partial class Animal
{
    public double Endurance { get; private set; }
    public bool Exhausted { get; private set; }
    internal EnduranceInterval? MovementEnduranceInterval { get; set; }
    internal EnduranceTotals EnduranceHistory { get; set; }

    private static bool SprintMode(MovementMode mode) => mode is MovementMode.Run or MovementMode.Flee;

    public double EffectiveMovementSpeed(MovementMode mode) =>
        Speed * (SprintMode(mode) && Exhausted ? 1 : Species.MovementModes.For(mode).SpeedMultiplier);

    internal double MoveTowards(Position destination, double seconds, WorldBounds bounds, MovementMode mode)
    {
        if (!IsAlive) return 0;
        var target = bounds.Clamp(destination);
        var distanceLeft = Position.DistanceTo(target);
        var settings = Species.Endurance;
        var parameters = Species.MovementModes.For(mode);
        var initial = Endurance;
        var wasExhausted = Exhausted;
        var sprintSeconds = 0d;
        var distance = 0d;
        var energyCost = 0d;
        var waterCost = 0d;

        if (SprintMode(mode) && !Exhausted && Speed > 0)
        {
            var speed = Speed * parameters.SpeedMultiplier;
            var untilExhaustion = Endurance / settings.SprintCostPerSecond;
            sprintSeconds = Math.Min(Math.Min(seconds, distanceLeft / speed), untilExhaustion);
            distance = Math.Min(distanceLeft, speed * sprintSeconds);
            energyCost = distance * parameters.EnergyCostPerMeterMultiplier;
            waterCost = distance * parameters.WaterCostPerMeterMultiplier;
            Endurance = Math.Max(0, Endurance - sprintSeconds * settings.SprintCostPerSecond);
            Exhausted = Endurance <= 1e-9;
            if (Exhausted) Endurance = 0;
        }

        if (!SprintMode(mode) || Exhausted)
        {
            var pace = Exhausted && SprintMode(mode) ? 1 : parameters.SpeedMultiplier;
            var walkingDistance = Math.Min(distanceLeft - distance, Speed * pace * (seconds - sprintSeconds));
            distance += walkingDistance;
            // Exhausted sprints become ordinary walking with its ordinary costs.
            energyCost += walkingDistance * (SprintMode(mode) ? 1 : parameters.EnergyCostPerMeterMultiplier);
            waterCost += walkingDistance * (SprintMode(mode) ? 1 : parameters.WaterCostPerMeterMultiplier);
        }

        Position = Position.MoveTowards(target, distance);
        Consume(energyCost * Species.MovementEnergyPerMeter);
        ConsumeWater(waterCost * Species.Hydration.WaterPerMeter);
        MovementEnduranceInterval = new(initial, -settings.SprintCostPerSecond, sprintSeconds,
            wasExhausted ? 0 : sprintSeconds, Exhausted ? seconds : 0);
        return distance;
    }

    internal EnduranceInterval RecoverEndurance(double seconds)
    {
        var settings = Species.Endurance;
        var initial = Endurance;
        var recoverySeconds = Math.Min(seconds, (settings.Maximum - initial) / settings.RestRecoveryPerSecond);
        var exhaustedSeconds = 0d;
        Endurance = Math.Min(settings.Maximum, initial + recoverySeconds * settings.RestRecoveryPerSecond);
        if (Exhausted)
        {
            var resumeAt = settings.Maximum * settings.ResumeSprintFraction;
            exhaustedSeconds = Math.Clamp((resumeAt - initial) / settings.RestRecoveryPerSecond, 0, seconds);
            Exhausted = Endurance < resumeAt;
        }
        return new(initial, settings.RestRecoveryPerSecond, recoverySeconds, 0, exhaustedSeconds);
    }
}

public sealed partial class EcosystemSimulation
{
    // Keep hot counters as values. Attach them when reading or persisting history.
    private readonly Dictionary<(string Species, DaylightPhase Phase), EnduranceTotals> enduranceBySpecies = [];

    private static bool ValidEndurance(AnimalCheckpoint animal, EnduranceConfig settings)
    {
        var reserve = animal.Endurance ?? settings.Maximum;
        return double.IsFinite(reserve) && reserve >= 0 && reserve <= settings.Maximum &&
            (animal.Exhausted ? reserve < settings.Maximum * settings.ResumeSprintFraction : reserve > 0);
    }

    private void AccumulateEnduranceInterval(Animal animal, double from, double seconds, bool canRecover)
    {
        var interval = animal.MovementEnduranceInterval ?? (canRecover && animal.IsAlive
            ? animal.RecoverEndurance(seconds)
            : new EnduranceInterval(animal.Endurance, 0, 0, 0, animal.Exhausted ? seconds : 0));
        var total = interval.Slice(0, seconds);
        animal.EnduranceHistory = animal.EnduranceHistory.Add(total);
        var remaining = seconds;
        var cursor = from;
        var day = Config.DayNight.DayLengthSeconds;
        while (remaining > 1e-9)
        {
            var phase = Config.DayNight.At(cursor + 1e-8).Phase;
            var within = cursor % day;
            var span = Math.Min(remaining, NextPhaseBoundary(within, day) - within);
            var elapsed = cursor - from;
            ref var totals = ref CollectionsMarshal.GetValueRefOrAddDefault(
                enduranceBySpecies, (animal.Species.Name, phase), out _);
            totals = totals.Add(elapsed == 0 && span == seconds
                ? total : interval.Slice(elapsed, elapsed + span));
            remaining -= span;
            cursor += span;
        }
    }
}
