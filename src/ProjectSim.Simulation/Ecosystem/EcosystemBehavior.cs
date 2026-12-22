using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed record AnimalBehaviorCounts(int Resting, int Wandering, int Socializing, int Foraging, int Eating,
    int Searching=0, int Scavenging=0, int Hunting=0, int Fleeing=0, int SeekingWater=0, int Drinking=0);

public sealed partial class EcosystemSimulation
{
    private static bool Eating(PlanExecutor<EcosystemActorContext> execution) =>
        execution.Current is { Status: ActivityStatus.Running } activity &&
        activity.Name is ConsumeFoodActivity.ActivityName or "ConsumeFromInventory";

    private static bool Consuming(PlanExecutor<EcosystemActorContext> execution) =>
        Eating(execution) || execution.Current is DrinkActivity { Status: ActivityStatus.Running };

    private Decision<EcosystemActorContext> ApplyAnimalDecision(Animal animal,
        PlanExecutor<EcosystemActorContext> execution, Decision<EcosystemActorContext> decision)
    {
        if (decision is not AnimalDecision proposal) return decision;
        var kind = proposal.Behavior.Kind;
        var now = Clock.SimulatedSeconds;
        var settings = animal.Species.Behavior;
        var ranges = ForagingController.ThreatRanges(animal.Species);
        var threats = AnimalDetections(animal).Where(contact => contact.Kind == DetectionKind.Predator)
            .OrderBy(contact => animal.Position.DistanceTo(contact.Animal.Position)).ThenBy(contact => contact.Animal.Id)
            .Select(contact => contact.Animal.Position).ToArray();
        var immediate = ForagingController.InImmediateDanger(animal.Position, threats, ranges.Escape);
        var critical = ForagingController.CriticalThreatNeed(settings, animal.Satiety, animal.MaxSatiety,
            animal.Hydration, animal.Species.Hydration.MaxHydration);
        if (animal.BurrowId is not null || kind == AnimalBehavior.BurrowRefuge)
            return ApplyBurrowDecision(animal, execution, proposal, immediate, critical);
        var continuing = animal.Behavior.Kind == AnimalBehavior.Flee &&
            (!critical || immediate) &&
            (animal.Behavior.FleeUntil is double fleeUntil && now + 1e-9 < fleeUntil ||
             (!animal.Exhausted || threats.Length > 0) &&
             execution.Current is MoveToActivity { Mode: MovementMode.Flee, Status: ActivityStatus.Running });
        if (kind == AnimalBehavior.Flee)
        {
            // Decisions may return after the threat moved. Only start or redirect escape when danger is still immediate.
            if (proposal.Plan is [MoveToRequest escape] &&
                (!immediate || threats.Min(threat => escape.Destination.DistanceTo(threat)) <= animal.Position.DistanceTo(threats[0]) + .05) ||
                proposal.Plan is not [MoveToRequest] && !continuing)
            {
                execution.Reconsider = true;
                return Decision<EcosystemActorContext>.Keep();
            }
            if (animal.Behavior.Kind != AnimalBehavior.Flee && execution.HasPlan)
            {
                RecordThreatInterruption(animal);
                execution.Abort("Immediate threat");
            }
            animal.MemoryDestination = null;
            animal.Behavior = proposal.NewDurationSeconds is double minimum
                ? proposal.Behavior with { FleeUntil = now + minimum }
                : proposal.Behavior;
            return decision;
        }

        if (continuing || immediate && ForagingController.EscapeDestination(Bounds, animal.Position, threats,
                ForagingController.EscapeDistance(settings, animal.Species.Perception.Predators)) != animal.Position)
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if (Consuming(execution)) return Decision<EcosystemActorContext>.Keep();

        if (animal.Species.Human is not null)
        {
            if (HumanContextChanged(animal, proposal))
            {
                execution.Reconsider = true;
                return Decision<EcosystemActorContext>.Keep();
            }
        }
        else
        {
            var hungry = animal.Satiety < animal.Species.HungerThreshold;
            var seekingFood = kind is AnimalBehavior.Forage or AnimalBehavior.SearchForFood or AnimalBehavior.Hunt;
            var preferWater = ForagingController.PreferWater(animal.Satiety, animal.Species.HungerThreshold,
                animal.Hydration, animal.Species.Hydration.ThirstThreshold);
            var seekingWater = kind is AnimalBehavior.SeekWater or AnimalBehavior.SearchForWater;
            var opportunistic = animal.Species.Predator is { } predator &&
                animal.Satiety < predator.ScavengingThreshold(animal.Species.HungerThreshold);
            var visibleCarcasses = kind == AnimalBehavior.Scavenge || opportunistic && !hungry
                ? FoodDetections(animal).Where(contact => contact.Kind == DetectionKind.Carcass && contact.Source.Food > 0)
                    .Select(contact => contact.Source.Id).ToArray()
                : Array.Empty<int>();
            var visibleWater = WaterDetections(animal).Select(source => source.Id).ToArray();
            var waterContextChanged = kind == AnimalBehavior.SeekWater
                ? proposal.Behavior.TargetId is not int water || !visibleWater.Contains(water)
                : visibleWater.Length > 0;
            var foodContextChanged = kind == AnimalBehavior.Scavenge
                ? !(hungry || opportunistic) || proposal.Behavior.TargetId is not int carcass || !visibleCarcasses.Contains(carcass)
                : hungry != seekingFood || visibleCarcasses.Length > 0 ||
                    kind == AnimalBehavior.SearchForFood &&
                        (FoodDetections(animal).Any(contact => contact.Source.Food > 0) ||
                         AnimalDetections(animal).Any(contact => contact.Kind == DetectionKind.Prey));
            var contextChanged = preferWater != seekingWater || (seekingWater ? waterContextChanged : foodContextChanged);
            if (contextChanged)
            {
                // Recheck needs and detections when a detached decision reaches the live boundary.
                execution.Reconsider = true;
                return Decision<EcosystemActorContext>.Keep();
            }
        }

        if (proposal.Behavior.ExpiresAt is double deadline &&
            (deadline <= Clock.SimulatedSeconds || animal.Behavior.Kind != kind || animal.Behavior.ExpiresAt != deadline))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if (kind == AnimalBehavior.ReturnHome &&
            (HomeOf(animal) is not { } home || proposal.Behavior.TargetId != home.Id ||
             proposal.Behavior.Destination is not { } destination || !Bounds.Contains(destination) ||
             !home.Contains(destination) || animal.Behavior.Kind!=AnimalBehavior.ReturnHome && home.Contains(animal.Position) ||
             proposal.Plan is null &&
                (!execution.HasPlan || animal.Behavior.Kind != kind || animal.Behavior.Destination != destination)))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if (kind == AnimalBehavior.Hunt && (proposal.Behavior.TargetId is not int preyId || DetectablePrey(animal, preyId) is null))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if ((kind is AnimalBehavior.Forage or AnimalBehavior.Scavenge or AnimalBehavior.Hunt or AnimalBehavior.SeekWater or
            AnimalBehavior.Gather or AnimalBehavior.GatherForStorage or AnimalBehavior.Deposit or AnimalBehavior.Withdraw) &&
            proposal.Plan is null && (!execution.HasPlan || execution.Current?.TargetId != proposal.Behavior.TargetId))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }
        if ((kind is AnimalBehavior.Wander or AnimalBehavior.SearchForFood or AnimalBehavior.SearchForWater) && proposal.Plan is null &&
            (!execution.HasPlan || animal.Behavior.Kind != kind || animal.Behavior.Destination != proposal.Behavior.Destination))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }

        // Resting for a new intention starts its own timer, even if the wait requests compare equal.
        if (proposal.NewDurationSeconds is not null && animal.Behavior.Kind != kind &&
            proposal.Plan is [WaitRequest { Name: "Rest" }] && execution.Current is WaitActivity { Name: "Rest" })
            execution.Abort("Rest intention changed");

        if (!TryApplyMemoryDestination(animal, proposal))
        {
            execution.Reconsider = true;
            return Decision<EcosystemActorContext>.Keep();
        }

        animal.Behavior = proposal.NewDurationSeconds is double seconds
            ? proposal.Behavior with { ExpiresAt = Clock.SimulatedSeconds + seconds }
            : proposal.Behavior;
        return decision;
    }

    private static bool HumanContextChanged(Animal animal, AnimalDecision proposal)
    {
        var kind = proposal.Behavior.Kind;
        var preferWater = ForagingController.PreferWater(animal.Satiety, animal.Species.HungerThreshold,
            animal.Hydration, animal.Species.Hydration.ThirstThreshold);
        if (preferWater != (kind is AnimalBehavior.SeekWater or AnimalBehavior.SearchForWater)) return true;
        if (preferWater) return false;
        var hungry = animal.Satiety < animal.Species.HungerThreshold;
        var carryingFood = animal.Inventory!.Observe().Quantities.Any(pair => pair.Value > 0 &&
            animal.Species.CompatibleFoodTypes.Contains(pair.Key));
        if (hungry && carryingFood) return kind != AnimalBehavior.ConsumeInventory;
        if (hungry) return kind is not (AnimalBehavior.Gather or AnimalBehavior.Withdraw or AnimalBehavior.SearchForFood);
        return kind == AnimalBehavior.ConsumeInventory;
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
        else if (behavior.Kind == AnimalBehavior.ReturnHome && !execution.HasPlan)
        {
            animal.Behavior = AnimalBehaviorState.None;
            execution.Reconsider = true;
        }
        else if (behavior.Kind == AnimalBehavior.Wander && !execution.HasPlan &&
            (behavior.WanderLegsRemaining == 0 || execution.Status != PlanStatus.Completed))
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
