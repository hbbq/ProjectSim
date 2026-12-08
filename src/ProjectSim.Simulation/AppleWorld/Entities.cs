using ProjectSim.Domain;
using ProjectSim.Mechanisms;
namespace ProjectSim.AppleWorld;

public sealed class AppleTree : Entity, ISpatial
{
    public AppleTree(int id, Position position, int apples, int capacity, long nextProductionTick) : base(id)
    { Position = position; Apples = apples; Capacity = capacity; NextProductionTick = nextProductionTick; }
    public Position Position { get; }
    public int Apples { get; internal set; }
    public int Capacity { get; }
    public long NextProductionTick { get; internal set; }
}
public sealed class Animal : Entity, ISpatial, INourishable
{
    public Animal(int id, Position position, double speed, double satiety, double maxSatiety) : base(id)
    { Position = position; Speed = speed; Satiety = satiety; MaxSatiety = maxSatiety; Activity = satiety > 0 ? "Waiting" : "Dead"; }
    public Position Position { get; internal set; }
    public double Speed { get; }
    public double Satiety { get; internal set; }
    public double MaxSatiety { get; }
    public bool IsAlive => Satiety > 0;
    public string Activity { get; internal set; }
    public int? TargetTreeId { get; internal set; }
}
public abstract record AnimalAction(int ActorId) : ISimulationAction;
public sealed record RestAction(int ActorId) : AnimalAction(ActorId);
public sealed record WaitAction(int ActorId) : AnimalAction(ActorId);
public sealed record MoveAction(int ActorId, Position Destination, int? TargetTreeId = null) : AnimalAction(ActorId);
public sealed record PickAppleAction(int ActorId, int TreeId) : AnimalAction(ActorId);
public sealed record TreeState(int Id, double X, double Y, int Apples, int Capacity, long NextProductionTick)
{ public Position Position => new(X, Y); }
public sealed record AnimalState(int Id, double X, double Y, double Satiety, double MaxSatiety, bool IsAlive, string Activity, int? TargetTreeId)
{ public Position Position => new(X, Y); }
public sealed record WorldObservation(IReadOnlyList<TreeState> Trees, IReadOnlyList<AnimalState> Animals, double HungerThreshold, double InteractionRange);
public sealed record SatietySample(int Id, double Value);
public sealed record HistorySample(long Tick, double SimulatedSeconds, int LivingAnimals, int TotalApples, IReadOnlyList<SatietySample> Satiety);
public sealed record SimulationEvent(long Tick, string Message);

/// <summary>Decisions use an immutable shared observation; execution validates against current state.</summary>
public sealed class ForagingController : IController<WorldObservation, AnimalAction>
{
    public AnimalAction Decide(WorldObservation observation, int actorId)
    {
        var animal = observation.Animals.Single(a => a.Id == actorId);
        if (!animal.IsAlive) return new WaitAction(actorId);
        if (animal.Satiety >= observation.HungerThreshold) return new RestAction(actorId);
        var tree = observation.Trees.Where(t => t.Apples > 0)
            .OrderBy(t => animal.Position.DistanceTo(t.Position)).ThenBy(t => t.Id).FirstOrDefault();
        if (tree is null) return new WaitAction(actorId);
        if (animal.Position.DistanceTo(tree.Position) <= observation.InteractionRange)
            return new PickAppleAction(actorId, tree.Id);
        return new MoveAction(actorId, tree.Position, tree.Id);
    }
}
