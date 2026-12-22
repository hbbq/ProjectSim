using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.Ecosystem;

[JsonConverter(typeof(JsonStringEnumConverter<ExperimentKind>))]
public enum ExperimentKind { AppleWorld, PopulationDynamics }
[JsonConverter(typeof(JsonStringEnumConverter<FoodType>))]
public enum FoodType { Apple, Berry, Meat, Wood, Stone, StoneAxe, RootVegetable, RootVegetableSeed }
[JsonConverter(typeof(JsonStringEnumConverter<FoodSourceKind>))]
public enum FoodSourceKind { AppleTree, BerryBush, Carcass }

public sealed record FoodSourceConfig
{
    public FoodSourceKind Kind { get; init; } = FoodSourceKind.AppleTree;
    public FoodType FoodType { get; init; } = FoodType.Apple;
    public Position Position { get; init; } = new(10,10);
    public int InitialFood { get; init; } = 8;
    public int Capacity { get; init; } = 12;
    public double ProductionIntervalSeconds { get; init; } = 3;
    public double ProductionVariationSeconds { get; init; } = .5;
    public double EnergyPerUnit { get; init; } = 24;
    private double? hydrationPerUnit;
    public double HydrationPerUnit
    {
        get => hydrationPerUnit ?? FoodType switch { FoodType.Berry => 12, FoodType.Meat => 15, _ => 8 };
        init => hydrationPerUnit = value;
    }
    public double ConsumptionDurationSeconds { get; init; } = 1;
    public double InteractionRange { get; init; } = 1;
}
public sealed record SpeciesDefinition
{
    public string Name { get; init; } = "Species A";
    public int InitialPopulation { get; init; } = 6;
    public double MovementSpeed { get; init; } = 3;
    public double BasalEnergyPerSecond { get; init; } = .65;
    public double MovementEnergyPerMeter { get; init; } = .15;
    public double MaxSatiety { get; init; } = 90;
    public double InitialSatiety { get; init; } = 70;
    public double HungerThreshold { get; init; } = 75;
    public FoodType[] CompatibleFoodTypes { get; init; } = [FoodType.Apple];
    public double MinimumReproductiveAgeSeconds { get; init; } = 24;
    public double ReproductionCooldownSeconds { get; init; } = 30;
    public double ReproductionSatietyThreshold { get; init; } = 65;
    public double ReproductionEnergyCost { get; init; } = 30;
    public double OffspringInitialSatiety { get; init; } = 25;
    public double MaximumLifespanSeconds { get; init; } = 180;
    public double DecisionIntervalSeconds { get; init; } = 1;
    public bool ReproductionEnabled { get; init; } = true;
    public AnimalBehaviorConfig Behavior { get; init; } = new();
    public MovementModeConfig MovementModes { get; init; } = new();
    public PerceptionConfig Perception { get; init; } = new();
    public int? CarcassMeatUnits { get; init; }
    public PredatorConfig? Predator { get; init; }
    public EnduranceConfig Endurance { get; init; } = new();
    public HydrationConfig Hydration { get; init; } = new();
    public HumanConfig? Human { get; init; }
    public string[]? ThreatSpecies { get; init; }
}
public sealed record EcosystemConfig
{
    public ExperimentKind Experiment { get; init; } = ExperimentKind.PopulationDynamics;
    public int Seed { get; init; } = 42;
    public double Width { get; init; } = 40;
    public double Height { get; init; } = 30;
    public double TickSeconds { get; init; } = .1;
    public int PopulationLimit { get; init; } = 300;
    public double HistoryIntervalSeconds { get; init; } = 1;
    public int HistoryCapacity { get; init; } = 2000;
    public double WaitDurationSeconds { get; init; } = 1;
    public DecisionTimingPolicy DecisionPolicy { get; init; } = DecisionTimingPolicy.Synchronous;
    public bool RequireAsynchronousDecisions { get; init; }
    public double DecisionLatencySeconds { get; init; } = 1;
    public double DemoDecisionDelaySeconds { get; init; }
    public double DecisionTimeoutWallSeconds { get; init; } = 30;
    public double IndividualVariation { get; init; } = .08;
    public FoodSourceConfig[] Sources { get; init; } = [new()];
    public SpeciesDefinition[] Species { get; init; } = [new()];
    public SpawnerConfig[] Spawners { get; init; } = [];
    public BurrowConfig[] Burrows { get; init; } = [];
    public CarcassConfig? Carcass { get; init; }
    public WaterSourceConfig[] WaterSources { get; init; } = [];
    public StorageConfig[] Storages { get; init; } = [];
    public MaterialSourceConfig[] MaterialSources { get; init; } = [];
    public AgricultureConfig? Agriculture { get; init; }
    public SettlementConfig[] Settlements { get; init; } = [];
    public WellConfig? Wells { get; init; }
    public WorldClockConfig DayNight { get; init; } = new();
    public IndividualDiagnosticsConfig Diagnostics { get; init; } = new();
    public DecisionSettings DecisionSettings(SpeciesDefinition species) => new(DecisionPolicy,species.DecisionIntervalSeconds,DecisionLatencySeconds,DecisionTimeoutWallSeconds);
    public EcosystemConfig Validate()
    {
        static bool In(double x,double min,double max=1000000) => double.IsFinite(x) && x>=min && x<=max;
        static void Check(bool value,string message) { if(!value) throw new ArgumentException(message); }
        Check(Enum.IsDefined(Experiment),"Unknown experiment.");
        Check(In(Width,1,10000)&&In(Height,1,10000)&&In(TickSeconds,.001,60),"Invalid world dimensions or tick duration.");
        Check(PopulationLimit is >=1 and <=10000 && HistoryCapacity is >=2 and <=10000 && In(HistoryIntervalSeconds,.001),"Invalid population or history limits.");
        Check(In(WaitDurationSeconds,.001)&&In(IndividualVariation,0,.5)&&In(DemoDecisionDelaySeconds,0,120),"Invalid activity duration, variation or demo delay.");
        ValidateActorSettings(new(DecisionPolicy,1,DecisionLatencySeconds,DecisionTimeoutWallSeconds));
        Check(Sources is not null && Sources.Length<=500 && Sources.All(s=>s is not null),"At most 500 sources are supported.");
        Check(Species is not null && Species.Length is >=1 and <=16 && Species.All(s=>s is not null),"Define 1..16 species.");
        Check(Spawners is not null && Spawners.Length<=500 && Spawners.All(s=>s is not null),"At most 500 spawners are supported.");
        var bounds=new WorldBounds(Width,Height);
        Check(Burrows is not null && Burrows.Length <= 500 && Burrows.All(burrow => burrow is not null && burrow.IsValid(bounds)), "Invalid natural burrows.");
        Carcass?.Validate();
        Diagnostics.Validate();
        Agriculture?.Validate();
        Wells?.Validate();
        Check(WaterSources is not null && WaterSources.Length <= 500 && WaterSources.All(source => source is not null), "At most 500 water sources are supported.");
        foreach (var source in WaterSources!) source.Validate(bounds);
        Check(Storages is not null && Storages.Length <= 500 && Storages.All(storage => storage is not null &&
            bounds.Contains(storage.Position) && storage.Capacity is >= 1 and <= 100000 &&
            In(storage.InteractionRange, .001, 10000) && storage.AcceptedTypes is { Length: > 0 } &&
            storage.AcceptedTypes.All(Enum.IsDefined) &&
            (storage.AcceptanceLimits is null || storage.AcceptanceLimits.All(pair =>
                storage.AcceptedTypes.Contains(pair.Key) && pair.Value >= 0 && pair.Value <= storage.Capacity))),
            "Invalid storage configuration.");
        Check(MaterialSources is not null && MaterialSources.Length <= 500 && MaterialSources.All(source => source is not null &&
            (source.Resource.IsMaterial() || Agriculture?.Crop.SeedResource == source.Resource) && bounds.Contains(source.Position) && source.Capacity is >= 1 and <= 100000 &&
            In(source.GatherDurationSeconds, .001) && In(source.InteractionRange, .001, 10000) &&
            (source.ReplenishmentSeconds is null || In(source.ReplenishmentSeconds.Value, .001))), "Invalid material sources.");
        Check(DayNight is not null, "Missing day/night clock settings.");
        DayNight!.Validate();
        Check(Settlements is not null && Settlements.All(settlement => settlement is not null &&
            !string.IsNullOrWhiteSpace(settlement.Name) && settlement.Name.Length <= 80 &&
            bounds.Contains(settlement.Position) && In(settlement.Radius, .001, 10000) &&
            settlement.AssociatedStorageIndexes is { } indexes && indexes.Distinct().Count() == indexes.Length &&
            indexes.All(index => index >= 0 && index < Storages!.Length)), "Invalid settlement configuration.");
        foreach(var s in Sources!)
        {
            Check(s.Kind is FoodSourceKind.AppleTree or FoodSourceKind.BerryBush && s.FoodType is FoodType.Apple or FoodType.Berry && bounds.Contains(s.Position),"Invalid plant source type or position.");
            Check(s.Capacity is >=1 and <=100000 && s.InitialFood>=0 && s.InitialFood<=s.Capacity,"Food must fit source capacity.");
            Check(In(s.ProductionIntervalSeconds,.001)&&In(s.ProductionVariationSeconds,0)&&s.ProductionVariationSeconds<s.ProductionIntervalSeconds,"Production variation must be smaller than the positive interval.");
            Check(In(s.HydrationPerUnit,0)&&In(s.EnergyPerUnit,0)&&In(s.ConsumptionDurationSeconds,0)&&In(s.InteractionRange,0,10000),"Invalid food energy, duration or interaction range.");
        }
        var definitions=Species!;
        Check(definitions.Select(s=>s.Name).Distinct(StringComparer.Ordinal).Count()==definitions.Length,"Species names must be unique.");
        Check(definitions.Sum(s=>(long)s.InitialPopulation)<=PopulationLimit,"Initial population exceeds safety limit.");
        if (definitions.Any(s => s.Human is not null))
            foreach (var group in Sources!.GroupBy(source => source.FoodType))
                Check(group.Select(source => (source.EnergyPerUnit, source.HydrationPerUnit, source.ConsumptionDurationSeconds))
                    .Distinct().Count() == 1, $"Stored {group.Key} must have consistent nutrition and meal duration.");
        foreach(var s in definitions)
        {
            Check(s.CarcassMeatUnits is null or >= 1 and <= 100000, "Invalid species carcass meat amount.");
            Check(!string.IsNullOrWhiteSpace(s.Name)&&s.Name.Length<=80&&s.InitialPopulation>=0,"Invalid species name or population.");
            Check(In(s.MovementSpeed,0,10000)&&In(s.BasalEnergyPerSecond,0)&&In(s.MovementEnergyPerMeter,0),"Invalid movement or energy costs.");
            Check(In(s.MaxSatiety,.001)&&In(s.InitialSatiety,0,s.MaxSatiety)&&In(s.HungerThreshold,0,s.MaxSatiety),"Invalid species satiety.");
            Check(s.CompatibleFoodTypes is not null&&s.CompatibleFoodTypes.All(type => type.IsFood()),"Invalid compatible food types.");
            Check(In(s.MinimumReproductiveAgeSeconds,0)&&In(s.ReproductionCooldownSeconds,.001)&&In(s.ReproductionSatietyThreshold,0,s.MaxSatiety),"Invalid reproduction age, cooldown or threshold.");
            Check(In(s.ReproductionEnergyCost,0,s.MaxSatiety)&&In(s.OffspringInitialSatiety,.001,s.MaxSatiety)&&s.ReproductionEnergyCost>=s.OffspringInitialSatiety,"Reproduction cost must cover offspring satiety.");
            Check(In(s.MaximumLifespanSeconds, .001, 100 * 365 * 86400.0), "Invalid maximum lifespan.");
            Check(s.ThreatSpecies is null || s.ThreatSpecies.All(name =>
                definitions.Any(other => other.Name == name && other.Name != s.Name)), "Invalid perceived threat species.");
            if (s.Human is { } human)
                Check(human.InventoryCapacity is >= 1 and <= 100000 &&
                    human.DesiredFoodReserve >= 0 && human.DesiredFoodReserve <= human.InventoryCapacity &&
                    human.SharedStorageTarget >= 0 && human.DesignatedStorageIndex is null or >= 0 &&
                    (human.DesignatedStorageIndex is not int storageIndex || storageIndex < Storages!.Length) &&
                    In(human.GatherDurationSeconds, .001) && In(human.BuilderPreference, 0, 1) && In(human.CraftAxePreference, 0, 1) && s.Predator is null &&
                    s.CompatibleFoodTypes!.All(type => type is FoodType.Apple or FoodType.Berry ||
                        Agriculture is not null && type == FoodType.RootVegetable),
                    "Invalid human inventory, food, storage reference or gathering duration.");
            if (s.Human is { } person)
            {
                Check(person.DailyBehavior is not null, "Missing human daily behavior settings.");
                person.DailyBehavior!.Validate();
            }
            Check(s.Behavior is not null,"Missing animal behavior settings.");
            s.Behavior!.Validate();
            Check(s.MovementModes is not null,"Missing movement mode settings.");
            s.MovementModes!.Validate();
            Check(s.Perception is not null,"Missing perception settings.");
            s.Perception!.Validate();
            Check(s.Hydration is not null, "Missing hydration settings.");
            s.Hydration!.Validate();
            Check(s.Endurance is not null, "Missing endurance settings.");
            s.Endurance!.Validate();
            if(s.Predator is { } predator)
            {
                predator.Validate(s,definitions);
                Check(Carcass is not null,"Predators require carcass settings.");
            }
            ValidateActorSettings(DecisionSettings(s));
        }
        foreach(var spawner in Spawners!)
        {
            Check(definitions.Any(s=>s.Name==spawner.Species && s.InitialSatiety>0),"Spawner species must exist and start with positive satiety.");
            Check(bounds.Contains(spawner.Position)&&In(spawner.SpawnRadius,0),"Invalid spawner position or radius.");
            Check(spawner.Regions is { Count: <= 64 } && spawner.Regions.All(bounds.Contains) &&
                In(spawner.PredatorClearance, 0), "Invalid spawn regions or predator clearance.");
            Check(spawner.MinimumPopulation>=0&&spawner.MinimumPopulation<=PopulationLimit,"Spawner minimum must fit the population limit.");
            Check(double.IsFinite(spawner.CooldownSeconds) && spawner.CooldownSeconds >= 0,
                "Spawner cooldown must be finite and nonnegative.");
            ValidateActorSettings(new(DecisionPolicy,spawner.DecisionIntervalSeconds,DecisionLatencySeconds,DecisionTimeoutWallSeconds));
        }
        return this;
    }
    public void ValidateActorSettings(DecisionSettings settings)
    {
        ValidateSettings(settings);
        if(RequireAsynchronousDecisions && settings.Policy!=DecisionTimingPolicy.Asynchronous)
            throw new ArgumentException("This world requires asynchronous decisions for every actor.");
    }
    public static void ValidateSettings(DecisionSettings settings)
    {
        if(!Enum.IsDefined(settings.Policy)||!double.IsFinite(settings.IntervalSeconds)||settings.IntervalSeconds<=0||settings.IntervalSeconds>1000000
            ||!double.IsFinite(settings.LatencySeconds)||settings.LatencySeconds<0||settings.LatencySeconds>1000000
            ||!double.IsFinite(settings.TimeoutWallSeconds)||settings.TimeoutWallSeconds<=0||settings.TimeoutWallSeconds>300)
            throw new ArgumentException("Decision interval must be positive, latency nonnegative, and wall timeout 0..300 seconds (exclusive zero).");
    }
}
