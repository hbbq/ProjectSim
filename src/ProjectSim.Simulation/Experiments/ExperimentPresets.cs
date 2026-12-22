using ProjectSim.Ecosystem;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.Experiments;

public sealed record ExperimentPreset(string Name,EcosystemConfig Config);
public static class ExperimentPresets
{
    internal static readonly SpeciesDefinition SpeciesA=new();
    internal static readonly SpeciesDefinition SpeciesB=new()
    {
        Hydration=new() { BasalWaterPerSecond=.020,WaterPerMeter=.04,DetectionRange=16 },
        Name="Species B",MovementSpeed=1.8,BasalEnergyPerSecond=.35,MovementEnergyPerMeter=.08,
        Perception=new() { PlantFood=12,SameSpecies=12,Predators=7 },
        Behavior=new() { FleeDistance=14,MinFleeSeconds=15 },
        MaxSatiety=140,InitialSatiety=110,HungerThreshold=115,CompatibleFoodTypes=[FoodType.Apple,FoodType.Berry],
        MinimumReproductiveAgeSeconds=45,ReproductionCooldownSeconds=55,ReproductionSatietyThreshold=100,
        ReproductionEnergyCost=45,OffspringInitialSatiety=40,MaximumLifespanSeconds=300,DecisionIntervalSeconds=1.5
    };
    private static FoodSourceConfig[] Sources(int apples,int berries,double interval,int initial=8) => Enumerable.Range(0,apples+berries).Select(i=>new FoodSourceConfig
    {
        Kind=i<apples?FoodSourceKind.AppleTree:FoodSourceKind.BerryBush,
        FoodType=i<apples?FoodType.Apple:FoodType.Berry,
        Position=new Position(5+(i%5)*7,5+(i/5)*7),InitialFood=initial,
        ProductionIntervalSeconds=interval,ProductionVariationSeconds=interval*.15,
        EnergyPerUnit=i<apples?24:18,ConsumptionDurationSeconds=i<apples?1:.7
    }).ToArray();
    private static EcosystemConfig Population(FoodSourceConfig[] sources) => new() {Sources=sources,Species=[SpeciesA,SpeciesB],WaterSources=[new() {Position=new(10,10)},new() {Position=new(30,22)}]};
    public static IReadOnlyList<ExperimentPreset> All { get; } = Array.AsReadOnly(new[]
    {
        new ExperimentPreset("The First Humans",ForeverWorldHumans.LabConfig),
        new ExperimentPreset("Abundant ecosystem",Population(Sources(10,5,1.5))),
        new ExperimentPreset("Limited ecosystem",Population(Sources(2,1,18,2))),
        new ExperimentPreset("Apple competition",Population(Sources(4,0,6,4))),
        new ExperimentPreset("Mixed food sources",Population(Sources(4,5,6,4))),
        new ExperimentPreset("Seasonal preparation",Population(Sources(3,3,24,8)) with
        {
            Species=[SpeciesA with {MaxSatiety=180,InitialSatiety=160,HungerThreshold=150,ReproductionSatietyThreshold=140},
                SpeciesB with {MaxSatiety=240,InitialSatiety=210,HungerThreshold=200,ReproductionSatietyThreshold=190}]
        }),
        new ExperimentPreset("Apple World",new EcosystemConfig
        {
            Experiment=ExperimentKind.AppleWorld,IndividualVariation=0,Sources=Sources(10,0,12,3),
            Species=[SpeciesA with {Name="Forager",InitialPopulation=3,MovementSpeed=2,BasalEnergyPerSecond=.5,MovementEnergyPerMeter=.2,
                MaxSatiety=100,InitialSatiety=70,HungerThreshold=75,ReproductionEnabled=false,MaximumLifespanSeconds=1000000,DecisionIntervalSeconds=2}]
        }),
        new ExperimentPreset("Asynchronous demonstration",new EcosystemConfig {Experiment=ExperimentKind.AppleWorld,DecisionPolicy=DecisionTimingPolicy.Asynchronous,DemoDecisionDelaySeconds=2,Sources=Sources(5,0,4),Species=[SpeciesA with {InitialPopulation=3,ReproductionEnabled=false}]}),
        new ExperimentPreset("Scheduled demonstration",new EcosystemConfig {Experiment=ExperimentKind.AppleWorld,DecisionPolicy=DecisionTimingPolicy.Scheduled,DemoDecisionDelaySeconds=3,DecisionLatencySeconds=1,Sources=Sources(5,0,4),Species=[SpeciesA with {InitialPopulation=3,ReproductionEnabled=false}]}),
        new ExperimentPreset("Synchronous demonstration",new EcosystemConfig {Experiment=ExperimentKind.AppleWorld,DecisionPolicy=DecisionTimingPolicy.Synchronous,DemoDecisionDelaySeconds=2,Sources=Sources(5,0,4),Species=[SpeciesA with {InitialPopulation=3,ReproductionEnabled=false}]}),
        new ExperimentPreset("Predators and perception",Population(Sources(6,4,30,4)) with
        {
            Width=64,Height=48,Carcass=new(),
            WaterSources=[new() {Position=new(10,10)},new() {Position=new(48,8)},new() {Position=new(18,36)},new() {Position=new(52,32)}],
            Species=[SpeciesA with { MovementSpeed=.62,BasalEnergyPerSecond=.105,MaximumLifespanSeconds=172800,
                MinimumReproductiveAgeSeconds=64800,ReproductionCooldownSeconds=115200,Behavior=ForeverWorldPreset.BehaviorFor("Species A") },
                SpeciesB with { MovementSpeed=.4,BasalEnergyPerSecond=.075,MaximumLifespanSeconds=259200,
                    MinimumReproductiveAgeSeconds=97200,ReproductionCooldownSeconds=172800,Behavior=ForeverWorldPreset.BehaviorFor("Species B") },
                PredatorSettings.SpeciesC with { InitialPopulation=1,InitialSatiety=140 }],
            Spawners=[new() { Species="Species C",Position=new(56,40),SpawnRadius=4,MinimumPopulation=1,DecisionIntervalSeconds=30 }]
        }),
        new ExperimentPreset("The First Builders",ForeverWorldBuilders.LabConfig),
        new ExperimentPreset("The First Farmers",ForeverWorldAgriculture.LabConfig),
        new ExperimentPreset("Ecological Recovery",EcologicalRecovery.LabConfig)
    });
    public static ExperimentPreset Default => All[4];
}
