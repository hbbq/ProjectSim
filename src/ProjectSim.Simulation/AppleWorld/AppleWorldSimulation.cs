using ProjectSim.Core;
using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.AppleWorld;

public sealed class AppleWorldSimulation : ISimulation
{
    private readonly DeterministicRandom random;
    private readonly List<AppleTree> trees = [];
    private readonly List<Animal> animals = [];
    private readonly Dictionary<int, IController<WorldObservation, AnimalAction>> controllers = [];
    private readonly List<HistorySample> history = [];
    private readonly List<SimulationEvent> events = [];
    public AppleWorldConfig Config { get; }
    public SimulationClock Clock { get; }
    public WorldBounds Bounds { get; }
    public IReadOnlyList<AppleTree> Trees => trees.AsReadOnly();
    public IReadOnlyList<Animal> Animals => animals.AsReadOnly();
    public IReadOnlyList<HistorySample> History => history.AsReadOnly();
    public IReadOnlyList<SimulationEvent> Events => events.AsReadOnly();
    public int LivingAnimals => animals.Count(a => a.IsAlive);
    public int DeadAnimals => animals.Count - LivingAnimals;
    public int TotalApples => trees.Sum(t => t.Apples);

    public AppleWorldSimulation(AppleWorldConfig config, IReadOnlyList<Position>? treePositions = null, IReadOnlyList<Position>? animalPositions = null)
    {
        Config = config.Validate(); Clock = new(config.TickSeconds); Bounds = new(config.Width, config.Height); random = new(config.Seed);
        ValidatePositions(treePositions, config.TreeCount); ValidatePositions(animalPositions, config.AnimalCount);
        for (var i = 0; i < config.TreeCount; i++)
            trees.Add(new(i + 1, treePositions?[i] ?? TreePosition(i), config.InitialApples, config.AppleCapacity, NextInterval()));
        for (var i = 0; i < config.AnimalCount; i++)
        {
            var animal = new Animal(config.TreeCount + i + 1, animalPositions?[i] ?? UniformPosition(), config.AnimalSpeed, config.InitialSatiety, config.MaxSatiety);
            animals.Add(animal); controllers.Add(animal.Id, new ForagingController());
        }
        Log($"World initialized: {trees.Count} trees, {animals.Count} animals, seed {config.Seed}."); RecordHistory();
    }
    private void ValidatePositions(IReadOnlyList<Position>? positions, int count)
    {
        if (positions is not null && (positions.Count != count || positions.Any(p => !Bounds.Contains(p))))
            throw new ArgumentException("Explicit positions must match configured count and lie within world bounds.");
    }
    private Position UniformPosition() => new(random.NextDouble() * Bounds.Width, random.NextDouble() * Bounds.Height);
    private Position TreePosition(int index)
    {
        var center = new Position(Bounds.Width / 2, Bounds.Height / 2);
        return Config.TreeDistribution switch
        {
            TreeDistribution.Clustered => new(center.X + (random.NextDouble() - 0.5) * Bounds.Width * 0.2, center.Y + (random.NextDouble() - 0.5) * Bounds.Height * 0.2),
            TreeDistribution.Ring => new(center.X + Math.Cos(index * 2 * Math.PI / Math.Max(1, Config.TreeCount)) * Bounds.Width * 0.4,
                center.Y + Math.Sin(index * 2 * Math.PI / Math.Max(1, Config.TreeCount)) * Bounds.Height * 0.4),
            _ => UniformPosition()
        };
    }
    private int NextInterval() => Config.ProductionIntervalTicks + random.NextInclusive(-Config.ProductionVariationTicks, Config.ProductionVariationTicks);
    public void SetController(int actorId, IController<WorldObservation, AnimalAction> controller)
    {
        if (!animals.Any(a => a.Id == actorId)) throw new ArgumentException("Controller requires an existing animal.");
        controllers[actorId] = controller ?? throw new ArgumentNullException(nameof(controller));
    }
    public WorldObservation Observe() => new(Array.AsReadOnly(trees.Select(t => new TreeState(t.Id, t.Position.X, t.Position.Y, t.Apples, t.Capacity, t.NextProductionTick)).ToArray()),
        Array.AsReadOnly(animals.Select(a => new AnimalState(a.Id, a.Position.X, a.Position.Y, a.Satiety, a.MaxSatiety, a.IsAlive, a.Activity, a.TargetTreeId)).ToArray()), Config.HungerThreshold, Config.InteractionRange);

