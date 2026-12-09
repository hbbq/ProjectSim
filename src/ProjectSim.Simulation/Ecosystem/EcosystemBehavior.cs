using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record AnimalBehaviorCounts(int Resting, int Wandering, int Socializing, int Foraging, int Eating,
    int Searching=0, int Scavenging=0, int Hunting=0, int Fleeing=0);

public sealed partial class EcosystemSimulation
{
    private static bool Eating(PlanExecutor<EcosystemActorContext> execution) =>
        execution.Current is ConsumeFoodActivity { Status: ActivityStatus.Running };

    private Decision<EcosystemActorContext> ApplyAnimalDecision(Animal animal,
        PlanExecutor<EcosystemActorContext> execution, Decision<EcosystemActorContext> decision)
    {
        if (decision is not AnimalDecision proposal) return decision;
        var kind = proposal.Behavior.Kind;
        var threatened = HasDetectablePredator(animal);
        if (threatened != (kind == AnimalBehavior.Flee))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if (kind == AnimalBehavior.Flee)
        {
            if (proposal.Plan is null && (!execution.HasPlan || animal.Behavior.Destination != proposal.Behavior.Destination))
                execution.Reconsider = true;
            else animal.Behavior = proposal.Behavior;
            return decision;
        }
        if (Eating(execution)) return Decision<EcosystemActorContext>.Keep();

        var hungry = animal.Satiety < animal.Species.HungerThreshold;
        var seekingFood = kind is AnimalBehavior.Forage or AnimalBehavior.SearchForFood or AnimalBehavior.Scavenge or AnimalBehavior.Hunt;
        if (hungry != seekingFood)
        {
            // The observation may predate a hunger crossing or a completed meal.
            execution.Abort("Hunger changed while deciding");
            execution.Reconsider = true;
            animal.Behavior = AnimalBehaviorState.None;
            return Decision<EcosystemActorContext>.Keep();
        }

        if (proposal.Behavior.ExpiresAt is double deadline &&
            (deadline <= Clock.SimulatedSeconds || animal.Behavior.Kind != kind || animal.Behavior.ExpiresAt != deadline))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if (kind == AnimalBehavior.Hunt && (proposal.Behavior.TargetId is not int preyId || DetectablePrey(animal, preyId) is null))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if ((kind is AnimalBehavior.Forage or AnimalBehavior.Scavenge or AnimalBehavior.Hunt) &&
            proposal.Plan is null && (!execution.HasPlan || execution.Current?.TargetId != proposal.Behavior.TargetId))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if ((kind is AnimalBehavior.Wander or AnimalBehavior.SearchForFood) && proposal.Plan is null &&
            (!execution.HasPlan || animal.Behavior.Kind != kind || animal.Behavior.Destination != proposal.Behavior.Destination))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }

        // Resting for a new intention starts its own timer, even if the wait requests compare equal.
        if (proposal.NewDurationSeconds is not null && animal.Behavior.Kind != kind &&
            proposal.Plan is [WaitRequest { Name: "Rest" }] && execution.Current is WaitActivity { Name: "Rest" })
            execution.Abort("Rest intention changed");

        animal.Behavior = proposal.NewDurationSeconds is double seconds
            ? proposal.Behavior with { ExpiresAt = Clock.SimulatedSeconds + seconds }
            : proposal.Behavior;
        return decision;
    }

    private void UpdateBehaviorAfterActivity(Animal animal, PlanExecutor<EcosystemActorContext> execution)
    {
        var behavior = animal.Behavior;
        if (behavior.ExpiresAt is double end && Clock.SimulatedSeconds + 1e-9 >= end)
        {
            execution.Abort("Behavior duration elapsed");
            execution.Reconsider = true;
            animal.Behavior = AnimalBehaviorState.None;
        }
        else if (behavior.Kind == AnimalBehavior.Wander && !execution.HasPlan)
        {
            animal.Behavior = AnimalBehaviorState.None;
        }
        else if (behavior.Kind == AnimalBehavior.Socialize && !execution.HasPlan)
        {
            // A completed social leg stays within the current intention until its next normal decision.
            execution.Reconsider = false;
        }
    }
}
