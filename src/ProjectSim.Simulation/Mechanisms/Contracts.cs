namespace ProjectSim.Mechanisms;

/// <summary>An arbitrary simulation unit; no spatial, life or actor assumptions.</summary>
public abstract class Entity(int id) { public int Id { get; } = id; }
public interface ISimulationAction { int ActorId { get; } }
public interface IController<in TObservation, out TAction>
{
    TAction Decide(TObservation observation, int actorId);
}
public readonly record struct ActionResult(bool Success, string Reason)
{
    public static ActionResult Accepted => new(true, "Accepted");
    public static ActionResult Reject(string reason) => new(false, reason);
}
