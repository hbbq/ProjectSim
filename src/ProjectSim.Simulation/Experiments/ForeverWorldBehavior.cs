using ProjectSim.Ecosystem;

namespace ProjectSim.Experiments;

public sealed record SpeciesBehaviorAdjustment(string Species, double FleeDistance, double MinFleeSeconds,
    WanderExcursionConfig? WanderExcursion, double? OpportunisticScavengingThreshold,
    double ActiveFoodSeekingThreshold, double? IncreasedWanderingThreshold);

public sealed record BehaviorAdjustmentReport(SpeciesBehaviorAdjustment[] Species);
public sealed record BehaviorAdjustmentResult(EcosystemCheckpoint Checkpoint, BehaviorAdjustmentReport Report);

public static class ForeverWorldBehavior
{
    public static BehaviorAdjustmentResult Update(EcosystemCheckpoint checkpoint)
    {
        ArgumentNullException.ThrowIfNull(checkpoint);
        var original = checkpoint.Config;
        if (original.Species.Length != 3 || !original.Species.Any(s => s.Name == "Species A") ||
            !original.Species.Any(s => s.Name == "Species B") ||
            original.Species.SingleOrDefault(s => s.Name == "Species C")?.Predator is null)
            throw new InvalidDataException("Behavior adjustment requires the existing three-species predator world.");

        var species = original.Species.Select(definition => definition.Name switch
        {
            "Species A" => definition with
            {
                Behavior = definition.Behavior with { FleeDistance = 18, MinFleeSeconds = 10 }
            },
            "Species B" => definition with
            {
                Behavior = definition.Behavior with { FleeDistance = 14, MinFleeSeconds = 15 }
            },
            "Species C" => definition with
            {
                Behavior = definition.Behavior with { WanderExcursion = new(10, 25, 3, 6) },
                Predator = definition.Predator! with { OpportunisticScavengingThreshold = 210 }
            },
            _ => definition
        }).ToArray();
        var config = original with { Species = species };
        config.Validate();
        var animals = checkpoint.Animals.Select(animal =>
        {
            // Old fleeing plans have no observed threat memory. Retain their bounded destination and
            // start the minimum duration at cutover without consulting any predator's hidden position.
            if (animal.Behavior is not { Kind: AnimalBehavior.Flee } behavior) return animal;
            var settings = species.Single(definition => definition.Name == animal.Species).Behavior;
            return animal with
            {
                Behavior = behavior with
                {
                    FleeUntil = checkpoint.SimulatedSeconds + settings.MinFleeSeconds,
                    LastThreatPosition = null
                }
            };
        }).ToArray();
        var report = new BehaviorAdjustmentReport(species.Select(definition => new SpeciesBehaviorAdjustment(
            definition.Name, definition.Behavior.FleeDistance, definition.Behavior.MinFleeSeconds,
            definition.Behavior.WanderExcursion, definition.Predator?.OpportunisticScavengingThreshold,
            definition.HungerThreshold, definition.Predator?.IncreasedWanderingThreshold)).ToArray());
        return new(checkpoint with { Config = config, Animals = animals }, report);
    }
}