    public void Step()
    {
        Clock.Advance();
        foreach (var tree in trees)
        {
            if (Clock.Tick < tree.NextProductionTick) continue;
            if (tree.Apples < tree.Capacity) { tree.Apples++; Log($"Tree {tree.Id} produced an apple ({tree.Apples})."); }
            tree.NextProductionTick = Clock.Tick + NextInterval();
        }
        foreach (var animal in animals.Where(a => a.IsAlive)) Consume(animal, Config.BasalEnergyPerSecond * Clock.TickSeconds);
        var observation = Observe();
        // Collect every decision before resolving any action. IDs are assigned in ascending order.
        var decisions = animals.Where(a => a.IsAlive).Select(a => (Actor: a.Id, Action: controllers[a.Id].Decide(observation, a.Id))).ToArray();
        foreach (var decision in decisions)
        {
            if (decision.Action.ActorId != decision.Actor) { Log($"Animal {decision.Actor}: rejected action for another actor."); continue; }
            var result = TryExecute(decision.Action);
            if (!result.Success) Log($"Animal {decision.Actor}: {result.Reason}.");
        }
        RecordHistory();
    }

    /// <summary>Authoritative validation shared by controllers and headless experiments.</summary>
    public ActionResult TryExecute(AnimalAction action)
    {
        var animal = animals.FirstOrDefault(a => a.Id == action.ActorId);
        if (animal is null) return ActionResult.Reject("Actor is not a compatible animal");
        if (!animal.IsAlive) return ActionResult.Reject("Actor is dead");
        switch (action)
        {
            case RestAction:
                animal.Activity = "Resting"; animal.TargetTreeId = null; return ActionResult.Accepted;
            case WaitAction:
                animal.Activity = "Waiting for apples"; animal.TargetTreeId = null; return ActionResult.Accepted;
            case MoveAction move:
                if (!Bounds.Contains(move.Destination)) return ActionResult.Reject("Destination is outside world bounds");
                if (move.TargetTreeId is int targetId && !trees.Any(t => t.Id == targetId)) return ActionResult.Reject("Unknown movement target");
                var destination = Bounds.Clamp(animal.Position.MoveTowards(move.Destination, animal.Speed * Clock.TickSeconds));
                var distance = animal.Position.DistanceTo(destination);
                animal.Position = destination; animal.Activity = distance > 0 ? "Moving" : "Waiting"; animal.TargetTreeId = move.TargetTreeId;
                Consume(animal, distance * Config.MovementEnergyPerMeter); return ActionResult.Accepted;
            case PickAppleAction pick:
                var tree = trees.FirstOrDefault(t => t.Id == pick.TreeId);
                if (tree is null) return ActionResult.Reject("Unknown apple tree");
                if (animal.Position.DistanceTo(tree.Position) > Config.InteractionRange) return ActionResult.Reject("Apple tree is out of range");
                if (tree.Apples == 0) { animal.Activity = "Waiting for apples"; animal.TargetTreeId = null; return ActionResult.Reject("No apples available"); }
                tree.Apples--; animal.Satiety = Math.Min(animal.MaxSatiety, animal.Satiety + Config.AppleEnergy);
                animal.Activity = "Eating"; animal.TargetTreeId = tree.Id; Log(FormattableString.Invariant($"Animal {animal.Id} picked from tree {tree.Id}; satiety {animal.Satiety:F1}.")); return ActionResult.Accepted;
            default: return ActionResult.Reject("Unsupported action");
        }
    }
    private void Consume(Animal animal, double energy)
    {
        animal.Satiety = Math.Max(0, animal.Satiety - energy);
        if (animal.IsAlive) return;
        animal.Activity = "Dead"; animal.TargetTreeId = null; Log($"Animal {animal.Id} died of starvation.");
    }
    private void Log(string message)
    {
        events.Add(new(Clock.Tick, message)); if (events.Count > 200) events.RemoveAt(0);
    }
    private void RecordHistory()
    {
        history.Add(new(Clock.Tick, Clock.SimulatedSeconds, LivingAnimals, TotalApples,
            Array.AsReadOnly(animals.Select(a => new SatietySample(a.Id, a.Satiety)).ToArray())));
        if (history.Count > 2000) history.RemoveAt(0);
    }
}
