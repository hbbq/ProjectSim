using System.Text.Json.Serialization;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<AnimalBehavior>))]
public enum AnimalBehavior { None, Forage, Rest, Wander, Socialize, SearchForFood, Scavenge, Hunt, Flee, SeekWater, SearchForWater, Gather, GatherForStorage, ConsumeInventory, Deposit, Withdraw, ReturnHome, Builder, ShelterRest, Farming, BurrowRefuge }

public sealed record AnimalBehaviorState(AnimalBehavior Kind,double? ExpiresAt,Position? Destination,
    IReadOnlyList<int> SocialNeighbors,Position? SocialCenter,int? TargetId=null,
    double? FleeUntil=null,Position? LastThreatPosition=null,int WanderLegsRemaining=0,double? SearchHeadingRadians=null)
{
    public static AnimalBehaviorState None { get; } = new(AnimalBehavior.None,null,null,Array.Empty<int>(),null);
}

public sealed record AnimalDecision(IReadOnlyList<ActivityRequest<EcosystemActorContext>>? Activities,
    AnimalBehaviorState Behavior,double? NewDurationSeconds = null, SpatialMemoryRecord? MemoryDestination = null)
    : Decision<EcosystemActorContext>(Activities);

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
    public double? ThreatAvoidanceDistance { get; init; }
    public double? ImmediateEscapeDistance { get; init; }
    public double CriticalThreatNeedFraction { get; init; } = .1;
    public double FleeDistance { get; init; } = 18;
    public double MinFleeSeconds { get; init; } = 10;
    public double FleeAngleVariationDegrees { get; init; } = 30;
    public double MinSearchLegDistance { get; init; } = 8;
    public double MaxSearchLegDistance { get; init; } = 16;
    public double SearchAngleVariationDegrees { get; init; } = 30;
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
        if (ThreatAvoidanceDistance is double avoidance && !In(avoidance, 0, 10000) ||
            ImmediateEscapeDistance is double immediate && (!In(immediate, 0, 10000) || immediate > ThreatAvoidanceDistance) ||
            !In(CriticalThreatNeedFraction, 0, 1))
            throw new ArgumentException("Threat ranges must be finite and ordered. The critical need fraction must be between zero and one.");
        if(!In(FleeDistance,.001,10000) || !In(MinFleeSeconds,0) || !In(FleeAngleVariationDegrees,0,180))
            throw new ArgumentException("Invalid fleeing distance, duration or angular variation.");
        if(!In(MinSearchLegDistance,.001,10000) || !In(MaxSearchLegDistance,MinSearchLegDistance,10000) ||
            !In(SearchAngleVariationDegrees,0,180))
            throw new ArgumentException("Invalid search leg distances or angular variation.");
        if(MaxSocialNeighbors is <1 or >10000 || !In(MaxSocialDistance,.001,10000) || !In(DesiredSocialProximity,0,10000))
            throw new ArgumentException("Invalid social neighbor count, distance or desired proximity.");
        return this;
    }
}

