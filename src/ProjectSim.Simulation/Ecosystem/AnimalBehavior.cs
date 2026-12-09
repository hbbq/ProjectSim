using System.Text.Json.Serialization;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<AnimalBehavior>))]
public enum AnimalBehavior { None, Forage, Rest, Wander, Socialize, SearchForFood, Scavenge, Hunt, Flee }

public sealed record AnimalBehaviorState(AnimalBehavior Kind,double? ExpiresAt,Position? Destination,
    IReadOnlyList<int> SocialNeighbors,Position? SocialCenter,int? TargetId=null)
{
    public static AnimalBehaviorState None { get; } = new(AnimalBehavior.None,null,null,Array.Empty<int>(),null);
}

public sealed record AnimalDecision(IReadOnlyList<ActivityRequest<EcosystemActorContext>>? Activities,
    AnimalBehaviorState Behavior,double? NewDurationSeconds = null) : Decision<EcosystemActorContext>(Activities);

public sealed record AnimalBehaviorConfig
{
    public double RestWeight { get; init; } = 55;
    public double WanderWeight { get; init; } = 35;
    public double SocializeWeight { get; init; } = 10;
    public double MinRestSeconds { get; init; } = 3;
    public double MaxRestSeconds { get; init; } = 8;
    public double MinWanderDistance { get; init; } = 2;
    public double MaxWanderDistance { get; init; } = 7;
    public double MinSocializeSeconds { get; init; } = 10;
    public double MaxSocializeSeconds { get; init; } = 30;
    public int MaxSocialNeighbors { get; init; } = 2;
    public double MaxSocialDistance { get; init; } = 8;
    public double DesiredSocialProximity { get; init; } = 3;

    public AnimalBehaviorConfig Validate()
    {
        static bool In(double value,double minimum,double maximum=1000000) =>
            double.IsFinite(value) && value>=minimum && value<=maximum;
        if(!In(RestWeight,0) || !In(WanderWeight,0) || !In(SocializeWeight,0) || RestWeight+WanderWeight+SocializeWeight<=0)
            throw new ArgumentException("Behavior weights must be nonnegative with a positive total.");
        if(!In(MinRestSeconds,.001) || !In(MaxRestSeconds,MinRestSeconds) ||
            !In(MinSocializeSeconds,.001) || !In(MaxSocializeSeconds,MinSocializeSeconds))
            throw new ArgumentException("Behavior duration ranges must be positive and ordered.");
        if(!In(MinWanderDistance,0,10000) || !In(MaxWanderDistance,Math.Max(.001,MinWanderDistance),10000))
            throw new ArgumentException("Wander distances must be ordered with a positive maximum.");
        if(MaxSocialNeighbors is <1 or >10000 || !In(MaxSocialDistance,.001,10000) || !In(DesiredSocialProximity,0,10000))
            throw new ArgumentException("Invalid social neighbor count, distance or desired proximity.");
        return this;
    }
}

