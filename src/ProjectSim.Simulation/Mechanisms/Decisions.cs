using System.Diagnostics;
using System.Text.Json.Serialization;
namespace ProjectSim.Mechanisms;

[JsonConverter(typeof(JsonStringEnumConverter<DecisionTimingPolicy>))]
public enum DecisionTimingPolicy { Asynchronous, Scheduled, Synchronous }
public sealed record DecisionSettings(DecisionTimingPolicy Policy, double IntervalSeconds, double LatencySeconds, double TimeoutWallSeconds);
public sealed record DecisionRequestInfo(long Generation, int ActorId, long RequestId, double RequestedAt, double? ApplyAt, DecisionTimingPolicy Policy);
public sealed record Decision<TContext>(IReadOnlyList<ActivityRequest<TContext>>? Plan)
{
    // Keep this activity if it is running when the result reaches its application boundary.
    public string? PreserveRunningActivity { get; init; }

    public static Decision<TContext> Keep() => new((IReadOnlyList<ActivityRequest<TContext>>?)null);
    public static Decision<TContext> Replace(params ActivityRequest<TContext>[] activities) => new(Array.AsReadOnly(activities));
}
public interface IController<TObservation, TContext>
{
    ValueTask<Decision<TContext>> DecideAsync(TObservation observation, DecisionRequestInfo request, CancellationToken cancellationToken);
}

public sealed class DecisionAgent<TObservation, TContext>(int actorId, PlanExecutor<TContext> execution,
    IController<TObservation, TContext> controller, DecisionSettings settings, Func<bool> eligible)
{
    public int ActorId { get; } = actorId;
    public PlanExecutor<TContext> Execution { get; } = execution;
    public IController<TObservation, TContext> Controller { get; internal set; } = controller;
    public DecisionSettings Settings { get; internal set; } = settings;
    public bool IsEligible => eligible();
    public double NextDecisionAt { get; internal set; }
    public long RequestsIssued { get; internal set; }
    public long ResultsApplied { get; internal set; }
    public DecisionRequestInfo? LastRequest { get; internal set; }
    public double? LastAppliedAt { get; internal set; }
    public double? LastComputationMilliseconds { get; internal set; }
    public string? LastDecisionError { get; internal set; }
    internal PendingDecision<TContext>? Pending { get; set; }
    public bool DecisionPending => Pending is not null;
    public bool ResultReady => Pending?.IsReady ?? false;
    public double? ComputationMilliseconds => Pending is { } p ? p.ElapsedMilliseconds : LastComputationMilliseconds;
}
internal sealed record DecisionOutcome<TContext>(Decision<TContext>? Result, string? Error, double Milliseconds);
internal sealed class PendingDecision<TContext>(DecisionRequestInfo info, CancellationTokenSource cancellation, long timestamp,
    DecisionOutcome<TContext>? immediate, Task<DecisionOutcome<TContext>>? work)
{
    public DecisionRequestInfo Info { get; } = info;
    public CancellationTokenSource Cancellation { get; } = cancellation;
    public Task<DecisionOutcome<TContext>>? Work { get; } = work;
    public bool IsReady => immediate is not null || Work!.IsCompleted;
    public double ElapsedMilliseconds => IsReady ? Outcome.Milliseconds : Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds;
    public DecisionOutcome<TContext> Outcome => immediate ?? Work!.GetAwaiter().GetResult();
}

