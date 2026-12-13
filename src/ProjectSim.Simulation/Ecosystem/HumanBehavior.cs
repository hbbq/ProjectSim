using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed partial class ForagingController
{
    private const double DropPreferenceMeters = 2;

    private static InventoryContainerState? NearbyDrop(WorldObservation observation, AnimalState human, FoodType resource) =>
        (observation.Containers ?? []).Where(container => container.Kind == InventoryContainerKind.DroppedResources &&
                container.Inventory.Quantities.GetValueOrDefault(resource) > 0)
            .OrderBy(container => ResourceTravelCost(observation, human, container.Position)).ThenBy(container => container.Id)
            .FirstOrDefault();
    private static AnimalDecision? ChooseHumanResources(WorldObservation observation,AnimalState human,string? activity,
        AnimalBehaviorConfig settings,AnimalBehaviorState current,DeterministicRandom random)
    {
        var inventory=human.Inventory!;
        var carried=inventory.Quantities.Where(pair=>human.CompatibleFoodTypes.Contains(pair.Key)).Sum(pair=>pair.Value);
        var reserve=human.Human!.DesiredFoodReserve;
        var hungry=human.Satiety<human.HungerThreshold;
        if(hungry)
        {
            var meal=inventory.Quantities.Where(pair=>pair.Value>0 && human.CompatibleFoodTypes.Contains(pair.Key))
                .OrderBy(pair=>pair.Key).FirstOrDefault();
            if(meal.Value>0)
                return Decision(new(AnimalBehavior.ConsumeInventory,null,null,Array.Empty<int>(),null),
                    new ConsumeFromInventoryRequest(meal.Key));
            if(activity=="Gather" || activity=="HarvestCrop" && current.Kind==AnimalBehavior.Gather)
                return new(null,current with { Kind=AnimalBehavior.Gather });
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.Gather,Math.Max(1,reserve));
        }

        if (human.HasPlan && current.Kind == AnimalBehavior.ShelterRest) return new(null, current);
        if (human.HasPlan && human.MemoryDestinationId is null &&
            (current.Kind is AnimalBehavior.Builder or AnimalBehavior.Farming) && BuilderDaytime(observation) && carried >= reserve)
            return new(null, current);

        // Finish a resource operation before selecting another task. Need and danger checks run first.
        if(activity is "Gather" or "Deposit" or "Withdraw" ||
            activity=="HarvestCrop" && current.Kind is AnimalBehavior.Gather or AnimalBehavior.GatherForStorage)
            return new(null,current);
        if(current.Kind==AnimalBehavior.ReturnHome && activity=="MoveTo" && human.HomeSettlement is not null &&
            current.TargetId==human.HomeSettlement.Id)
            return null;
        if(current.Kind is AnimalBehavior.Gather or AnimalBehavior.SearchForFood && activity=="MoveTo" && carried<reserve)
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.Gather,reserve);
        if(current.Kind==AnimalBehavior.Withdraw && activity=="MoveTo" && carried<reserve)
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.Gather,reserve);
        if(current.Kind==AnimalBehavior.GatherForStorage && carried<Math.Min(inventory.Capacity,reserve+2))
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.GatherForStorage,
                Math.Min(inventory.Capacity,reserve+2),allowWithdraw:false);

        // Starting optional errands is less likely at night. Existing errands retain their plans.
        if(observation.WorldTime?.Phase==DaylightPhase.Night &&
            !(activity=="MoveTo" && current.Kind==AnimalBehavior.Deposit) &&
            random.NextDouble()>=human.Human.DailyBehavior.NightResourceActivityProbability)
            return null;

        var storage=(observation.Containers??Array.Empty<InventoryContainerState>())
            .FirstOrDefault(container=>container.Id==human.DesignatedStorageId);
        if(carried>reserve && human.DesignatedStorageId is int storageId && human.DesignatedStoragePosition is Position home)
        {
            var surplus=carried-reserve;
            var resource=inventory.Quantities.Where(pair=>pair.Value>0 && human.CompatibleFoodTypes.Contains(pair.Key) &&
                    (storage is null || storage.Inventory.AcceptedTypes.Contains(pair.Key)))
                .OrderBy(pair=>pair.Key).FirstOrDefault();
            var quantity=Math.Min(surplus,resource.Value);
            if(storage is not null)
                quantity=Math.Min(quantity,Math.Min(storage.Inventory.AvailableFor(resource.Key),
                    Math.Max(0,human.Human.SharedStorageTarget-storage.Inventory.Occupied)));
            if(quantity>0)
            {
                var state=new AnimalBehaviorState(AnimalBehavior.Deposit,null,home,Array.Empty<int>(),null,storageId);
                if(activity=="MoveTo" && current.Kind==AnimalBehavior.Deposit && human.TargetSourceId==storageId)
                    return new(null,state);
                var range=storage?.InteractionRange??1;
                return human.Position.DistanceTo(home)<=range
                    ? Decision(state,new DepositRequest(storageId,resource.Key,quantity))
                    : Decision(state,new MoveToRequest(home,MovementMode.Forage,range,storageId),
                        new DepositRequest(storageId,resource.Key,quantity));
            }
        }

        // Resource errands wait until the current leisure activity finishes.
        if(human.HasPlan && current.Kind is AnimalBehavior.Rest or AnimalBehavior.Wander or AnimalBehavior.Socialize)
            return null;
        if(carried<reserve)
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.Gather,reserve);
        var farmingTask = ChooseFarmingTask(observation, human, random);
        if (farmingTask is not null) return farmingTask;
        var builderTask = ChooseBuilderTask(observation, human, random);
        if (builderTask is not null) return builderTask;
        if (human.HasPlan && human.MemoryDestinationId is not null && BuilderDaytime(observation) &&
            current.Kind is AnimalBehavior.Builder or AnimalBehavior.Farming)
            return new(null, current);

        if(inventory.Available>0 && storage is not null &&
            storage.Inventory.Occupied<human.Human.SharedStorageTarget && random.NextDouble()<.25)
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.GatherForStorage,
                Math.Min(inventory.Capacity,reserve+2),allowWithdraw:false);
        return null;
    }

    private static double HomeSeekingWeight(WorldObservation observation,AnimalState human)
    {
        if(human.Human is null || human.HomeSettlement is not { } home || human.IsAtHome)
            return 0;
        var settings=human.Human.DailyBehavior;
        var distance=Math.Max(0,human.Position.DistanceTo(home.Position)-home.Radius);
        var away=Math.Max(0,human.SecondsAwayFromHome??0);
        var preference=1+Math.Min(3,distance/settings.HomeDistanceScaleMeters)+
            Math.Min(3,away/settings.HomeAwayTimeScaleSeconds);
        return settings.Weights(observation.WorldTime?.Phase??DaylightPhase.Day).ReturnHome*
            settings.HomeSeekingWeight*preference;
    }

    private static AnimalDecision ReturnHome(WorldObservation observation,AnimalState human,DeterministicRandom random)
    {
        var home=human.HomeSettlement!;
        var angle=random.NextDouble()*Math.Tau;
        var radius=Math.Sqrt(random.NextDouble())*home.Radius*.8;
        var destination=observation.Bounds.Clamp(new(home.Position.X+Math.Cos(angle)*radius,
            home.Position.Y+Math.Sin(angle)*radius));
        return Decision(new(AnimalBehavior.ReturnHome,null,destination,Array.Empty<int>(),null,home.Id),
            new MoveToRequest(destination,MovementMode.Forage));
    }

    private static AnimalDecision AcquireHumanFood(WorldObservation observation,AnimalState human,string? activity,
        AnimalBehaviorConfig settings,DeterministicRandom random,AnimalBehavior intention,int target,bool allowWithdraw=true)
    {
        var inventory=human.Inventory!;
        var source=observation.Sources.Where(source=>source.Food>0 &&
                human.CompatibleFoodTypes.Contains(source.FoodType) && inventory.AcceptedTypes.Contains(source.FoodType))
            .OrderBy(source => ResourceTravelCost(observation, human, source.Position)).ThenBy(source => source.Id).FirstOrDefault();
        double Cost(Position position) => ResourceTravelCost(observation, human, position);
        double ContainerCost(InventoryContainerState container) =>
            Cost(container.Position) - (container.Kind == InventoryContainerKind.DroppedResources ? DropPreferenceMeters : 0);
        var container = (observation.Containers ?? [])
            .Where(container => (allowWithdraw || container.Kind == InventoryContainerKind.DroppedResources) &&
                container.Inventory.Quantities.Any(pair => pair.Value > 0 &&
                    human.CompatibleFoodTypes.Contains(pair.Key) && inventory.AcceptedTypes.Contains(pair.Key)))
            .OrderBy(ContainerCost).ThenBy(container => container.Id).FirstOrDefault();
        var agriculture = observation.Agriculture;
        var plot = agriculture?.Plots.Where(plot => plot.State == PlotState.ReadyToHarvest && plot.RemainingFood > 0 &&
                plot.SettlementId == human.HomeSettlementId &&
                human.CompatibleFoodTypes.Contains(agriculture.Settings.Crop.FoodResource) &&
                inventory.AcceptedTypes.Contains(agriculture.Settings.Crop.FoodResource))
            .OrderBy(plot => Cost(plot.Position)).ThenBy(plot => plot.Id).FirstOrDefault();
        if (plot is not null && inventory.Available > 0 &&
            (source is null || Cost(plot.Position) <= Cost(source.Position)) &&
            (container is null || Cost(plot.Position) <= ContainerCost(container)))
        {
            var state = AnimalBehaviorState.None with { Kind = intention, Destination = plot.Position, TargetId = plot.Id };
            if (activity == "MoveTo" && human.TargetSourceId == plot.Id && human.Behavior == intention)
                return new(null, state);
            return human.Position.DistanceTo(plot.Position) <= plot.InteractionRange
                ? Decision(state, new HarvestCropRequest(plot.Id, agriculture!.Settings.Crop.FoodResource))
                : Decision(state, new MoveToRequest(plot.Position, MovementMode.Forage, plot.InteractionRange, plot.Id),
                    new HarvestCropRequest(plot.Id, agriculture!.Settings.Crop.FoodResource));
        }
        if (container is not null && inventory.Available > 0 &&
            (source is null || ContainerCost(container) <= Cost(source.Position)))
        {
            var resource=container.Inventory.Quantities.Where(pair=>pair.Value>0 &&
                    human.CompatibleFoodTypes.Contains(pair.Key) && inventory.AcceptedTypes.Contains(pair.Key))
                .OrderBy(pair=>pair.Key).First();
            var carried=inventory.Quantities.Where(pair=>human.CompatibleFoodTypes.Contains(pair.Key)).Sum(pair=>pair.Value);
            var quantity=Math.Min(resource.Value,Math.Min(inventory.Available,Math.Max(1,target-carried)));
            var transferIntention = allowWithdraw ? AnimalBehavior.Withdraw : intention;
            var state = new AnimalBehaviorState(transferIntention, null, container.Position, Array.Empty<int>(), null, container.Id);
            if (activity == "MoveTo" && human.TargetSourceId == container.Id && human.Behavior == transferIntention)
                return new(null,state);
            return human.Position.DistanceTo(container.Position)<=container.InteractionRange
                ? Decision(state,new WithdrawRequest(container.Id,resource.Key,quantity))
                : Decision(state,new MoveToRequest(container.Position,MovementMode.Forage,container.InteractionRange,container.Id),
                    new WithdrawRequest(container.Id,resource.Key,quantity));
        }
        if(source is not null && inventory.Available>0)
        {
            var state=new AnimalBehaviorState(intention,null,source.Position,Array.Empty<int>(),null,source.Id);
            if(activity=="MoveTo" && human.TargetSourceId==source.Id && human.Behavior==intention)
                return new(null,state);
            return human.Position.DistanceTo(source.Position)<=source.InteractionRange
                ? Decision(state,new GatherRequest(source.Id))
                : Decision(state,new MoveToRequest(source.Position,MovementMode.Forage,source.InteractionRange,source.Id),
                    new GatherRequest(source.Id));
        }
        if (allowWithdraw && inventory.Available > 0 && RememberedResource(observation, human, AnimalBehavior.SearchForFood,
                human.CompatibleFoodTypes.Where(inventory.AcceptedTypes.Contains).ToArray()) is { } remembered)
            return remembered;
        if(allowWithdraw && human.Satiety<human.HungerThreshold && human.Behavior!=AnimalBehavior.SearchForFood &&
            human.DesignatedStorageId is int storageId && human.DesignatedStoragePosition is Position home &&
            !(observation.Containers??Array.Empty<InventoryContainerState>()).Any(container=>container.Id==storageId))
        {
            var state=new AnimalBehaviorState(AnimalBehavior.Withdraw,null,home,Array.Empty<int>(),null,storageId);
            if(activity=="MoveTo" && human.TargetSourceId==storageId && human.Behavior==AnimalBehavior.Withdraw)
                return new(null,state);
            return Decision(state,new MoveToRequest(home,MovementMode.Forage,1,storageId));
        }
        return Search(observation,human,activity,settings,random);
    }
}
