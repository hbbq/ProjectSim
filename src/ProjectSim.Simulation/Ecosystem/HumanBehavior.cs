using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

public sealed partial class ForagingController
{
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
            if(activity=="Gather") return new(null,current with { Kind=AnimalBehavior.Gather });
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.Gather,Math.Max(1,reserve));
        }

        // Finish a resource operation before selecting another task. Need and danger checks run first.
        if(activity is "Gather" or "Deposit" or "Withdraw") return new(null,current);
        if(current.Kind==AnimalBehavior.GatherForStorage && carried<Math.Min(inventory.Capacity,reserve+2))
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.GatherForStorage,
                Math.Min(inventory.Capacity,reserve+2),allowWithdraw:false);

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
                quantity=Math.Min(quantity,Math.Min(storage.Inventory.Available,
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
        if(inventory.Available>0 && storage is not null &&
            storage.Inventory.Occupied<human.Human.SharedStorageTarget && random.NextDouble()<.25)
            return AcquireHumanFood(observation,human,activity,settings,random,AnimalBehavior.GatherForStorage,
                Math.Min(inventory.Capacity,reserve+2),allowWithdraw:false);
        return null;
    }

    private static AnimalDecision AcquireHumanFood(WorldObservation observation,AnimalState human,string? activity,
        AnimalBehaviorConfig settings,DeterministicRandom random,AnimalBehavior intention,int target,bool allowWithdraw=true)
    {
        var inventory=human.Inventory!;
        var source=observation.Sources.Where(source=>source.Food>0 &&
                human.CompatibleFoodTypes.Contains(source.FoodType) && inventory.AcceptedTypes.Contains(source.FoodType))
            .OrderBy(source=>human.Position.DistanceTo(source.Position)).ThenBy(source=>source.Id).FirstOrDefault();
        var container=allowWithdraw
            ? (observation.Containers??Array.Empty<InventoryContainerState>())
                .Where(container=>container.Inventory.Quantities.Any(pair=>pair.Value>0 &&
                    human.CompatibleFoodTypes.Contains(pair.Key) && inventory.AcceptedTypes.Contains(pair.Key)))
                .OrderBy(container=>human.Position.DistanceTo(container.Position)).ThenBy(container=>container.Id).FirstOrDefault()
            : null;
        if(container is not null && (source is null ||
            human.Position.DistanceTo(container.Position)<=human.Position.DistanceTo(source.Position)))
        {
            var resource=container.Inventory.Quantities.Where(pair=>pair.Value>0 &&
                    human.CompatibleFoodTypes.Contains(pair.Key) && inventory.AcceptedTypes.Contains(pair.Key))
                .OrderBy(pair=>pair.Key).First();
            var carried=inventory.Quantities.Where(pair=>human.CompatibleFoodTypes.Contains(pair.Key)).Sum(pair=>pair.Value);
            var quantity=Math.Min(resource.Value,Math.Min(inventory.Available,Math.Max(1,target-carried)));
            var state=new AnimalBehaviorState(AnimalBehavior.Withdraw,null,container.Position,Array.Empty<int>(),null,container.Id);
            if(activity=="MoveTo" && human.TargetSourceId==container.Id && human.Behavior==AnimalBehavior.Withdraw)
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
