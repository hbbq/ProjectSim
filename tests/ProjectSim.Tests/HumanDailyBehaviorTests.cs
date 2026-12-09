using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class HumanDailyBehaviorTests
{
    private static HumanDailyBehaviorConfig HomeSeeking => new()
    {
        Day=new(1,0,0,1000000), Dusk=new(1,0,0,1000000), Night=new(1,0,0,1000000),
        NightResourceActivityProbability=0
    };

    private static EcosystemConfig Config => new()
    {
        Width=20, Height=20, IndividualVariation=0, TickSeconds=.5, Sources=[],
        Settlements=[new() { Name="Home", Position=new(1,1), Radius=4 }],
        Species=[new()
        {
            Name="Human", InitialPopulation=1, InitialSatiety=160, MaxSatiety=200, HungerThreshold=120,
            MovementSpeed=2, BasalEnergyPerSecond=0, MovementEnergyPerMeter=0,
            ReproductionEnabled=false, DecisionIntervalSeconds=.5, CompatibleFoodTypes=[FoodType.Apple],
            Human=new() { DesiredFoodReserve=0, DailyBehavior=HomeSeeking },
            Hydration=new() { BasalWaterPerSecond=0, WaterPerMeter=0 }
        }]
    };

    public static async Task ReturnAndInterruptions()
    {
        using var initial=new EcosystemSimulation(Config,[new(18,18)]);
        var saved=initial.CaptureCheckpoint();
        var settlement=saved.Settlements!.Single();
        saved=saved with { Animals=[saved.Animals.Single() with
        {
            HomeSettlementId=settlement.Id, AwayFromHomeSince=0
        }] };
        using var world=EcosystemSimulation.RestoreCheckpoint(saved);
        var id=world.Animals.Single().Id;
        var observation=world.ObserveForAnimal(id);
        var self=observation.Animals.Single();
        Check(self.HomeSettlement?.Id==settlement.Id && self.DistanceFromHome>20,
            "A distant human did not retain explicit knowledge of home");
        var decision=await Choose(observation,self);
        Check(decision.Behavior.Kind==AnimalBehavior.ReturnHome && decision.Plan is [MoveToRequest],
            "An eligible human did not choose ReturnHome");
        var target=decision.Behavior.Destination!.Value;
        Check(world.Bounds.Contains(target) && target.DistanceTo(new(1,1))<=4,
            "ReturnHome destination escaped the settlement or world bounds");
        var moving=self with { Behavior=AnimalBehavior.ReturnHome, BehaviorDestination=target,
            BehaviorTargetId=settlement.Id, HasPlan=true, Activity="MoveTo" };
        var retained=await Choose(observation,moving);
        Check(retained.Plan is null && retained.Behavior.Destination==target,
            "An ordinary decision changed the ReturnHome destination");
        var hungry=await Choose(observation,moving with { Satiety=10 });
        Check(hungry.Behavior.Kind==AnimalBehavior.SearchForFood,"Hunger failed to interrupt ReturnHome");
        var thirsty=await Choose(observation,moving with { Hydration=1 });
        Check(thirsty.Behavior.Kind==AnimalBehavior.SearchForWater,"Thirst failed to interrupt ReturnHome");
        var predator=self with { Id=id+1000, X=17, Y=18, Human=null };
        var threatened=moving with { DetectedEntities=[new(predator.Id,DetectionKind.Predator)] };
        var flee=await Choose(observation with { Animals=[self,predator] },threatened);
        Check(flee.Behavior.Kind==AnimalBehavior.Flee,"A predator failed to interrupt ReturnHome");

        await world.StepAsync();
        var active=world.CaptureCheckpoint();
        using var resumed=EcosystemSimulation.RestoreCheckpoint(active);
        var restored=resumed.ObserveForAnimal(id).Animals.Single();
        Check(restored.Behavior==AnimalBehavior.ReturnHome &&
            restored.BehaviorDestination==world.ObserveForAnimal(id).Animals.Single().BehaviorDestination,
            "An active ReturnHome destination failed to survive restore");
        for(var step=0;step<100;step++) await resumed.StepAsync();
        var arrived=resumed.ObserveForAnimal(id).Animals.Single();
        Check(arrived.IsAtHome && arrived.Behavior!=AnimalBehavior.ReturnHome,
            "ReturnHome failed to complete and allow leisure after arrival");
        var atHome=await Choose(observation, self with { X=1, Y=1, IsAtHome=true });
        Check(atHome.Behavior.Kind==AnimalBehavior.Rest,"A human already at home repeatedly selected ReturnHome");
        var invalid=await Choose(observation,self with { HomeSettlement=null, HomeSettlementId=int.MaxValue });
        Check(invalid.Behavior.Kind==AnimalBehavior.Rest,"A missing home reference prevented ordinary leisure");
    }

    public static async Task DailyWeightsAndResources()
    {
        var settings=new HumanDailyBehaviorConfig();
        Check(settings.Weights(DaylightPhase.Dusk).ReturnHome>settings.Weights(DaylightPhase.Day).ReturnHome &&
            settings.Weights(DaylightPhase.Night).ReturnHome>settings.Weights(DaylightPhase.Dusk).ReturnHome &&
            settings.Weights(DaylightPhase.Night).Rest>settings.Weights(DaylightPhase.Day).Rest,
            "Daily weights failed to increase evening home seeking and nighttime resting");
        Check(settings.Weights(DaylightPhase.Dawn)==settings.Day,"Dawn failed to reuse daytime weights");
        using var world=new EcosystemSimulation(Config with
        {
            Species=[Config.Species.Single() with { Human=new()
            {
                DesiredFoodReserve=3, DailyBehavior=HomeSeeking with
                {
                    Day=new(1,0,0,0), Dusk=new(1,0,0,0), Night=new(1,0,0,0)
                }
            } }],
            Sources=[new() { Position=new(18,18), InitialFood=2, Capacity=2 }]
        },[new(18,18)]);
        var observation=world.ObserveForAnimal(world.Animals.Single().Id);
        var self=observation.Animals.Single();
        var day=observation with { WorldTime=world.WorldTime with { Phase=DaylightPhase.Day } };
        var gather=await Choose(day,self);
        Check(gather.Behavior.Kind==AnimalBehavior.Gather,"Daytime reserve maintenance failed");
        var night=day with { WorldTime=world.WorldTime with { Phase=DaylightPhase.Night } };
        var leisure=await Choose(night,self);
        Check(leisure.Behavior.Kind==AnimalBehavior.Rest,"Optional nighttime reserve gathering ignored its probability");
        var hungry=await Choose(night,self with { Satiety=10 });
        Check(hungry.Behavior.Kind==AnimalBehavior.Gather,"Nighttime resource suppression blocked hunger");
        var ongoing=await Choose(night,self with
        {
            Behavior=AnimalBehavior.Gather, BehaviorTargetId=observation.Sources.Single().Id,
            TargetSourceId=observation.Sources.Single().Id, HasPlan=true, Activity="MoveTo"
        });
        Check(ongoing.Plan is null && ongoing.Behavior.Kind==AnimalBehavior.Gather,
            "Nighttime probability was rerolled for an ongoing resource errand");
    }

    private static async Task<AnimalDecision> Choose(WorldObservation observation,AnimalState self) =>
        (AnimalDecision)await new ForagingController().DecideAsync(observation with
        {
            Animals=observation.Animals.Where(animal=>animal.Id!=self.Id).Append(self).ToArray()
        },new DecisionRequestInfo(1,self.Id,1,0,0,DecisionTimingPolicy.Synchronous),default);

    private static void Check(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException(message);
    }
}
