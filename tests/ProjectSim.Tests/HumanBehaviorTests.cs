using System.Collections.ObjectModel;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class HumanBehaviorTests
{
    private static SpeciesDefinition Human => new()
    {
        Name="Human", InitialPopulation=1, MaxSatiety=200, InitialSatiety=160, HungerThreshold=120,
        BasalEnergyPerSecond=0, MovementEnergyPerMeter=0, ReproductionEnabled=false,
        CompatibleFoodTypes=[FoodType.Apple,FoodType.Berry], Human=new() { DailyBehavior=Daily }, ThreatSpecies=[],
        Hydration=new() { BasalWaterPerSecond=0, WaterPerMeter=0 },
        Behavior=new() { RestWeight=1, WanderWeight=0, SocializeWeight=0, MinRestSeconds=60, MaxRestSeconds=60 }
    };

    private static HumanDailyBehaviorConfig Daily => new()
    {
        Day=new(1,0,0,0), Dusk=new(1,0,0,0), Night=new(1,0,0,0), NightResourceActivityProbability=1
    };

    private static EcosystemConfig Config => new()
    {
        Width=60, Height=60, IndividualVariation=0, Species=[Human],
        Sources=[new() { Position=new(20,20), InitialFood=5, Capacity=5 }],
        WaterSources=[new() { Position=new(20,20) }]
    };

    public static async Task NeedsAndReserves()
    {
        using var world=new EcosystemSimulation(Config,[new(20,20)]);
        var observation=world.ObserveForAnimal(world.Animals[0].Id);
        var self=observation.Animals.Single();
        var hungry=self with { Satiety=50, Inventory=Inventory(1) };
        var meal=await Choose(observation,hungry);
        Check(meal.Behavior.Kind==AnimalBehavior.ConsumeInventory && meal.Plan is [ConsumeFromInventoryRequest],
            "A hungry human did not consume carried food first");
        var thirsty=hungry with { Hydration=5 };
        var drink=await Choose(observation,thirsty);
        Check(drink.Behavior.Kind==AnimalBehavior.SeekWater && drink.Plan is [DrinkRequest],
            "Human did not use normalized water urgency before eating");
        var gather=await Choose(observation,self with { Inventory=Inventory(0) });
        Check(gather.Behavior.Kind==AnimalBehavior.Gather && gather.Plan is [GatherRequest],
            "A fed human did not gather toward the personal reserve");
        var reserve=await Choose(observation,self with { Inventory=Inventory(3) });
        Check(reserve.Behavior.Kind==AnimalBehavior.Rest && reserve.Plan is [WaitRequest],
            "A human with its desired reserve continued gathering");
        var resting=self with
        {
            Inventory=Inventory(1), Behavior=AnimalBehavior.Rest, BehaviorExpiresAt=60,
            HasPlan=true, Activity="Rest", CurrentActivity=new("Rest","Running",1,60,1d/60,null,null,null)
        };
        var continuing=await Choose(observation,resting);
        Check(continuing.Behavior.Kind==AnimalBehavior.Rest && continuing.Plan is null,
            "Reserve replenishment interrupted an active rest");
        var urgent=await Choose(observation,resting with { Satiety=50 });
        Check(urgent.Behavior.Kind==AnimalBehavior.ConsumeInventory && urgent.Plan is [ConsumeFromInventoryRequest],
            "Hunger did not interrupt a lower-priority rest");
    }

    public static async Task StorageErrandsAndKnowledge()
    {
        var config=Config with
        {
            Species=[Human with { Human=new() { DesignatedStorageIndex=0, SharedStorageTarget=6, DailyBehavior=Daily } }],
            Sources=[], Storages=[new() { Position=new(21,20) }]
        };
        using var world=new EcosystemSimulation(config,[new(20,20)]);
        var observation=world.ObserveForAnimal(world.Animals[0].Id);
        var self=observation.Animals.Single();
        var storage=observation.Containers!.Single() with { Inventory=Inventory(5,50) };
        observation=observation with { Containers=[storage] };
        var withdrawal=await Choose(observation,self);
        Check(withdrawal.Behavior.Kind==AnimalBehavior.Withdraw &&
            withdrawal.Plan is [WithdrawRequest { Quantity:3 }],"Withdrawal exceeded the desired reserve");
        var deposit=await Choose(observation,self with { Inventory=Inventory(5) });
        Check(deposit.Behavior.Kind==AnimalBehavior.Deposit &&
            deposit.Plan is [DepositRequest { Quantity:1 }],"Deposit failed to respect the shared storage target");
        var stocked=observation with { Containers=[storage with { Inventory=Inventory(6,50) }] };
        var leisure=await Choose(stocked,self with { Inventory=Inventory(3) });
        Check(leisure.Behavior.Kind==AnimalBehavior.Rest,"Stocked human and storage did not leave time for leisure");
        var far=self with { X=50, Y=50, Satiety=50 };
        var hidden=await Choose(observation with { Containers=[] },far);
        Check(hidden.Behavior.Kind==AnimalBehavior.Withdraw && hidden.Plan is [MoveToRequest],
            "Known storage location was not usable without disclosing its contents");
        var searching=await Choose(observation with { Containers=[] },far with
        {
            Behavior=AnimalBehavior.SearchForFood, BehaviorDestination=new(55,50), SearchHeadingRadians=0,
            HasPlan=true, Activity="MoveTo"
        });
        Check(searching.Behavior.Kind==AnimalBehavior.SearchForFood && searching.Plan is null,
            "An ongoing food search returned to known empty storage after leaving its detection range");
        var reserveSearch=await Choose(observation with { Containers=[] },far with { Satiety=160 });
        Check(reserveSearch.Behavior.Kind==AnimalBehavior.SearchForFood,
            "Maintaining reserves repeatedly returned to storage with unknown contents");
    }

    public static async Task AsynchronousStorageExcursion()
    {
        var config=Config with
        {
            DecisionPolicy=DecisionTimingPolicy.Asynchronous, RequireAsynchronousDecisions=true,
            Species=[Human with { Human=new() { DesignatedStorageIndex=0, SharedStorageTarget=2, DailyBehavior=Daily } }],
            Storages=[new() { Position=new(26,20) }]
        };
        using var initial=new EcosystemSimulation(config,[new(20,20)]);
        var saved=initial.CaptureCheckpoint();
        var person=saved.Animals.Single();
        saved=saved with { Animals=[person with
        {
            Inventory=new(new Dictionary<FoodType,int> { [FoodType.Apple]=3 }),
            Behavior=new(AnimalBehavior.GatherForStorage,null,new(20,20),Array.Empty<int>(),null,saved.Sources[0].Id)
        }] };
        using var world=EcosystemSimulation.RestoreCheckpoint(saved);
        for(var step=0;step<300 && world.ResourceTotals.Deposited==0;step++)
        {
            await world.StepAsync();
            await Task.Yield();
        }
        Check(world.ResourceTotals.Gathered==2 && world.ResourceTotals.Deposited==2,
            "An asynchronous gathering excursion failed to finish with one bounded surplus deposit");
        Check(world.Animals.Single().Inventory!.Quantity(FoodType.Apple)==3 &&
            world.ObserveContainers().Single().Inventory.Quantities[FoodType.Apple]==2,
            "A storage excursion consumed the personal reserve or lost gathered resources");
        for(var step=0;step<30;step++) { await world.StepAsync(); await Task.Yield(); }
        Check(world.Animals.Single().Behavior.Kind==AnimalBehavior.Rest && world.ResourceTotals.Withdrawn==0,
            "A completed gathering excursion did not allow leisure or entered a deposit-withdraw loop");
    }
    public static async Task IndependentThreatRelationship()
    {
        var human=Human with { ThreatSpecies=["Species C"] };
        var prey=Human with { Name="Species A", Human=null, InitialPopulation=0, ThreatSpecies=null };
        var predator=PredatorSettings.SpeciesC with { InitialPopulation=1, Predator=new() { PreySpecies=["Species A"] } };
        using var world=new EcosystemSimulation(Config with { Sources=[], WaterSources=[], Carcass=new(),
            Species=[human,prey,predator] },[new(20,20),new(22,20)]);
        var person=world.Animals.Single(animal=>animal.Species.Human is not null);
        var hunter=world.Animals.Single(animal=>animal.Species.Predator is not null);
        var observation=world.ObserveForAnimal(person.Id);
        Check(observation.Animals.Single(animal=>animal.Id==person.Id).DetectedEntities!
            .Any(entity=>entity.Id==hunter.Id && entity.Kind==DetectionKind.Predator),
            "Human did not perceive its independently configured threat");
        var flee=await Choose(observation,observation.Animals.Single(animal=>animal.Id==person.Id));
        Check(flee.Behavior.Kind==AnimalBehavior.Flee && flee.Plan is [MoveToRequest { Mode:MovementMode.Flee }],
            "Human did not flee from the configured predator threat");
        Check(!world.ObserveForAnimal(hunter.Id).Animals.Any(animal=>animal.Id==person.Id),
            "Predator perceived a living human as eligible prey");
    }

    private static InventoryState Inventory(int apples,int capacity=10) =>
        new(capacity,apples,capacity-apples,new ReadOnlyDictionary<FoodType,int>(
            apples==0?new Dictionary<FoodType,int>():new Dictionary<FoodType,int> { [FoodType.Apple]=apples }),[FoodType.Apple,FoodType.Berry]);

    private static async Task<AnimalDecision> Choose(WorldObservation observation,AnimalState self)
    {
        var request=new DecisionRequestInfo(1,self.Id,1,0,0,DecisionTimingPolicy.Synchronous);
        return (AnimalDecision)await new ForagingController().DecideAsync(observation with
        {
            Animals=observation.Animals.Where(animal=>animal.Id!=self.Id).Append(self).ToArray()
        },request,default);
    }

    private static void Check(bool condition,string message)
    {
        if(!condition) throw new InvalidOperationException(message);
    }
}
