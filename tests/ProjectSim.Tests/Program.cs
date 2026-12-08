using System.Text.Json;
using ProjectSim.AppleWorld;
using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;

var tests = new (string Name, Action Run)[] {
    ("Seeded deterministic trajectories", Determinism), ("Different seeds diverge", SeedDivergence),
    ("Exact apple production intervals", ProductionIntervals), ("Seeded interval variation", ProductionVariation),
    ("Capacity and scheduling while full", ProductionCapacity), ("Basal satiety depletion", Depletion),
    ("Eating recovery and maximum", Recovery), ("Movement speed and actual-distance cost", Movement),
    ("Picking distance and availability", Picking), ("Actor and target compatibility", Compatibility),
    ("Shared decisions and final-apple competition", Competition), ("Death stops activity and consumption", Death),
    ("Controller actor spoofing rejected", Spoofing), ("World boundaries", Boundaries),
    ("Invalid configurations rejected", InvalidConfig), ("Pause, pump, step and reset", Session)
};
var failures = 0;
foreach (var (name, run) in tests) {
    try { run(); Console.WriteLine($"PASS {name}"); }
    catch (Exception ex) { failures++; Console.Error.WriteLine($"FAIL {name}: {ex}"); }
}
Console.WriteLine($"{tests.Length - failures}/{tests.Length} tests passed.");
return failures == 0 ? 0 : 1;

static AppleWorldConfig Config() => new() { TreeCount = 0, AnimalCount = 0, InitialApples = 0,
    ProductionVariationTicks = 0, BasalEnergyPerSecond = 0, MovementEnergyPerMeter = 0 };
