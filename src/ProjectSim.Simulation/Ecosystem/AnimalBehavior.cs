using System.Text.Json.Serialization;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<AnimalBehavior>))]
public enum AnimalBehavior { None, Forage, Rest, Wander, Socialize, SearchForFood, Scavenge, Hunt, Flee, SeekWater, SearchForWater }

public sealed record AnimalBehaviorState(AnimalBehavior Kind,double? ExpiresAt,Position? Destination,
    IReadOnlyList<int> SocialNeighbors,Position? SocialCenter,int? TargetId=null,
    double? FleeUntil=null,Position? LastThreatPosition=null,int WanderLegsRemaining=0)
{
    public static AnimalBehaviorState None { get; } = new(AnimalBehavior.None,null,null,Array.Empty<int>(),null);
}

public sealed record AnimalDecision(IReadOnlyList<ActivityRequest<EcosystemActorContext>>? Activities,
    AnimalBehaviorState Behavior,double? NewDurationSeconds = null) : Decision<EcosystemActorContext>(Activities);

public sealed record WanderExcursionConfig(double MinLegDistance,double MaxLegDistance,int MinLegs,int MaxLegs);

public sealed record AnimalBehaviorConfig
{
    public double RestWeight { get; init; } = 55;
    public double WanderWeight { get; init; } = 35;
    public double SocializeWeight { get; init; } = 10;
    public double MinRestSeconds { get; init; } = 3;
    public double MaxRestSeconds { get; init; } = 8;
    public double MinWanderDistance { get; init; } = 2;
    public double MaxWanderDistance { get; init; } = 7;
    public WanderExcursionConfig? WanderExcursion { get; init; }
    public double FleeDistance { get; init; } = 18;
    public double MinFleeSeconds { get; init; } = 10;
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
        if(WanderExcursion is { } excursion &&
            (!In(excursion.MinLegDistance,.001,10000) || !In(excursion.MaxLegDistance,excursion.MinLegDistance,10000) ||
             excursion.MinLegs<1 || excursion.MaxLegs<excursion.MinLegs || excursion.MaxLegs>10000))
            throw new ArgumentException("Wander excursion distances and leg counts must be positive and ordered.");
        if(!In(FleeDistance,.001,10000) || !In(MinFleeSeconds,0))
            throw new ArgumentException("Invalid fleeing distance or duration.");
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
        var settings=observation.BehaviorBySpecies[animal.Species];
        var current=new AnimalBehaviorState(animal.Behavior,animal.BehaviorExpiresAt,animal.BehaviorDestination,
            animal.SocialNeighbors,animal.SocialCenter,animal.BehaviorTargetId,animal.FleeUntil,
            animal.LastThreatPosition,animal.WanderLegsRemaining);
        var threats=DetectedAnimals(observation,animal,DetectionKind.Predator);
        if(threats.Length>0 || current.Kind==AnimalBehavior.Flee)
        {
            var flee=Flee(observation,animal,settings,current,threats,activity,request.RequestedAt);
            if(flee is not null) return ValueTask.FromResult<Decision<EcosystemActorContext>>(flee);
        }
        if(activity is ConsumeFoodActivity.ActivityName or DrinkActivity.ActivityName)
            return ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());

        // Request identity is persisted. Each calculation owns its generator and touches no world RNG.
        var seed=unchecked(observation.Seed*397 ^ animal.Id*7919 ^ (int)request.RequestId ^ (int)(request.RequestId>>32));
        var random=new DeterministicRandom(seed);
        if(PreferWater(animal.Satiety,animal.HungerThreshold,animal.Hydration,animal.HydrationSettings.ThirstThreshold))
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(SeekWater(observation,animal,activity,settings,random));

        if(observation.Predator is { } scavenger && animal.Satiety<scavenger.ScavengingThreshold(animal.HungerThreshold))
        {
            var carcass=observation.Sources.Where(s=>s.Kind==FoodSourceKind.Carcass && s.Food>0 &&
                    animal.CompatibleFoodTypes.Contains(s.FoodType))
                .OrderByDescending(s=>current.Kind==AnimalBehavior.Scavenge && activity=="MoveTo" && animal.TargetSourceId==s.Id)
                .ThenBy(s=>animal.Position.DistanceTo(s.Position)).ThenBy(s=>s.Id).FirstOrDefault();
            if(carcass is not null)
                return ValueTask.FromResult<Decision<EcosystemActorContext>>(SeekSource(animal,activity,carcass));
        }
        if(animal.Satiety<animal.HungerThreshold)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Forage(observation,animal,activity,settings,random));
        var unexpired=current.ExpiresAt is double deadline && request.RequestedAt+1e-9<deadline;
        if(current.Kind==AnimalBehavior.Rest && unexpired && activity=="Rest")
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(new AnimalDecision(null,current));
        if(current.Kind==AnimalBehavior.Wander && activity=="MoveTo" && current.Destination is Position destination &&
            animal.Position.DistanceTo(destination)>1e-9)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(new AnimalDecision(null,current));

        var wanderSettings=settings.WanderExcursion is { } excursion
            ? settings with { MinWanderDistance=excursion.MinLegDistance, MaxWanderDistance=excursion.MaxLegDistance }
            : settings;
        if(current.Kind==AnimalBehavior.Wander && current.WanderLegsRemaining>0 &&
            animal.PlanStatus=="Completed" && CanWander(observation.Bounds,animal.Position,wanderSettings))
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(
                Wander(observation,animal,wanderSettings,random,current.WanderLegsRemaining));

        var neighbors=SocialNeighbors(observation,animal,settings);
        if(current.Kind==AnimalBehavior.Socialize && unexpired && neighbors.Length>0)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Socialize(observation,animal,settings,neighbors,current,random,request.RequestedAt));

        var restWeight=settings.RestWeight;
        var wanderWeight=CanWander(observation.Bounds,animal.Position,wanderSettings)?settings.WanderWeight:0;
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
            var legs=settings.WanderExcursion is { } range ? random.NextInclusive(range.MinLegs,range.MaxLegs) : 1;
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Wander(observation,animal,wanderSettings,random,legs));
        }
        var socialDuration=Sample(random,settings.MinSocializeSeconds,settings.MaxSocializeSeconds);
        var social=new AnimalBehaviorState(AnimalBehavior.Socialize,null,null,Array.Empty<int>(),null);
        return ValueTask.FromResult<Decision<EcosystemActorContext>>(
            Socialize(observation,animal,settings,neighbors,social,random,request.RequestedAt,socialDuration));
    }

    internal static bool PreferWater(double satiety,double hungerThreshold,double hydration,double thirstThreshold) =>
        hydration<thirstThreshold && (satiety>=hungerThreshold || hydration/thirstThreshold<satiety/hungerThreshold);

    private static AnimalDecision SeekWater(WorldObservation observation,AnimalState animal,string? activity,
        AnimalBehaviorConfig settings,DeterministicRandom random)
    {
        var source=observation.WaterSources.OrderBy(s=>animal.Position.DistanceTo(s.Position)).ThenBy(s=>s.Id).FirstOrDefault();
        if(source is null)
            return Search(observation,animal,activity,settings,random,AnimalBehavior.SearchForWater);
        var state=new AnimalBehaviorState(AnimalBehavior.SeekWater,null,source.Position,Array.Empty<int>(),null,source.Id);
        if(activity=="MoveTo" && animal.TargetSourceId==source.Id)
            return new(null,state);
        return animal.Position.DistanceTo(source.Position)<=source.InteractionRange
            ? Decision(state,new DrinkRequest(source.Id))
            : Decision(state,new MoveToRequest(source.Position,MovementMode.Forage,source.InteractionRange,source.Id),new DrinkRequest(source.Id));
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
        return SeekSource(animal,activity,source);
    }

    private static AnimalDecision SeekSource(AnimalState animal,string? activity,FoodSourceState source)
    {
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
        AnimalBehaviorConfig settings,DeterministicRandom random,AnimalBehavior intention=AnimalBehavior.SearchForFood)
    {
        if(animal.Behavior==intention && activity=="MoveTo" && animal.BehaviorDestination is Position existing &&
            animal.Position.DistanceTo(existing)>1e-9)
            return new(null,new(intention,null,existing,Array.Empty<int>(),null));
        var searchSettings = CanWander(observation.Bounds,animal.Position,settings)
            ? settings : settings with { MinWanderDistance = 0 };
        var target=WanderDestination(observation.Bounds,animal.Position,searchSettings,random);
        return Decision(new(intention,null,target,Array.Empty<int>(),null),new MoveToRequest(target,MovementMode.Forage));
    }

    private static AnimalDecision? Flee(WorldObservation observation,AnimalState animal,AnimalBehaviorConfig settings,
        AnimalBehaviorState current,AnimalState[] threats,string? activity,double now)
    {
        var continuing=current.Kind==AnimalBehavior.Flee && current.FleeUntil is not null;
        var moving=continuing && animal.CurrentActivity?.MovementMode==MovementMode.Flee && activity=="MoveTo";
        if(threats.Length==0)
            return continuing && (moving || now+1e-9<current.FleeUntil) ? new(null,current) : null;

        var positions=threats.OrderBy(t=>animal.Position.DistanceTo(t.Position)).ThenBy(t=>t.Id).Select(t=>t.Position).ToArray();
        var desired=EscapeDistance(settings,animal.Perception!.Predators);
        var destination=EscapeDestination(observation.Bounds,animal.Position,positions,desired);
        var state=(continuing ? current : AnimalBehaviorState.None with { Kind=AnimalBehavior.Flee })
            with { LastThreatPosition=positions[0] };
        if(moving && current.Destination is Position existing &&
            Clearance(existing,positions)>Clearance(animal.Position,positions)+.05 &&
            Clearance(existing,positions)>=Clearance(destination,positions)-.05)
            return new(null,state);

        // A bounded escape may reach the best available clearance before the minimum duration.
        var canMove=destination!=animal.Position;
        if(!canMove && (!continuing || now+1e-9>=current.FleeUntil))
            return null;
        IReadOnlyList<ActivityRequest<EcosystemActorContext>>? plan=canMove
            ? Array.AsReadOnly<ActivityRequest<EcosystemActorContext>>([new MoveToRequest(destination,MovementMode.Flee)])
            : activity is not null ? Array.Empty<ActivityRequest<EcosystemActorContext>>() : null;
        return new(plan,state with { Destination=destination },continuing ? null : settings.MinFleeSeconds);
    }

    internal static double EscapeDistance(AnimalBehaviorConfig settings,double detectionRange) =>
        Math.Max(settings.FleeDistance,detectionRange+Math.Max(1,detectionRange*.1));

    private static double Clearance(Position position,IReadOnlyList<Position> threats) =>
        threats.Min(threat=>position.DistanceTo(threat));

    internal static Position EscapeDestination(WorldBounds bounds,Position origin,IReadOnlyList<Position> threats,double desired)
    {
        var current=Clearance(origin,threats);
        var best=origin;
        var bestClearance=current;
        var away=Math.Atan2(origin.Y-threats[0].Y,origin.X-threats[0].X);
        for(var direction=0;direction<32;direction++)
        {
            var angle=away+direction*Math.Tau/32;
            Consider(bounds.Clamp(new(origin.X+Math.Cos(angle)*desired,origin.Y+Math.Sin(angle)*desired)));
        }
        foreach(var corner in new Position[] { new(0,0),new(0,bounds.Height),new(bounds.Width,0),new(bounds.Width,bounds.Height) })
            Consider(origin.MoveTowards(corner,desired));

        if(bestClearance<=current+.05) return origin;
        if(bestClearance<=desired) return best;
        var shortDistance=0d;
        var safeDistance=origin.DistanceTo(best);
        for(var step=0;step<24;step++)
        {
            var distance=(shortDistance+safeDistance)/2;
            if(Clearance(origin.MoveTowards(best,distance),threats)>=desired) safeDistance=distance;
            else shortDistance=distance;
        }
        return origin.MoveTowards(best,safeDistance);

        void Consider(Position candidate)
        {
            var clearance=Clearance(candidate,threats);
            if(clearance<=bestClearance+1e-9) return;
            best=candidate;
            bestClearance=clearance;
        }
    }

    private static AnimalDecision Wander(WorldObservation observation,AnimalState animal,AnimalBehaviorConfig settings,
        DeterministicRandom random,int legs)
    {
        var target=WanderDestination(observation.Bounds,animal.Position,settings,random);
        return Decision(new(AnimalBehavior.Wander,null,target,Array.Empty<int>(),null,WanderLegsRemaining:legs-1),
            new MoveToRequest(target,MovementMode.Wander));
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
