using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;
using ProjectSim.Mechanisms;

internal static class SpatialMemoryTests
{
    private static EcosystemConfig Config => new()
    {
        Width = 60, Height = 50, TickSeconds = .5, IndividualVariation = 0,
        Sources = [new() { Position = new(5, 5), Capacity = 2, InitialFood = 2 }],
        MaterialSources =
        [
            new() { Resource = FoodType.Wood, Position = new(6, 5) },
            new() { Resource = FoodType.RootVegetableSeed, Position = new(6, 6), ReplenishmentSeconds = 7200 },
            new() { Resource = FoodType.Stone, Position = new(50, 20) }
        ],
        Agriculture = new(),
        WaterSources = [new() { Position = new(5, 5), DrinkingDurationSeconds = 1 }],
        Species =
        [
            new()
            {
                Name = "Human", InitialPopulation = 2, InitialSatiety = 75, HungerThreshold = 55,
                MaximumLifespanSeconds = 10000, MovementSpeed = 4,
                BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0, ReproductionEnabled = false,
                ThreatSpecies = [], Perception = new() { PlantFood = 3 },
                Human = new()
                {
                    DesiredFoodReserve = 0,
                    DailyBehavior = new() { Day = new(1, 0, 0, 0), Night = new(1, 0, 0, 0), Dusk = new(1, 0, 0, 0) }
                },
                Hydration = new() { BasalWaterPerSecond = 0, WaterPerMeter = 0, DetectionRange = 3 },
                Behavior = new() { MinRestSeconds = 5, MaxRestSeconds = 5 }
            }
        ]
    };

    public static async Task AcquiresAndRevalidates()
    {
        using var initial = new EcosystemSimulation(Config, [new(5, 5), new(7, 5)]);
        var saved = initial.CaptureCheckpoint();
        var observerId = saved.Animals[0].Id;
        Check(initial.ObserveForAnimal(observerId).Animals.Single(animal => animal.Id == observerId).SpatialMemory is { Count: 0 },
            "Reading an individual observation populated its memory before a decision");
        using var world = EcosystemSimulation.RestoreCheckpoint(saved with
        {
            Animals = [saved.Animals[0], saved.Animals[1] with { Inventory = new(new() { [FoodType.Apple] = 2 }) }]
        });
        world.RemoveAnimal(saved.Animals[1].Id);
        await world.StepAsync();
        var learned = world.CaptureCheckpoint();
        var observer = learned.Animals.Single();
        var waterId = learned.WaterSources!.Single().Id;
        var droppedId = learned.Storages!.Single().Id;
        Check(observer.SpatialMemory is { Length: 5 } memory &&
            memory.Select(record => record.Category).Distinct().Count() == 5 &&
            memory.Single(record => record.EntityId == droppedId).LastObservedAvailability == 2,
            "Memory failed to capture local water, food, material, seeds and drops, or included remote stone");

        using var thirsty = EcosystemSimulation.RestoreCheckpoint(ForRemoteNeed(learned, hydration: 5));
        Check(thirsty.ObserveForAnimal(observerId).WaterSources.Count == 0, "Test water was already visible");
        await thirsty.StepAsync();
        var traveling = thirsty.CaptureCheckpoint();
        Check(traveling.Animals.Single().MemoryDestination?.EntityId == waterId &&
            traveling.Animals.Single().Actor.Plan.Current?.Request is MoveToCheckpoint { SourceId: null },
            "Thirst did not use an independently remembered destination");

        var json = JsonSerializer.Serialize(traveling);
        using var resumed = EcosystemSimulation.RestoreCheckpoint(JsonSerializer.Deserialize<EcosystemCheckpoint>(json)!);
        Check(resumed.CaptureCheckpoint().Animals.Single().MemoryDestination?.EntityId == waterId,
            "Restoring a partially completed trip lost its memory destination");
        for (var tick = 0; tick < 30 && resumed.Statistics.CompletedDrinks == 0; tick++)
            await resumed.StepAsync();
        Check(resumed.Statistics.CompletedDrinks == 1 && resumed.CaptureCheckpoint().Animals.Single().MemoryDestination is null,
            "The remembered water visit did not revalidate and lead to an ordinary drink");
        Check(resumed.InspectIndividual(observerId)?.Lifetime.Survival is { MemoryDestinations: 1, MemorySuccesses: 1, MemoryMisses: 0 },
            "Repeated decisions on a single remembered route overcounted its destinations or outcomes");

        // A drop can disappear between observations. The saved view remains stale until
        // the human reaches detection range of the last observed position.
        using var hungry = EcosystemSimulation.RestoreCheckpoint(ForRemoteNeed(learned, satiety: 10) with { Storages = [] });
        await hungry.StepAsync();
        Check(hungry.CaptureCheckpoint().Animals.Single() is { MemoryDestination.EntityId: var firstTarget, SpatialMemory: var stale } &&
            firstTarget == droppedId && stale!.Single(record => record.EntityId == droppedId).LastObservedAvailability == 2,
            "A dropped container disappeared from memory before its last location came into perception");
        for (var tick = 0; tick < 40 && hungry.CaptureCheckpoint().Animals.Single().SpatialMemory!.Any(record => record.EntityId == droppedId); tick++)
            await hungry.StepAsync();
        Check(hungry.CaptureCheckpoint().Animals.Single().SpatialMemory!.All(record => record.EntityId != droppedId) &&
            hungry.Animals.Single().Position.DistanceTo(new(7, 5)) <= 3,
            "A missing remembered drop was not invalidated when its old location became visible");
        for (var tick = 0; tick < 30 && hungry.ResourceTotals.Consumed == 0; tick++)
            await hungry.StepAsync();
        Check(hungry.ResourceTotals.Consumed == 1, "The human failed to move on to available food after a missing drop");
        Check(hungry.InspectIndividual(observerId)?.Lifetime.Survival is { MemoryMisses: 1 },
            "A missing drop did not contribute exactly one unsuccessful remembered visit");
    }

    private static EcosystemCheckpoint ForRemoteNeed(EcosystemCheckpoint saved, double? hydration = null, double? satiety = null)
    {
        var observer = saved.Animals.Single();
        return saved with
        {
            Animals = [observer with
            {
                Position = new(20, 5), Hydration = hydration ?? observer.Hydration, Satiety = satiety ?? observer.Satiety,
                Behavior = AnimalBehaviorState.None,
                Actor = observer.Actor with { Plan = new(PlanStatus.Idle, true, null, []) }
            }]
        };
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