static AppleWorldSimulation Idle(AppleWorldConfig config, IReadOnlyList<Position>? trees = null, IReadOnlyList<Position>? animals = null) {
    var sim = new AppleWorldSimulation(config, trees, animals);
    foreach (var a in sim.Animals) sim.SetController(a.Id, new Controller((_, id) => new RestAction(id)));
    return sim;
}
static string Snapshot(AppleWorldSimulation s) => JsonSerializer.Serialize(new { s.Clock.Tick, State = s.Observe(), s.History, s.Events });
static void Determinism() {
    var config = Config() with { TreeCount = 12, AnimalCount = 5, InitialApples = 2, ProductionVariationTicks = 3, BasalEnergyPerSecond = 0.1, MovementEnergyPerMeter = 0.2 };
    var a = new AppleWorldSimulation(config); var b = new AppleWorldSimulation(config);
    Equal(Snapshot(a), Snapshot(b));
    for (var i = 0; i < 150; i++) { a.Step(); b.Step(); Equal(Snapshot(a), Snapshot(b)); }
}
static void SeedDivergence() {
    var c = Config() with { TreeCount = 10, AnimalCount = 4 };
    Check(Snapshot(new(c)) != Snapshot(new(c with { Seed = c.Seed + 1 })));
}
static void ProductionIntervals() {
    var s = Idle(Config() with { TreeCount = 1, ProductionIntervalTicks = 3 }, [new(5, 5)]);
    s.Step(); s.Step(); Equal(0, s.TotalApples); s.Step(); Equal(1, s.TotalApples);
    s.Step(); s.Step(); Equal(1, s.TotalApples); s.Step(); Equal(2, s.TotalApples);
}
static void ProductionVariation() {
    var s = Idle(Config() with { TreeCount = 1, AppleCapacity = 1000, ProductionIntervalTicks = 10, ProductionVariationTicks = 3 }, [new(5, 5)]);
    var t = s.Trees[0]; var intervals = new HashSet<long>();
    Check(t.NextProductionTick is >= 7 and <= 13);
    while (t.Apples < 30) {
        var previous = t.NextProductionTick; s.Step();
        if (previous == t.NextProductionTick) continue;
        var interval = t.NextProductionTick - previous;
        Check(interval is >= 7 and <= 13); intervals.Add(interval);
    }
    Check(intervals.Count > 1);
}
static void ProductionCapacity() {
    var s = Idle(Config() with { TreeCount = 1, InitialApples = 1, AppleCapacity = 1, ProductionIntervalTicks = 2 }, [new(5, 5)]);
    for (var i = 0; i < 12; i++) { s.Step(); Equal(1, s.TotalApples); }
    Check(s.Trees[0].NextProductionTick > s.Clock.Tick);
}
static void Depletion() {
    var s = Idle(Config() with { AnimalCount = 1, TickSeconds = 0.5, InitialSatiety = 20, BasalEnergyPerSecond = 3 }, animals: [new(5, 5)]);
    s.Step(); Near(18.5, s.Animals[0].Satiety); s.Step(); Near(17, s.Animals[0].Satiety);
}
static void Recovery() {
    var s = Idle(Config() with { TreeCount = 1, AnimalCount = 1, InitialApples = 2, InitialSatiety = 60 }, [new(5, 5)], [new(5, 5)]);
    var a = s.Animals[0]; var t = s.Trees[0];
    Check(s.TryExecute(new PickAppleAction(a.Id, t.Id)).Success); Near(85, a.Satiety);
    Check(s.TryExecute(new PickAppleAction(a.Id, t.Id)).Success); Near(100, a.Satiety); Equal(0, t.Apples);
}
static void Movement() {
    var s = Idle(Config() with { AnimalCount = 1, InitialSatiety = 100, AnimalSpeed = 2, MovementEnergyPerMeter = 2 }, animals: [new(5, 5)]);
    var a = s.Animals[0];
    Check(s.TryExecute(new MoveAction(a.Id, new(15, 5))).Success); Near(7, a.Position.X); Near(5, a.Position.Y); Near(96, a.Satiety);
    Check(s.TryExecute(new MoveAction(a.Id, new(8, 5))).Success); Near(8, a.Position.X); Near(94, a.Satiety);
    Check(s.TryExecute(new MoveAction(a.Id, a.Position)).Success); Near(94, a.Satiety);
    var lethal = Idle(Config() with { AnimalCount = 1, InitialSatiety = 1, MovementEnergyPerMeter = 2 }, animals: [new(5, 5)]);
    Check(lethal.TryExecute(new MoveAction(lethal.Animals[0].Id, new(6, 5))).Success);
    Check(!lethal.Animals[0].IsAlive);
}
static void Picking() {
    var c = Config() with { TreeCount = 1, AnimalCount = 1, InitialApples = 1 };
    var s = Idle(c, [new(5, 5)], [new(6, 5)]);
    Check(s.TryExecute(new PickAppleAction(s.Animals[0].Id, s.Trees[0].Id)).Success);
    Check(!s.TryExecute(new PickAppleAction(s.Animals[0].Id, s.Trees[0].Id)).Success); Equal(0, s.TotalApples);
    var outside = Idle(c, [new(5, 5)], [new(6.0001, 5)]);
    Check(!outside.TryExecute(new PickAppleAction(outside.Animals[0].Id, outside.Trees[0].Id)).Success);
    Equal(1, outside.TotalApples); Near(c.InitialSatiety, outside.Animals[0].Satiety);
}
static void Compatibility() {
    var s = Idle(Config() with { TreeCount = 1, AnimalCount = 1, InitialApples = 1 }, [new(5, 5)], [new(5, 5)]);
    Check(!s.TryExecute(new PickAppleAction(s.Trees[0].Id, s.Trees[0].Id)).Success);
    Check(!s.TryExecute(new RestAction(int.MaxValue)).Success);
    Check(!s.TryExecute(new PickAppleAction(s.Animals[0].Id, int.MaxValue)).Success); Equal(1, s.TotalApples);
}
static void Competition() {
    var s = Idle(Config() with { TreeCount = 1, AnimalCount = 2, InitialApples = 1, InitialSatiety = 50, AppleEnergy = 20 }, [new(5, 5)], [new(5, 5), new(5, 5)]);
    var observed = new List<int>();
    foreach (var a in s.Animals) s.SetController(a.Id, new Controller((o, id) => { observed.Add(o.Trees[0].Apples); return new PickAppleAction(id, s.Trees[0].Id); }));
    s.Step(); Equal(2, observed.Count); Check(observed.All(x => x == 1)); Equal(0, s.TotalApples);
    Near(70, s.Animals[0].Satiety); Near(50, s.Animals[1].Satiety);
}
static void Death() {
    var s = Idle(Config() with { TreeCount = 1, AnimalCount = 1, InitialApples = 2, InitialSatiety = 1, BasalEnergyPerSecond = 2 }, [new(5, 5)], [new(5, 5)]);
    var a = s.Animals[0]; var decisions = 0;
    s.SetController(a.Id, new Controller((_, id) => { decisions++; return new PickAppleAction(id, s.Trees[0].Id); }));
    s.Step(); Check(!a.IsAlive); Near(0, a.Satiety); Equal(0, decisions); Equal(2, s.TotalApples);
    Check(!s.TryExecute(new RestAction(a.Id)).Success); Check(!s.TryExecute(new MoveAction(a.Id, new(6, 5))).Success);
    Check(!s.TryExecute(new PickAppleAction(a.Id, s.Trees[0].Id)).Success);
    s.Step(); Equal(0, decisions); Near(0, a.Satiety); Near(5, a.Position.X); Equal("Dead", a.Activity);
}
static void Spoofing() {
    var s = Idle(Config() with { TreeCount = 1, AnimalCount = 2, InitialApples = 1, InitialSatiety = 50 }, [new(5, 5)], [new(5, 5), new(5, 5)]);
    s.SetController(s.Animals[0].Id, new Controller((_, _) => new PickAppleAction(s.Animals[1].Id, s.Trees[0].Id)));
    s.Step(); Equal(1, s.TotalApples); Near(50, s.Animals[1].Satiety);
}
static void Boundaries() {
    var s = Idle(Config() with { AnimalCount = 1 }, animals: [new(5, 5)]); var a = s.Animals[0];
    Position[] invalid = [new(-0.001, 5), new(5, -0.001), new(s.Config.Width + 0.001, 5), new(5, s.Config.Height + 0.001), new(double.NaN, 5), new(5, double.PositiveInfinity)];
    foreach (var p in invalid) { Check(!s.TryExecute(new MoveAction(a.Id, p)).Success); Near(5, a.Position.X); Near(5, a.Position.Y); Near(70, a.Satiety); }
    for (var i = 0; i < 40; i++) s.TryExecute(new MoveAction(a.Id, new(0, 0)));
    Equal(new Position(0, 0), a.Position);
    Throws(() => new AppleWorldSimulation(Config() with { AnimalCount = 1 }, animalPositions: [new(-1, 0)]));
    foreach (var distribution in Enum.GetValues<TreeDistribution>()) {
        var generated = new AppleWorldSimulation(Config() with { TreeCount = 50, AnimalCount = 10, TreeDistribution = distribution });
        Check(generated.Trees.All(t => generated.Bounds.Contains(t.Position)) && generated.Animals.All(x => generated.Bounds.Contains(x.Position)));
    }
}
static void InvalidConfig() {
    var v = Config();
    AppleWorldConfig[] invalid = [v with { Width = 0 }, v with { Height = double.NaN }, v with { TickSeconds = 0 }, v with { TreeCount = -1 }, v with { AnimalCount = -1 }, v with { AppleCapacity = 0 }, v with { InitialApples = 9 }, v with { ProductionIntervalTicks = 0 }, v with { ProductionVariationTicks = -1 }, v with { ProductionVariationTicks = 12 }, v with { MaxSatiety = 0 }, v with { InitialSatiety = 101 }, v with { HungerThreshold = -1 }, v with { AppleEnergy = -1 }, v with { AnimalSpeed = double.PositiveInfinity }, v with { BasalEnergyPerSecond = -1 }, v with { MovementEnergyPerMeter = -1 }, v with { InteractionRange = 1.01 }];
    foreach (var c in invalid) Throws(() => c.Validate()); v.Validate();
}
static void Session() {
    var c = Config() with { TreeCount = 2, AnimalCount = 1 };
    var session = new SimulationSession<AppleWorldSimulation>(() => Idle(c)); var initial = Snapshot(session.Simulation);
    Check(!session.IsRunning); session.Pump(); Equal(0L, session.Simulation.Clock.Tick);
    session.Start(); session.Pump(); Equal(1L, session.Simulation.Clock.Tick);
    session.Pause(); session.Pump(); Equal(1L, session.Simulation.Clock.Tick);
    session.Start(); session.Step(); Check(!session.IsRunning); Equal(2L, session.Simulation.Clock.Tick);
    session.SetSpeed(2); var previous = session.Simulation; session.Start(); session.Reset();
    Check(!session.IsRunning && !ReferenceEquals(previous, session.Simulation)); Near(2, session.Speed); Equal(initial, Snapshot(session.Simulation));
    Throws(() => session.SetSpeed(0)); Throws(() => session.SetSpeed(double.NaN));
}
static void Check(bool value) { if (!value) throw new InvalidOperationException("Assertion failed."); }
static void Equal<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new InvalidOperationException($"Expected {expected}; actual {actual}."); }
static void Near(double expected, double actual) { if (!double.IsFinite(actual) || Math.Abs(expected - actual) > 1e-9) throw new InvalidOperationException($"Expected {expected:R}; actual {actual:R}."); }
static void Throws(Action action) { try { action(); } catch (ArgumentException) { return; } throw new InvalidOperationException("Expected argument rejection."); }
sealed class Controller(Func<WorldObservation, int, AnimalAction> decide) : IController<WorldObservation, AnimalAction> {
    public AnimalAction Decide(WorldObservation observation, int actorId) => decide(observation, actorId);
}
