namespace ProjectSim.Mechanisms;

// Entities themselves make no assumptions about life, space or agency.
public abstract class Entity(int id) { public int Id { get; } = id; }
public enum ActivityStatus { Pending, Running, Completed, Failed, Aborted }
public enum ActivityOutcome { Continue, Complete, Fail }
public enum PlanStatus { Idle, Running, Completed, Failed, Aborted }

public abstract record ActivityRequest<TContext>
{
    public abstract string Label { get; }
    public abstract Activity<TContext> Create();
}

/// <summary>All lifecycle calls belong to the simulation thread. A rejected start must leave no reservations to clean up.</summary>
public abstract class Activity<TContext>(string name, double? durationSeconds = null)
{
    public string Name { get; } = name;
    public ActivityStatus Status { get; private set; } = ActivityStatus.Pending;
    public double ElapsedSeconds { get; private set; }
    public virtual double? DurationSeconds { get; } = durationSeconds;
    public virtual double? Progress => DurationSeconds is double d ? (d == 0 ? (Status == ActivityStatus.Completed ? 1 : 0) : Math.Clamp(ElapsedSeconds / d, 0, 1)) : null;
    public string? Reason { get; protected set; }
    internal virtual bool IsInterruptible => true;
    public virtual int? TargetId => null;
    public virtual object? Destination => null;
    protected abstract ActivityOutcome OnStart(TContext context);
    protected abstract ActivityOutcome OnTick(TContext context, double seconds);
    protected virtual void OnComplete(TContext context) { }
    protected virtual void OnAbort(TContext context) { }
    internal void Restore(ActivityStatus status, double elapsedSeconds, string? reason)
    {
        Status = status;
        ElapsedSeconds = elapsedSeconds;
        Reason = reason;
    }

    public void Start(TContext context)
    {
        if (Status != ActivityStatus.Pending) return;
        var result = OnStart(context);
        if (result == ActivityOutcome.Fail) { Status = ActivityStatus.Failed; return; }
        Status = ActivityStatus.Running;
        if (result == ActivityOutcome.Complete) Complete(context);
    }
    public void Tick(TContext context, double seconds)
    {
        if (Status != ActivityStatus.Running) return;
        ElapsedSeconds += seconds;
        var result = OnTick(context, seconds);
        if (result == ActivityOutcome.Complete) Complete(context);
        else if (result == ActivityOutcome.Fail) { Status = ActivityStatus.Failed; OnAbort(context); }
    }
    private void Complete(TContext context) { Status = ActivityStatus.Completed; OnComplete(context); }
    public void Abort(TContext context, string reason)
    {
        if (Status is not (ActivityStatus.Pending or ActivityStatus.Running)) return;
        var wasRunning = Status == ActivityStatus.Running;
        Reason = reason; Status = ActivityStatus.Aborted;
        if (wasRunning) OnAbort(context);
    }
}

public sealed class PlanExecutor<TContext>(TContext context, Func<bool> eligible, Action<string> log)
{
    private readonly Queue<ActivityRequest<TContext>> remaining = new();
    public Activity<TContext>? Current { get; private set; }
    public ActivityRequest<TContext>? CurrentRequest { get; private set; }
    public PlanStatus Status { get; private set; }
    public bool HasPlan => Status == PlanStatus.Running;
    internal bool CanInterrupt => Current is not { Status: ActivityStatus.Running, IsInterruptible: false };
    public bool Reconsider { get; set; } = true;
    public IReadOnlyList<string> Remaining => remaining.Select(r => r.Label).ToArray();
    internal ActivityRequest<TContext>[] CaptureRemainingRequests() => remaining.ToArray();

    internal void Restore(PlanStatus status, bool reconsider, Activity<TContext>? current,
        ActivityRequest<TContext>? currentRequest, IEnumerable<ActivityRequest<TContext>> requests)
    {
        Status = status;
        Reconsider = reconsider;
        Current = current;
        CurrentRequest = currentRequest;
        remaining.Clear();
        foreach (var request in requests) remaining.Enqueue(request);
    }

    public void Replace(IReadOnlyList<ActivityRequest<TContext>> requests)
    {
        if (requests.Count > 32 || requests.Any(r => r is null)) throw new ArgumentException("A plan supports at most 32 non-null activities.");
        if (!CanInterrupt) return;
        var existing = (Current?.Status == ActivityStatus.Running && CurrentRequest is not null ? new[] { CurrentRequest } : []).Concat(remaining);
        if (HasPlan && existing.SequenceEqual(requests)) return;
        Abort("Plan replaced");
        Current = null; CurrentRequest = null;
        foreach (var request in requests) remaining.Enqueue(request);
        Status = remaining.Count == 0 ? PlanStatus.Completed : PlanStatus.Running;
        Reconsider = remaining.Count == 0;
    }
    public void StartReady()
    {
        if (!eligible()) { ForceAbort("Actor is no longer eligible"); return; }
        if (!HasPlan) return;
        if (Current?.Status == ActivityStatus.Running) return;
        while (remaining.TryDequeue(out var request))
        {
            CurrentRequest = request; Current = request.Create(); Current.Start(context);
            log($"{Current.Name} {Current.Status.ToString().ToLowerInvariant()}{(Current.Reason is null ? "" : $": {Current.Reason}")}");
            if (Current.Status == ActivityStatus.Running) return;
            if (Current.Status == ActivityStatus.Failed) { Fail(); return; }
        }
        Finish();
    }
    public void Tick(double seconds)
    {
        if (!eligible()) { ForceAbort("Actor is no longer eligible"); return; }
        if (Current?.Status != ActivityStatus.Running) return;
        Current.Tick(context, seconds);
        if (!eligible()) { ForceAbort("Actor died or was removed"); return; }
        if (Current.Status == ActivityStatus.Failed) { log($"{Current.Name} failed: {Current.Reason}"); Fail(); }
        else if (Current.Status == ActivityStatus.Completed)
        {
            log($"{Current.Name} completed"); if (remaining.Count == 0) Finish();
        }
    }
    private void Finish() { Status = PlanStatus.Completed; Reconsider = true; }
    private void Fail() { remaining.Clear(); Status = PlanStatus.Failed; Reconsider = true; }
    public void Abort(string reason)
    {
        if (CanInterrupt) ForceAbort(reason);
    }
    internal void ForceAbort(string reason)
    {
        if (!HasPlan) return;
        Current?.Abort(context, reason); remaining.Clear(); Status = PlanStatus.Aborted; Reconsider = true; log($"Plan aborted: {reason}");
    }
}