public sealed class ForagingController : IController<WorldObservation,EcosystemActorContext>
{
    public ValueTask<Decision<EcosystemActorContext>> DecideAsync(WorldObservation observation,DecisionRequestInfo request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var animal=observation.Animals.Single(a=>a.Id==request.ActorId);
        var activity=animal.HasPlan?animal.Activity:null;
        var threats=DetectedAnimals(observation,animal,DetectionKind.Predator);
        if(threats.Length>0)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Flee(observation,animal,threats,activity));
        if(activity==ConsumeFoodActivity.ActivityName)
            return ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());
        var settings=observation.BehaviorBySpecies[animal.Species];
        // Request identity is persisted. Each calculation owns its generator and touches no world RNG.
        var seed=unchecked(observation.Seed*397 ^ animal.Id*7919 ^ (int)request.RequestId ^ (int)(request.RequestId>>32));
        var random=new DeterministicRandom(seed);
        if(animal.Satiety<animal.HungerThreshold)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Forage(observation,animal,activity,settings,random));
        var current=new AnimalBehaviorState(animal.Behavior,animal.BehaviorExpiresAt,animal.BehaviorDestination,
            animal.SocialNeighbors,animal.SocialCenter,animal.BehaviorTargetId);
        var unexpired=current.ExpiresAt is double deadline && request.RequestedAt+1e-9<deadline;
        if(current.Kind==AnimalBehavior.Rest && unexpired && activity=="Rest")
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(new AnimalDecision(null,current));
        if(current.Kind==AnimalBehavior.Wander && activity=="MoveTo" && current.Destination is Position destination &&
            animal.Position.DistanceTo(destination)>1e-9)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(new AnimalDecision(null,current));

        var neighbors=SocialNeighbors(observation,animal,settings);
        if(current.Kind==AnimalBehavior.Socialize && unexpired && neighbors.Length>0)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Socialize(observation,animal,settings,neighbors,current,random,request.RequestedAt));

        var restWeight=settings.RestWeight;
        var wanderWeight=CanWander(observation.Bounds,animal.Position,settings)?settings.WanderWeight:0;
        if(observation.Predator is { } predator && animal.Satiety<predator.IncreasedWanderingThreshold)
            wanderWeight*=4;
        var socialWeight=neighbors.Length>0?settings.SocializeWeight:0;
        var total=restWeight+wanderWeight+socialWeight;
        if(total==0)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Decision(AnimalBehaviorState.None,new WaitRequest(observation.WaitDurationSeconds)));
        var selection=random.NextDouble()*total;
        if(selection<restWeight)
        {
            var duration=Sample(random,settings.MinRestSeconds,settings.MaxRestSeconds);
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Decision(
                new(AnimalBehavior.Rest,null,null,Array.Empty<int>(),null),new WaitRequest(duration,"Rest")) with { NewDurationSeconds=duration });
        }
        if(selection<restWeight+wanderWeight)
        {
            var target=WanderDestination(observation.Bounds,animal.Position,settings,random);
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Decision(
                new(AnimalBehavior.Wander,null,target,Array.Empty<int>(),null),new MoveToRequest(target,MovementMode.Wander)));
        }
        var socialDuration=Sample(random,settings.MinSocializeSeconds,settings.MaxSocializeSeconds);
        var social=new AnimalBehaviorState(AnimalBehavior.Socialize,null,null,Array.Empty<int>(),null);
        return ValueTask.FromResult<Decision<EcosystemActorContext>>(
            Socialize(observation,animal,settings,neighbors,social,random,request.RequestedAt,socialDuration));
    }

    private static AnimalDecision Forage(WorldObservation observation,AnimalState animal,string? activity,
        AnimalBehaviorConfig settings,DeterministicRandom random)
    {
        var source=observation.Sources.Where(s=>s.Food>0 && animal.CompatibleFoodTypes.Contains(s.FoodType))
            .OrderBy(s=>animal.Position.DistanceTo(s.Position)).ThenBy(s=>s.Id).FirstOrDefault();
        if(source is null)
        {
            if(observation.Predator is { } predator)
            {
                var prey=DetectedAnimals(observation,animal,DetectionKind.Prey)
                    .OrderBy(other=>animal.Position.DistanceTo(other.Position)).ThenBy(other=>other.Id).FirstOrDefault();
                if(prey is not null)
                {
                    var hunt=new AnimalBehaviorState(AnimalBehavior.Hunt,null,prey.Position,Array.Empty<int>(),null,prey.Id);
                    if(animal.Behavior==AnimalBehavior.Hunt && animal.BehaviorTargetId==prey.Id && activity is "MoveTo" or "Attack")
                        return new(null,hunt);
                    return animal.Position.DistanceTo(prey.Position)<=predator.AttackRange
                        ? Decision(hunt,new AttackRequest(prey.Id))
                        : Decision(hunt,new MoveToRequest(prey.Position,MovementMode.Run,predator.AttackRange,PreyId:prey.Id),new AttackRequest(prey.Id));
                }
            }
            return Search(observation,animal,activity,settings,random);
        }
        var state=new AnimalBehaviorState(source.Kind==FoodSourceKind.Carcass?AnimalBehavior.Scavenge:AnimalBehavior.Forage,
            null,source.Position,Array.Empty<int>(),null,source.Id);
        if(activity=="MoveTo" && animal.TargetSourceId==source.Id)
            return new(null,state);
        return animal.Position.DistanceTo(source.Position)<=source.InteractionRange
            ? Decision(state,new ConsumeFoodRequest(source.Id))
            : Decision(state,new MoveToRequest(source.Position,MovementMode.Forage,source.InteractionRange,source.Id),new ConsumeFoodRequest(source.Id));
    }

    private static AnimalState[] DetectedAnimals(WorldObservation observation,AnimalState animal,DetectionKind kind)
    {
        var ids=(animal.DetectedEntities??Array.Empty<DetectedEntity>()).Where(entity=>entity.Kind==kind).Select(entity=>entity.Id).ToHashSet();
        return observation.Animals.Where(other=>other.Id!=animal.Id && other.IsAlive && ids.Contains(other.Id)).ToArray();
    }

    private static AnimalDecision Search(WorldObservation observation,AnimalState animal,string? activity,
        AnimalBehaviorConfig settings,DeterministicRandom random)
    {
        if(animal.Behavior==AnimalBehavior.SearchForFood && activity=="MoveTo" && animal.BehaviorDestination is Position existing &&
            animal.Position.DistanceTo(existing)>1e-9)
            return new(null,new(AnimalBehavior.SearchForFood,null,existing,Array.Empty<int>(),null));
        var searchSettings = CanWander(observation.Bounds,animal.Position,settings)
            ? settings : settings with { MinWanderDistance = 0 };
        var target=WanderDestination(observation.Bounds,animal.Position,searchSettings,random);
        return Decision(new(AnimalBehavior.SearchForFood,null,target,Array.Empty<int>(),null),new MoveToRequest(target,MovementMode.Forage));
    }

    private static AnimalDecision Flee(WorldObservation observation,AnimalState animal,AnimalState[] threats,string? activity)
    {
        double Clearance(Position position) => threats.Min(threat=>position.DistanceTo(threat.Position));
        var currentClearance=Clearance(animal.Position);
        if(animal.Behavior==AnimalBehavior.Flee && activity=="MoveTo" && animal.BehaviorDestination is Position existing &&
            animal.Position.DistanceTo(existing)>.1 && Clearance(existing)>currentClearance+.05)
            return new(null,new(AnimalBehavior.Flee,null,existing,Array.Empty<int>(),null));

        // Comparing bounded destinations also permits a tangential escape along a world edge.
        var center=new Position(threats.Average(threat=>threat.X),threats.Average(threat=>threat.Y));
        var away=Math.Atan2(animal.Y-center.Y,animal.X-center.X);
        var destination=animal.Position;
        var bestClearance=double.NegativeInfinity;
        for(var direction=0;direction<32;direction++)
        {
            var angle=away+direction*Math.Tau/32;
            var candidate=observation.Bounds.Clamp(new(animal.X+Math.Cos(angle)*8,animal.Y+Math.Sin(angle)*8));
            var clearance=Clearance(candidate);
            if(clearance>bestClearance+1e-9 && candidate.DistanceTo(animal.Position)>.1)
            {
                bestClearance=clearance;
                destination=candidate;
            }
        }
        return new AnimalDecision(Array.AsReadOnly<ActivityRequest<EcosystemActorContext>>([new MoveToRequest(destination,MovementMode.Flee)]),
            new(AnimalBehavior.Flee,null,destination,Array.Empty<int>(),null));
    }

    private static AnimalState[] SocialNeighbors(WorldObservation observation,AnimalState animal,AnimalBehaviorConfig settings) =>
        observation.Animals.Where(other=>other.IsAlive && other.Id!=animal.Id && other.Species==animal.Species &&
            animal.Perception is { SameSpecies: > 0 } perception &&
            animal.Position.DistanceTo(other.Position)<=Math.Min(settings.MaxSocialDistance,perception.SameSpecies))
        .OrderBy(other=>animal.Position.DistanceTo(other.Position)).ThenBy(other=>other.Id).Take(settings.MaxSocialNeighbors).ToArray();

    private static AnimalDecision Socialize(WorldObservation observation,AnimalState animal,AnimalBehaviorConfig settings,
        AnimalState[] neighbors,AnimalBehaviorState current,DeterministicRandom random,double now,double? newDuration=null)
    {
        var center=new Position(neighbors.Average(a=>a.X),neighbors.Average(a=>a.Y));
        var state=current with { SocialNeighbors=Array.AsReadOnly(neighbors.Select(a=>a.Id).ToArray()),SocialCenter=center };
        if(animal.Position.DistanceTo(center)<=settings.DesiredSocialProximity)
        {
            state=state with { Destination=null };
            if(newDuration is null && animal.HasPlan && animal.Activity=="Rest") return new(null,state);
            return Decision(state,new WaitRequest(newDuration??Math.Max(.001,current.ExpiresAt!.Value-now),"Rest"))
                with { NewDurationSeconds=newDuration };
        }
        if(animal.HasPlan && animal.Activity=="MoveTo" && current.Destination is Position existing &&
            existing.DistanceTo(center)<=settings.DesiredSocialProximity && animal.Position.DistanceTo(existing)>1e-9)
            return new(null,state,newDuration);
        var angle=random.NextDouble()*Math.Tau;
        var radius=Math.Sqrt(random.NextDouble())*settings.DesiredSocialProximity;
        var destination=observation.Bounds.Clamp(new(center.X+Math.Cos(angle)*radius,center.Y+Math.Sin(angle)*radius));
        return Decision(state with { Destination=destination },new MoveToRequest(destination,MovementMode.Socialize)) with { NewDurationSeconds=newDuration };
    }

    private static bool CanWander(WorldBounds bounds,Position origin,AnimalBehaviorConfig settings) =>
        FarthestCorner(bounds,origin).DistanceTo(origin)>=settings.MinWanderDistance;

    private static Position FarthestCorner(WorldBounds bounds,Position origin) =>
        new(origin.X<bounds.Width/2?bounds.Width:0,origin.Y<bounds.Height/2?bounds.Height:0);

    private static Position WanderDestination(WorldBounds bounds,Position origin,AnimalBehaviorConfig settings,DeterministicRandom random)
    {
        // A bounded number of directions handles narrow feasible annuli without an unbounded rejection loop.
        for(var attempt=0;attempt<128;attempt++)
        {
            var angle=random.NextDouble()*Math.Tau;
            var x=Math.Cos(angle);
            var y=Math.Sin(angle);
            var limitX=x>0?(bounds.Width-origin.X)/x:x<0?-origin.X/x:double.PositiveInfinity;
            var limitY=y>0?(bounds.Height-origin.Y)/y:y<0?-origin.Y/y:double.PositiveInfinity;
            var maximum=Math.Min(settings.MaxWanderDistance,Math.Min(limitX,limitY));
            if(maximum<settings.MinWanderDistance) continue;
            var distance=SampleRadius(random,settings.MinWanderDistance,maximum);
            return bounds.Clamp(new(origin.X+x*distance,origin.Y+y*distance));
        }
        var corner=FarthestCorner(bounds,origin);
        var fallbackDistance=SampleRadius(random,settings.MinWanderDistance,Math.Min(settings.MaxWanderDistance,origin.DistanceTo(corner)));
        return origin.MoveTowards(corner,fallbackDistance);
    }

    private static double Sample(DeterministicRandom random,double minimum,double maximum) => minimum+random.NextDouble()*(maximum-minimum);
    private static double SampleRadius(DeterministicRandom random,double minimum,double maximum) =>
        Math.Sqrt(minimum*minimum+random.NextDouble()*(maximum*maximum-minimum*minimum));
    private static AnimalDecision Decision(AnimalBehaviorState behavior,params ActivityRequest<EcosystemActorContext>[] plan) =>
        new(Array.AsReadOnly(plan),behavior) { PreserveRunningActivity=ConsumeFoodActivity.ActivityName };
}
