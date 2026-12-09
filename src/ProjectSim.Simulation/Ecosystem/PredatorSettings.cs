namespace ProjectSim.Ecosystem;

public sealed record PerceptionConfig
{
    public double PlantFood { get; init; } = 10;
    public double SameSpecies { get; init; } = 8;
    public double Predators { get; init; } = 9;
    public double Prey { get; init; }
    public double Carcasses { get; init; }

    public void Validate()
    {
        double[] ranges = [PlantFood, SameSpecies, Predators, Prey, Carcasses];
        if(ranges.Any(value => !double.IsFinite(value) || value < 0 || value > 10000))
            throw new ArgumentException("Perception distances must be finite and between zero and 10000 meters.");
    }
}

public sealed record PredatorConfig
{
    public IReadOnlyList<string> PreySpecies { get; init; } = Array.AsReadOnly(new[] { "Species A", "Species B" });
    public double IncreasedWanderingThreshold { get; init; } = 230;
    public double? OpportunisticScavengingThreshold { get; init; }
    internal double ScavengingThreshold(double hungerThreshold) => OpportunisticScavengingThreshold ?? hungerThreshold;

    public double AttackRange { get; init; } = 1;
    public double AttackRecoverySeconds { get; init; } = 2;
    public double AttackSuccessProbability { get; init; } = .6;

    public void Validate(SpeciesDefinition species, IReadOnlyList<SpeciesDefinition> definitions)
    {
        if(PreySpecies is null || PreySpecies.Count == 0 || PreySpecies.Distinct(StringComparer.Ordinal).Count() != PreySpecies.Count ||
            PreySpecies.Any(name => name == species.Name || !definitions.Any(other => other.Name == name)))
            throw new ArgumentException("Predator prey must identify distinct other species in the world.");
        if(!species.CompatibleFoodTypes.Contains(FoodType.Meat) ||
            !double.IsFinite(IncreasedWanderingThreshold) || IncreasedWanderingThreshold < 0 || IncreasedWanderingThreshold > species.MaxSatiety ||
            (OpportunisticScavengingThreshold is double scavenging &&
                (!double.IsFinite(scavenging) || scavenging < 0 || scavenging > species.MaxSatiety)) ||
            !double.IsFinite(AttackRange) || AttackRange < 0 || AttackRange > 10000 ||
            !double.IsFinite(AttackRecoverySeconds) || AttackRecoverySeconds <= 0 || AttackRecoverySeconds > 1000000 ||
            !double.IsFinite(AttackSuccessProbability) || AttackSuccessProbability < 0 || AttackSuccessProbability > 1)
            throw new ArgumentException("Invalid predator diet, hunger threshold or attack settings.");
    }
}

public sealed record CarcassConfig
{
    public int MeatUnits { get; init; } = 6;
    public double PredationMeatMultiplier { get; init; } = 1;
    public double OldAgeMeatMultiplier { get; init; } = .75;
    public double DehydrationMeatMultiplier { get; init; } = .75;
    public double StarvationMeatMultiplier { get; init; } = .4;
    public double DecaySeconds { get; init; } = 3600;
    public double EnergyPerUnit { get; init; } = 90;
    public double HydrationPerUnit { get; init; } = 15;
    public double ConsumptionDurationSeconds { get; init; } = 5;
    public double InteractionRange { get; init; } = 1;

    public void Validate()
    {
        double[] multipliers = [PredationMeatMultiplier, OldAgeMeatMultiplier, DehydrationMeatMultiplier, StarvationMeatMultiplier];
        if(multipliers.Any(value => !double.IsFinite(value) || value <= 0 || value > 100) || MeatUnits is < 1 or > 100000 || !double.IsFinite(DecaySeconds) || DecaySeconds <= 0 || DecaySeconds > 1000000 ||
            !double.IsFinite(HydrationPerUnit) || HydrationPerUnit < 0 || HydrationPerUnit > 1000000 ||
            !double.IsFinite(EnergyPerUnit) || EnergyPerUnit <= 0 || EnergyPerUnit > 1000000 ||
            !double.IsFinite(ConsumptionDurationSeconds) || ConsumptionDurationSeconds < 0 || ConsumptionDurationSeconds > 1000000 ||
            !double.IsFinite(InteractionRange) || InteractionRange < 0 || InteractionRange > 10000)
            throw new ArgumentException("Invalid carcass meat, lifetime or consumption settings.");
    }
}

public static class PredatorSettings
{
    public static SpeciesDefinition SpeciesC => new()
    {
        Name = "Species C", InitialPopulation = 0,
        MovementSpeed = .55, BasalEnergyPerSecond = .025, MovementEnergyPerMeter = .04,
        MaxSatiety = 300, InitialSatiety = 250, HungerThreshold = 150,
        CompatibleFoodTypes = [FoodType.Meat],
        MinimumReproductiveAgeSeconds = 3 * 86400, ReproductionCooldownSeconds = 5 * 86400,
        ReproductionSatietyThreshold = 260, ReproductionEnergyCost = 150, OffspringInitialSatiety = 140,
        MaximumLifespanSeconds = 10 * 86400, DecisionIntervalSeconds = 1,
        Predator = new() { OpportunisticScavengingThreshold = 210 },
        Perception = new() { PlantFood = 0, SameSpecies = 8, Predators = 0, Prey = 10, Carcasses = 15 },
        MovementModes = new() { Run = new(3, 1.8, 1.5) },
        Hydration = new() { BasalWaterPerSecond = .0225, WaterPerMeter = .055, DetectionRange = 17 },
        Behavior = new()
        {
            RestWeight = 90, WanderWeight = 10, SocializeWeight = 0,
            MinRestSeconds = 120, MaxRestSeconds = 300,
            MinWanderDistance = 2, MaxWanderDistance = 8, WanderExcursion = new(10, 25, 3, 6),
            MinSocializeSeconds = 60, MaxSocializeSeconds = 180,
            MaxSocialNeighbors = 2, MaxSocialDistance = 8, DesiredSocialProximity = 3
        }
    };
}
