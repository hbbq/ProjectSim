using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;

internal static class BurrowTests
{
    private static EcosystemConfig Config(int residents = 1, bool withPredator = false) => new()
    {
        Width = 60,
        Height = 50,
        TickSeconds = .5,
        IndividualVariation = 0,
        Sources = [],
        Carcass = new(),
        Burrows = [new(new Position(10, 10), Capacity: 1), new(new Position(45, 10))],
        Species =
        [
            new()
            {
                Name = BurrowConfig.ResidentSpecies, InitialPopulation = residents, MovementSpeed = 1,
                InitialSatiety = 80, BasalEnergyPerSecond = .2, ReproductionEnabled = false, DecisionIntervalSeconds = .5,
                Perception = new() { Predators = 10 },
                Behavior = new() { RestWeight = 100, WanderWeight = 0, SocializeWeight = 0 },
                Hydration = new() { BasalWaterPerSecond = .2 }
            },
            PredatorSettings.SpeciesC with
            {
                InitialPopulation = withPredator ? 1 : 0, InitialSatiety = 100, ReproductionEnabled = false,
                Predator = PredatorSettings.SpeciesC.Predator! with
                {
                    PreySpecies = [BurrowConfig.ResidentSpecies], AttackSuccessProbability = 1
                }
            }
        ]
    };

    public static async Task EscapeAndAttackProtection()
    {
        using var world = new EcosystemSimulation(Config(withPredator: true), [new(7, 10), new(4, 10)]);
        var prey = world.Animals[0];
        var hunter = world.Animals[1];
        var refuge = world.ObserveBurrows()[0];
        Check(world.ObserveForAnimal(prey.Id).Burrows!.Select(b => b.Id).SequenceEqual([refuge.Id]),
            "Local perception did not reveal exactly the nearby burrow");
        Check(world.ObserveForAnimal(hunter.Id).Burrows is null, "Predator saw Species B refuge data");
        world.AssignPlan(hunter.Id, new WaitRequest(100));
        await world.StepAsync();
        Check(prey.BurrowId is null && world.Observe().Animals[0].Behavior == AnimalBehavior.BurrowRefuge,
            "Threatened animal must approach without entering remotely");
        using var approaching = Restore(world);
        await Step(approaching, 7);
        Check(approaching.Animals[0].BurrowId == refuge.Id, "A saved approach lost its queued entry activity");
        await Step(world, 7);
        Check(prey.BurrowId == refuge.Id && prey.Position.DistanceTo(refuge.Position) <= refuge.InteractionRange,
            "Threatened animal did not physically enter the nearby refuge");
        Check(world.ObserveBurrows()[0].Totals is { Entries: 1, Attempts: 1, OccupiedSeconds: > 0 },
            "Burrow totals did not distinguish an escape attempt and subsequent occupancy");
        Check(world.ObserveForAnimal(hunter.Id).Animals.All(a => a.Id != prey.Id), "Hidden prey were still visible");
        using var attack = Restore(world);
        attack.AssignPlan(hunter.Id, new MoveToRequest(prey.Position, MovementMode.Forage), new AttackRequest(prey.Id),
            new WaitRequest(10));
        await Step(attack, 25);
        Check(attack.Statistics.SuccessfulAttacks == 0 && attack.Animals.Any(a => a.Id == prey.Id),
            "A predator struck a hidden occupant");
        Check(attack.ObserveBurrows()[0].OccupantIds!.SequenceEqual([prey.Id]), "Occupancy did not survive checkpoint and JSON");
        var restoredPrey = attack.Animals.Single(a => a.Id == prey.Id);
        Check(restoredPrey.Satiety < prey.Satiety && restoredPrey.Hydration < prey.Hydration, "Refuge suppressed ordinary needs");
        attack.RemoveAnimal(hunter.Id);
        await Step(attack, 55);
        Check(restoredPrey.BurrowId is null && attack.ObserveBurrows()[0].Totals.Exits == 1, "The occupant did not leave");
        attack.AssignPlan(prey.Id, new EnterBurrowRequest(refuge.Id), new WaitRequest(20));
        await Step(attack, 2);
        Check(restoredPrey.BurrowId is null, "The animal immediately reentered its refuge");
    }