public sealed partial class ForagingController : IController<WorldObservation,EcosystemActorContext>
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
            animal.LastThreatPosition,animal.WanderLegsRemaining,animal.SearchHeadingRadians);

        // Request identity is persisted. Each calculation owns its generator and touches no world RNG.
        var seed=unchecked(observation.Seed*397 ^ animal.Id*7919 ^ (int)request.RequestId ^ (int)(request.RequestId>>32));
        var random=new DeterministicRandom(seed);
        var perceptionRange = animal.Perception?.Predators ?? 0;
        var ranges = ThreatRanges(settings, animal.Human is not null, perceptionRange);
        var threats = ThreatPositions(observation, animal, perceptionRange);
        var immediate = InImmediateDanger(animal.Position, threats, ranges.Escape);
        var critical = CriticalThreatNeed(settings, animal.Satiety, animal.MaxSatiety, animal.Hydration, animal.HydrationSettings.MaxHydration);
        var refuge = animal.BurrowId is not null || immediate || !critical
            ? ChooseBurrow(observation, animal, immediate, threats, request.RequestedAt) : null;
        if (refuge is not null) return ValueTask.FromResult<Decision<EcosystemActorContext>>(refuge);
        if(immediate || current.Kind==AnimalBehavior.Flee && !critical)
        {
            var flee=Flee(observation,animal,settings,current,threats,immediate,activity,request.RequestedAt,random);
            if(flee is not null) return ValueTask.FromResult<Decision<EcosystemActorContext>>(flee);
        }
        if(activity is ConsumeFoodActivity.ActivityName or DrinkActivity.ActivityName or "ConsumeFromInventory")
            return ValueTask.FromResult(Decision<EcosystemActorContext>.Keep());

        if(PreferWater(animal.Satiety,animal.HungerThreshold,animal.Hydration,animal.HydrationSettings.ThirstThreshold))
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(SeekWater(observation,animal,activity,settings,random));

        if(animal.Human is not null)
        {
            var humanDecision=ChooseHumanResources(observation,animal,activity,settings,current,random);
            if(humanDecision is not null)
                return ValueTask.FromResult<Decision<EcosystemActorContext>>(humanDecision);
        }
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
        if(animal.Human is not null)
        {
            if(current.Kind==AnimalBehavior.ReturnHome && activity=="MoveTo" &&
                animal.HomeSettlement is not null && current.TargetId==animal.HomeSettlement.Id &&
                current.Destination is Position homeDestination && animal.Position.DistanceTo(homeDestination)>1e-9)
                return ValueTask.FromResult<Decision<EcosystemActorContext>>(new AnimalDecision(null,current));
            var daily=animal.Human.DailyBehavior.Weights(observation.WorldTime?.Phase??DaylightPhase.Day);
            settings=settings with { RestWeight=daily.Rest, WanderWeight=daily.Wander, SocializeWeight=daily.Socialize };
        }
        var unexpired=current.ExpiresAt is double deadline && request.RequestedAt+1e-9<deadline;
        if(current.Kind==AnimalBehavior.Rest && unexpired && activity=="Rest")
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(new AnimalDecision(null,current));
        if (animal.Exhausted && threats.Length == 0)
        {
            var rest = settings.MinRestSeconds;
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Decision(
                AnimalBehaviorState.None with { Kind = AnimalBehavior.Rest }, new WaitRequest(rest, "Rest")) with { NewDurationSeconds = rest });
        }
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
        var homeWeight=HomeSeekingWeight(observation,animal);
        var total=restWeight+wanderWeight+socialWeight+homeWeight;
        if(total==0)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Decision(AnimalBehaviorState.None,new WaitRequest(observation.WaitDurationSeconds)));
        var selection=random.NextDouble()*total;
        if(selection<restWeight)
        {
            var duration=Sample(random,settings.MinRestSeconds,settings.MaxRestSeconds);
            var sheltered = RestInAvailableShelter(observation, animal, duration);
            if (sheltered is not null) return ValueTask.FromResult<Decision<EcosystemActorContext>>(sheltered);
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Decision(
                new(AnimalBehavior.Rest,null,null,Array.Empty<int>(),null),new WaitRequest(duration,"Rest")) with { NewDurationSeconds=duration });
        }
        if(selection<restWeight+wanderWeight)
        {
            var legs=settings.WanderExcursion is { } range ? random.NextInclusive(range.MinLegs,range.MaxLegs) : 1;
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(Wander(observation,animal,wanderSettings,random,legs));
        }
        if(selection>=restWeight+wanderWeight+socialWeight)
            return ValueTask.FromResult<Decision<EcosystemActorContext>>(ReturnHome(observation,animal,random));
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
        var source=observation.WaterSources.OrderBy(s=>ResourceTravelCost(observation,animal,s.Position)).ThenBy(s=>s.Id).FirstOrDefault();
        if(source is null)
            return RememberedWater(observation,animal) ??
                Search(observation,animal,activity,settings,random,AnimalBehavior.SearchForWater);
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
            .OrderBy(s=>ResourceTravelCost(observation,animal,s.Position)).ThenBy(s=>s.Id).FirstOrDefault();
        if(source is null)
        {
            if(observation.Predator is { } predator)
            {
                var prey=DetectedAnimals(observation,animal,DetectionKind.Prey)
                    .OrderBy(other=>animal.Position.DistanceTo(other.Position)).ThenBy(other=>other.Id).FirstOrDefault();
                if(prey is not null)
                {
                    var hunt=new AnimalBehaviorState(AnimalBehavior.Hunt,null,prey.Position,Array.Empty<int>(),null,prey.Id);
                    var pursuitMode = animal.Exhausted ? MovementMode.Forage : MovementMode.Run;
                    if(animal.Behavior==AnimalBehavior.Hunt && animal.BehaviorTargetId==prey.Id &&
                        (activity == "Attack" || activity == "MoveTo" && animal.CurrentActivity?.MovementMode == pursuitMode))
                        return new(null,hunt);
                    return animal.Position.DistanceTo(prey.Position)<=predator.AttackRange
                        ? Decision(hunt,new AttackRequest(prey.Id))
                        : Decision(hunt,new MoveToRequest(prey.Position,pursuitMode,predator.AttackRange,PreyId:prey.Id),new AttackRequest(prey.Id));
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

    public static (double Avoidance, double Escape) ThreatRanges(SpeciesDefinition species) =>
        ThreatRanges(species.Behavior, species.Human is not null, species.Perception.Predators);

    private static (double Avoidance, double Escape) ThreatRanges(AnimalBehaviorConfig settings, bool human, double perception)
    {
        var avoidance = Math.Min(perception, settings.ThreatAvoidanceDistance ?? (human ? 6 : perception));
        var immediate = Math.Min(avoidance, settings.ImmediateEscapeDistance ?? (human ? 2 : perception * (2d / 3)));
        return (avoidance, immediate);
    }

    internal static bool CriticalThreatNeed(AnimalBehaviorConfig settings, double satiety, double maxSatiety,
        double hydration, double maxHydration) =>
        satiety < settings.CriticalThreatNeedFraction * maxSatiety ||
        hydration < settings.CriticalThreatNeedFraction * maxHydration;

    internal static bool InImmediateDanger(Position origin, IReadOnlyList<Position> threats, double escapeRange) =>
        escapeRange > 0 && threats.Count != 0 && origin.DistanceTo(threats[0]) <= escapeRange;

    private static Position[] ThreatPositions(WorldObservation observation, AnimalState animal, double perception)
    {
        if (perception <= 0 || animal.DetectedEntities?.Any(detection => detection.Kind == DetectionKind.Predator) != true)
            return [];
        return DetectedAnimals(observation, animal, DetectionKind.Predator)
            .Select(other => (other.Id, other.Position, Distance: animal.Position.DistanceTo(other.Position)))
            .Where(other => other.Distance <= perception)
            .OrderBy(other => other.Distance).ThenBy(other => other.Id)
            .Select(other => other.Position).ToArray();
    }

    private static double ResourceTravelCost(WorldObservation observation, AnimalState animal, Position destination) =>
        animal.Position.DistanceTo(destination) + ThreatTravelPenalty(observation, animal, destination);

    private static double ThreatTravelPenalty(WorldObservation observation, AnimalState animal, Position destination)
    {
        var settings = observation.BehaviorBySpecies[animal.Species];
        if (CriticalThreatNeed(settings, animal.Satiety, animal.MaxSatiety, animal.Hydration, animal.HydrationSettings.MaxHydration))
            return 0;
        var perception = animal.Perception?.Predators ?? 0;
        var avoidance = ThreatRanges(settings, animal.Human is not null, perception).Avoidance;
        var origin = animal.Position;
        double penalty = 0;
        foreach (var threat in ThreatPositions(observation, animal, perception))
        {
            var endDistance = destination.DistanceTo(threat);
            var nearest = DistanceToSegment(threat, origin, destination);
            // Reward leaving the vicinity. Charge for approaching a threat on the way or at the destination.
            penalty += 4 * Math.Max(0, avoidance - endDistance) +
                2 * Math.Max(0, Math.Min(avoidance, origin.DistanceTo(threat)) - nearest);
        }
        return penalty;
    }

    private static double DistanceToSegment(Position point, Position origin, Position destination)
    {
        var dx = destination.X - origin.X;
        var dy = destination.Y - origin.Y;
        var lengthSquared = dx * dx + dy * dy;
        if (lengthSquared <= 1e-12) return point.DistanceTo(origin);
        var fraction = Math.Clamp(((point.X - origin.X) * dx + (point.Y - origin.Y) * dy) / lengthSquared, 0, 1);
        return point.DistanceTo(new Position(origin.X + fraction * dx, origin.Y + fraction * dy));
    }

    private static Position SaferTravelDestination(WorldObservation observation, AnimalState animal, Position preferred,
        Func<double, Position> alternativeAt)
    {
        var best = preferred;
        var penalty = ThreatTravelPenalty(observation, animal, preferred);
        if (penalty <= 0) return best;
        foreach (var angle in new[] { Math.PI / 3, -Math.PI / 3, 2 * Math.PI / 3, -2 * Math.PI / 3, Math.PI })
        {
            var alternative = alternativeAt(angle);
            if (alternative.DistanceTo(animal.Position) < .05) continue;
            var alternativePenalty = ThreatTravelPenalty(observation, animal, alternative);
            if (alternativePenalty >= penalty) continue;
            best = alternative;
            penalty = alternativePenalty;
            if (penalty <= 0) break;
        }
        return best;
    }

    private static AnimalDecision Search(WorldObservation observation,AnimalState animal,string? activity,
        AnimalBehaviorConfig settings,DeterministicRandom random,AnimalBehavior intention=AnimalBehavior.SearchForFood)
    {
        var origin=animal.Position;
        var continuing=animal.Behavior==intention;
        if(continuing && activity=="MoveTo" && animal.BehaviorDestination is Position existing && origin.DistanceTo(existing)>1e-9)
            return new(null,new(intention,null,existing,Array.Empty<int>(),null,
                SearchHeadingRadians:animal.SearchHeadingRadians??Heading(origin,existing)));

        var heading=continuing && animal.SearchHeadingRadians is double previous
            ? Math.IEEERemainder(previous+AngleDeviation(random,settings.SearchAngleVariationDegrees),Math.Tau)
            : Sample(random,-Math.PI,Math.PI);
        var distance=Sample(random,settings.MinSearchLegDistance,settings.MaxSearchLegDistance);
        var bounds=observation.Bounds;
        var maximum=RayDistance(bounds,origin,heading);
        if(maximum<settings.MinSearchLegDistance)
        {
            // Turn toward the farthest corner when the current heading would create a short edge leg.
            var inward=FarthestCorner(bounds,origin);
            heading=Heading(origin,inward);
            maximum=origin.DistanceTo(inward);
        }
        var target=bounds.Clamp(AlongHeading(origin,heading,Math.Min(distance,maximum)));
        target=SaferTravelDestination(observation,animal,target, angle =>
            bounds.Clamp(AlongHeading(origin,heading+angle,Math.Min(distance,RayDistance(bounds,origin,heading+angle)))));
        if (target != origin) heading=Heading(origin,target);
        return Decision(new(intention,null,target,Array.Empty<int>(),null,SearchHeadingRadians:heading),
            new MoveToRequest(target,MovementMode.Forage));
    }

    private static AnimalDecision? Flee(WorldObservation observation,AnimalState animal,AnimalBehaviorConfig settings,
        AnimalBehaviorState current,Position[] positions,bool immediate,string? activity,double now,DeterministicRandom random)
    {
        var continuing=current.Kind==AnimalBehavior.Flee && current.FleeUntil is not null;
        var moving=continuing && animal.CurrentActivity?.MovementMode==MovementMode.Flee && activity=="MoveTo";
        if(!immediate)
            return continuing && (now+1e-9<current.FleeUntil || moving && (!animal.Exhausted || positions.Length > 0))
                ? new(null,current) : null;

        var desired=EscapeDistance(settings,animal.Perception?.Predators ?? 0);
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
        if(canMove && settings.FleeAngleVariationDegrees>0)
        {
            var heading=Heading(animal.Position,destination)+AngleDeviation(random,settings.FleeAngleVariationDegrees);
            var bounds=observation.Bounds;
            var distance=Math.Min(desired,RayDistance(bounds,animal.Position,heading));
            var varied=bounds.Clamp(AlongHeading(animal.Position,heading,distance));
            if(Clearance(varied,positions)>=Math.Min(desired,Clearance(destination,positions)) &&
                Clearance(varied,positions)>Clearance(animal.Position,positions)+.05)
                destination=LimitEscapeDistance(animal.Position,varied,positions,desired);
        }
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

        return bestClearance<=current+.05 ? origin : LimitEscapeDistance(origin,best,threats,desired);

        void Consider(Position candidate)
        {
            var clearance=Clearance(candidate,threats);
            if(clearance<=bestClearance+1e-9) return;
            best=candidate;
            bestClearance=clearance;
        }
    }

    private static Position LimitEscapeDistance(Position origin,Position destination,IReadOnlyList<Position> threats,double desired)
    {
        if(Clearance(destination,threats)<=desired) return destination;
        var shortDistance=0d;
        var safeDistance=origin.DistanceTo(destination);
        for(var step=0;step<24;step++)
        {
            var distance=(shortDistance+safeDistance)/2;
            if(Clearance(origin.MoveTowards(destination,distance),threats)>=desired) safeDistance=distance;
            else shortDistance=distance;
        }
        return origin.MoveTowards(destination,safeDistance);
    }

    private static AnimalDecision Wander(WorldObservation observation,AnimalState animal,AnimalBehaviorConfig settings,
        DeterministicRandom random,int legs)
    {
        var target=WanderDestination(observation.Bounds,animal.Position,settings,random);
        var origin = animal.Position;
        var heading = Heading(origin, target);
        var distance = origin.DistanceTo(target);
        target=SaferTravelDestination(observation,animal,target, angle =>
        {
            var length = Math.Min(distance, RayDistance(observation.Bounds, origin, heading+angle));
            return length >= settings.MinWanderDistance
                ? observation.Bounds.Clamp(AlongHeading(origin, heading+angle, length))
                : target;
        });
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

    private static double Heading(Position origin,Position target) => Math.Atan2(target.Y-origin.Y,target.X-origin.X);

    private static Position AlongHeading(Position origin,double heading,double distance) =>
        new(origin.X+Math.Cos(heading)*distance,origin.Y+Math.Sin(heading)*distance);

    private static double RayDistance(WorldBounds bounds,Position origin,double heading)
    {
        var x=Math.Cos(heading);
        var y=Math.Sin(heading);
        var limitX=x>0?(bounds.Width-origin.X)/x:x<0?-origin.X/x:double.PositiveInfinity;
        var limitY=y>0?(bounds.Height-origin.Y)/y:y<0?-origin.Y/y:double.PositiveInfinity;
        return Math.Min(limitX,limitY);
    }

    private static double AngleDeviation(DeterministicRandom random,double maxDegrees) =>
        Sample(random,-maxDegrees,maxDegrees)*Math.PI/180;

    private static double Sample(DeterministicRandom random,double minimum,double maximum) => minimum+random.NextDouble()*(maximum-minimum);
    private static double SampleRadius(DeterministicRandom random,double minimum,double maximum) =>
        Math.Sqrt(minimum*minimum+random.NextDouble()*(maximum*maximum-minimum*minimum));
    private static AnimalDecision Decision(AnimalBehaviorState behavior,params ActivityRequest<EcosystemActorContext>[] plan) =>
        new(Array.AsReadOnly(plan),behavior) { PreserveRunningActivity=ConsumeFoodActivity.ActivityName };
}
