using System.Diagnostics;
using ProjectSim.AppleWorld;
using ProjectSim.Core;
using ProjectSim.Experiments;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(builder.Configuration["urls"] ?? "http://127.0.0.1:5271");
builder.Services.AddSingleton<ExperimentHost>();
builder.Services.AddHostedService<SimulationWorker>();
var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/api/state", (ExperimentHost host) => host.Read());
app.MapGet("/api/presets", () => AppleWorldPresets.All);
app.MapPost("/api/control", (ControlRequest request, ExperimentHost host) =>
{
    try { return Results.Ok(host.Control(request)); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
app.MapPost("/api/reset", (AppleWorldConfig config, ExperimentHost host) =>
{
    try { return Results.Ok(host.Reset(config)); }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
app.Run();

public sealed record ControlRequest(string Command, double? Speed);

public sealed class ExperimentHost
{
    private readonly object gate = new();
    private AppleWorldConfig config = new();
    private readonly SimulationSession<AppleWorldSimulation> session;
    private double accumulatedTicks;
    public ExperimentHost() => session = new(() => new(config));
    public object Read() { lock (gate) return Snapshot(); }
    private object Snapshot()
    {
        var world = session.Simulation;
        var observation = world.Observe();
        return new { config, session.IsRunning, session.Speed, world.Clock.Tick, world.Clock.SimulatedSeconds,
            observation.Trees, observation.Animals, world.LivingAnimals, world.DeadAnimals, world.TotalApples,
            History = world.History.ToArray(), Events = world.Events.ToArray() };
    }
    public object Control(ControlRequest request)
    {
        lock (gate)
        {
            if (request.Command is not ("start" or "pause" or "step" or "speed")) throw new ArgumentException("Unknown control command.");
            if (request.Speed is double speed) session.SetSpeed(speed);
            switch (request.Command)
            {
                case "start": session.Start(); break;
                case "pause": session.Pause(); accumulatedTicks = 0; break;
                case "step": session.Step(); accumulatedTicks = 0; break;
            }
            return Snapshot();
        }
    }
    public object Reset(AppleWorldConfig next)
    {
        next.Validate();
        lock (gate) { config = next; session.Reset(); accumulatedTicks = 0; return Snapshot(); }
    }
    public void Advance(double elapsedSeconds)
    {
        lock (gate)
        {
            if (!session.IsRunning) { accumulatedTicks = 0; return; }
            accumulatedTicks += Math.Min(elapsedSeconds, 0.25) * session.Speed;
            while (accumulatedTicks >= 1) { session.Pump(); accumulatedTicks--; }
        }
    }
}

public sealed class SimulationWorker(ExperimentHost host) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        var clock = Stopwatch.StartNew();
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var elapsed = clock.Elapsed.TotalSeconds; clock.Restart(); host.Advance(elapsed);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