/// <summary>No task continuation mutates agents or world state. Completed envelopes are read only at boundaries.</summary>
public sealed class DecisionCoordinator<TObservation, TContext>(long generation, Action<string> log) : IDisposable
{
    private bool disposed;
    public bool IsWaiting { get; private set; }
    public void PrepareBoundary(IReadOnlyList<DecisionAgent<TObservation,TContext>> agents, TObservation observation, double now, double tickSeconds)
    {
        if (disposed) return;
        foreach (var agent in agents)
        {
            if (!agent.IsEligible) { Cancel(agent); continue; }
            if (agent.Pending is not null || (!agent.Execution.Reconsider && now + 1e-9 < agent.NextDecisionAt)) continue;
            var settings = agent.Settings;
            var applyAt = settings.Policy == DecisionTimingPolicy.Asynchronous ? (double?)null :
                settings.Policy == DecisionTimingPolicy.Synchronous ? now : now + Math.Ceiling(settings.LatencySeconds / tickSeconds - 1e-9) * tickSeconds;
            var info = new DecisionRequestInfo(generation, agent.ActorId, ++agent.RequestsIssued, now, applyAt, settings.Policy);
            agent.LastRequest = info; agent.NextDecisionAt = now + settings.IntervalSeconds; agent.Execution.Reconsider = false;
            var cancellation = new CancellationTokenSource(); var timestamp = Stopwatch.GetTimestamp();
            DecisionOutcome<TContext>? immediate = null; Task<DecisionOutcome<TContext>>? work = null;
            try
            {
                var computation = agent.Controller.DecideAsync(observation, info, cancellation.Token);
                if (computation.IsCompletedSuccessfully) immediate = new(computation.Result, null, Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds);
                else { cancellation.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutWallSeconds)); work = Observe(computation.AsTask(), timestamp, settings.TimeoutWallSeconds, cancellation.Token); }
            }
            catch (Exception ex) { immediate = new(null, ex.Message, Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds); }
            agent.Pending = new(info, cancellation, timestamp, immediate, work);
            if (work is not null || settings.Policy == DecisionTimingPolicy.Scheduled && settings.LatencySeconds > 0)
                log($"Actor {agent.ActorId} requested decision {info.RequestId} ({settings.Policy}, t={now:F2})");
        }
    }
    private static async Task<DecisionOutcome<TContext>> Observe(Task<Decision<TContext>> work, long timestamp, double timeout, CancellationToken token)
    {
        try { return new(await work.WaitAsync(TimeSpan.FromSeconds(timeout), token).ConfigureAwait(false), null, Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds); }
        catch (Exception ex) { return new(null, ex is OperationCanceledException ? "Decision cancelled or timed out" : ex.Message, Stopwatch.GetElapsedTime(timestamp).TotalMilliseconds); }
    }
    private static bool Due(PendingDecision<TContext> pending, double now) => pending.Info.Policy == DecisionTimingPolicy.Asynchronous
        ? now > pending.Info.RequestedAt + 1e-9 : now + 1e-9 >= pending.Info.ApplyAt;
    public bool ApplyBoundary(IReadOnlyList<DecisionAgent<TObservation,TContext>> agents, double now)
    {
        if (disposed) return false;
        var required = agents.Where(a => a.IsEligible && a.Pending is { } p && p.Info.Policy != DecisionTimingPolicy.Asynchronous && Due(p, now)).ToArray();
        var waiting = required.Any(a => !a.Pending!.IsReady);
        if (waiting != IsWaiting) log(waiting ? $"Waiting for required decisions at t={now:F2}" : $"Required decisions ready at t={now:F2}");
        IsWaiting = waiting; if (waiting) return false;
        // Freeze the ready set before applying any result. Array order is authoritative actor ID order.
        var ready = agents.Where(a => a.Pending is { } p && p.IsReady && Due(p, now)).ToArray();
        foreach (var agent in ready)
        {
            var pending = agent.Pending!; agent.Pending = null; pending.Cancellation.Dispose();
            if (!agent.IsEligible || pending.Info.Generation != generation || pending.Info.RequestId != agent.LastRequest?.RequestId) continue;
            var outcome = pending.Outcome; agent.LastComputationMilliseconds = outcome.Milliseconds; agent.LastDecisionError = outcome.Error;
            if (outcome.Error is not null || outcome.Result is null)
            {
                agent.LastDecisionError ??= "Controller returned no decision";
                agent.NextDecisionAt = now + agent.Settings.IntervalSeconds;
                agent.Execution.Reconsider = false;
                log($"Actor {agent.ActorId} decision failed: {agent.LastDecisionError}; retry at interval"); continue;
            }
            agent.ResultsApplied++; agent.LastAppliedAt = now;
            if (outcome.Result.Plan is not null &&
                !(agent.Execution.Current is { Status: ActivityStatus.Running } activity && activity.Name == outcome.Result.PreserveRunningActivity))
            {
                try { agent.Execution.Replace(outcome.Result.Plan); }
                catch (ArgumentException ex) { agent.LastDecisionError = ex.Message; agent.Execution.Reconsider = false; log($"Actor {agent.ActorId} invalid plan: {ex.Message}"); }
            }
        }
        return true;
    }
    public Task WaitForRequiredAsync(IReadOnlyList<DecisionAgent<TObservation,TContext>> agents, double now, CancellationToken cancellationToken = default)
    {
        var work = agents.Where(a => a.Pending is { } p && p.Info.Policy != DecisionTimingPolicy.Asynchronous && Due(p, now) && !p.IsReady)
            .Select(a => a.Pending!.Work!).ToArray();
        return work.Length == 0 ? Task.CompletedTask : Task.WhenAll(work).WaitAsync(cancellationToken);
    }
    public void Cancel(DecisionAgent<TObservation,TContext> agent)
    {
        var pending = agent.Pending; agent.Pending = null;
        if (pending is null) return;
        try { pending.Cancellation.Cancel(); } catch (AggregateException) { }
        pending.Cancellation.Dispose();
    }
    public void Dispose() => disposed = true;
}
