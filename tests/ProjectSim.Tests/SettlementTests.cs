using System.Text.Json;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;

internal static class SettlementTests
{
    public static Task ClockPhases()
    {
        var clock = new WorldClockConfig();
        Check(clock.At(0) == new WorldTime(1, 0, 0, DaylightPhase.Night, 1));
        foreach (var (hour, before, after) in new[]
        {
            (5, DaylightPhase.Night, DaylightPhase.Dawn),
            (7, DaylightPhase.Dawn, DaylightPhase.Day),
            (18, DaylightPhase.Day, DaylightPhase.Dusk),
            (20, DaylightPhase.Dusk, DaylightPhase.Night)
        })
        {
            var boundary = hour * 3600;
            Check(clock.At(boundary - .1).Phase == before && clock.At(boundary).Phase == after);
            Check(Math.Abs(clock.At(boundary - .1).Darkness - clock.At(boundary).Darkness) < .001);
        }
        Check(clock.At(86400 + 6 * 3600) == new WorldTime(2, 21600, .25, DaylightPhase.Dawn, .5));
        Check(clock.At(19 * 3600).Darkness == .5);

        var shortDay = clock with { DayLengthSeconds = 120, DawnHour = 4, DayHour = 8 };
        Check(shortDay.At(150) == new WorldTime(2, 21600, .25, DaylightPhase.Dawn, .5));
        return Task.CompletedTask;
    }

    public static async Task HomesAndPersistence()
    {
        var config = new EcosystemConfig
        {
            IndividualVariation = 0, TickSeconds = .5, Sources = [],
            DayNight = new() { DayLengthSeconds = 24 },
            Settlements = [new() { Name = "Home", Position = new(3, 3), Radius = 2, AssociatedStorageIndexes = [0] }],
            Storages = [new() { Position = new(3, 3) }],
            Spawners = [new() { Species = "Human", Position = new(25, 25), HomeSettlementIndex = 0 }],
            Species = [new()
            {
                Name = "Human", InitialPopulation = 0, Human = new() { DesiredFoodReserve = 0 },
                MinimumReproductiveAgeSeconds = .5, ReproductionCooldownSeconds = 200,
                ReproductionSatietyThreshold = 55, HungerThreshold = 10,
                MovementSpeed = 0, BasalEnergyPerSecond = 0
            }]
        };
        using var world = new EcosystemSimulation(config);
        await world.StepAsync();
        await world.StepAsync();
        var parent = world.Animals.Single(animal => animal.Origin == AnimalOrigin.Spawned);
        var child = world.Animals.Single(animal => animal.Origin == AnimalOrigin.NaturalBirth);
        var settlement = world.ObserveSettlements().Single();
        Check(parent.HomeSettlementId == settlement.Id && child.HomeSettlementId == settlement.Id);
        Check(settlement.InhabitantIds.Count == 2 && settlement.InhabitantsAtHomeIds.Count == 0 &&
            settlement.AssociatedEntityIds.Single() == world.ObserveContainers().Single().Id);
        Check(world.ObserveSpawners().Single().HomeSettlementId == settlement.Id);

        var json = JsonSerializer.Serialize(world.CaptureCheckpoint());
        var checkpoint = JsonSerializer.Deserialize<EcosystemCheckpoint>(json)!;
        using var restored = EcosystemSimulation.RestoreCheckpoint(checkpoint);
        var self = restored.ObserveForAnimal(parent.Id).Animals.Single(animal => animal.Id == parent.Id);
        Check(restored.WorldTime == world.WorldTime && self.HomeSettlement?.Position == new Position(3, 3) &&
            self.SecondsAwayFromHome > 0 && !self.IsAtHome);
        Check(restored.ObserveForAnimal(parent.Id).Animals.Single(animal => animal.Id == child.Id).HomeSettlement is null);
        Check(restored.ObserveSettlements().Single().AssociatedEntityIds.SequenceEqual(settlement.AssociatedEntityIds));
        using var missing = EcosystemSimulation.RestoreCheckpoint(checkpoint with
        {
            Animals = checkpoint.Animals.Select(animal => animal with { HomeSettlementId = int.MaxValue }).ToArray()
        });
        Check(missing.Animals.All(animal => animal.HomeSettlementId is null));
        await missing.StepAsync();
    }

    private static void Check(bool condition, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(condition))] string? expression = null)
    {
        if (!condition) throw new InvalidOperationException(expression);
    }
}