    public static async Task CapacityMemoryAndRemoval()
    {
        using var world = new EcosystemSimulation(Config(2), [new(9.5, 10), new(10.5, 10)]);
        var first = world.Animals[0].Id;
        var second = world.Animals[1].Id;
        var refuge = world.ObserveBurrows()[0].Id;
        await world.StepAsync();
        world.AssignPlan(first, new EnterBurrowRequest(world.ObserveBurrows()[1].Id));
        await world.StepAsync();
        Check(world.Animals[0].BurrowId is null, "Remote entry was accepted");
        world.AssignPlan(first, new EnterBurrowRequest(refuge), new WaitRequest(100));
        world.AssignPlan(second, new EnterBurrowRequest(refuge), new WaitRequest(100));
        await world.StepAsync();
        Check(world.ObserveBurrows()[0].OccupantIds!.SequenceEqual([first]), "Burrow capacity or actor order failed");
        world.RemoveAnimal(first);
        Check(world.ObserveBurrows()[0].OccupantIds!.Count == 0, "Removing an occupant retained its slot");

        var learned = world.CaptureCheckpoint();
        using var away = EcosystemSimulation.RestoreCheckpoint(learned with
        {
            Animals = learned.Animals.Select(a => a with { Position = new(25, 10) }).ToArray()
        });
        Check(away.ObserveForAnimal(second).Burrows is [BurrowState { OccupantIds: null } remembered] && remembered.Id == refuge,
            "The animal must retain a location without current occupancy information or unknown burrows");
        world.AssignPlan(second, new EnterBurrowRequest(refuge), new WaitRequest(100));
        await world.StepAsync();
        var occupied = world.CaptureCheckpoint();
        using var dying = EcosystemSimulation.RestoreCheckpoint(occupied with
        {
            Animals = occupied.Animals.Select(a => a with { Satiety = .02 }).ToArray()
        });
        await dying.StepAsync();
        Check(dying.Statistics.StarvationDeaths == 1 && dying.ObserveBurrows()[0].OccupantIds!.Count == 0,
            "Death inside a burrow failed to release its slot");
    }

    public static Task MigrationIntroducesEmptyBurrows()
    {
        using var original = new EcosystemSimulation(Config(2) with { Burrows = [] }, [new(9, 10), new(10, 10)]);
        var before = original.CaptureCheckpoint();
        var prepared = BurrowConfig.Introduce(before);
        using var restored = EcosystemSimulation.RestoreCheckpoint(prepared);
        Check(restored.Burrows.Count == 8 && restored.Burrows.All(b => b.Id > before.LastAllocatedEntityId &&
            b.Config is { Capacity: 3, DetectionRange: 12, InteractionRange: 1 } && restored.Bounds.Contains(b.Position)),
            "Migration did not add eight valid natural burrows with fresh identities");
        Check(restored.ObserveBurrows().All(b => b.OccupantIds!.Count == 0) &&
            restored.Animals.Select(a => a.Id).SequenceEqual(original.Animals.Select(a => a.Id)) &&
            prepared.Animals.SequenceEqual(before.Animals) && prepared.Tick == before.Tick && prepared.SimulatedSeconds == before.SimulatedSeconds,
            "Migration changed the existing individuals or upgrade boundary");
        return Task.CompletedTask;
    }

    private static EcosystemSimulation Restore(EcosystemSimulation world) => EcosystemSimulation.RestoreCheckpoint(
        JsonSerializer.Deserialize<EcosystemCheckpoint>(JsonSerializer.Serialize(world.CaptureCheckpoint()))!);

    private static async Task Step(EcosystemSimulation world, int ticks)
    {
        for (var tick = 0; tick < ticks; tick++) await world.StepAsync();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
}
