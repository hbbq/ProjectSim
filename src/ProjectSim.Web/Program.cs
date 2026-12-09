using System.Diagnostics;
using ProjectSim.Core;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;

var builder=WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(builder.Configuration["urls"]??"http://127.0.0.1:5271");
builder.Services.AddSingleton<ExperimentHost>(); builder.Services.AddHostedService<SimulationWorker>();
var app=builder.Build(); app.UseDefaultFiles(); app.UseStaticFiles();
app.MapGet("/api/state",(ExperimentHost host)=>host.Read());
app.MapGet("/api/presets",()=>ExperimentPresets.All);
app.MapPost("/api/control",(ControlRequest request,ExperimentHost host)=> {
    try { return Results.Ok(host.Control(request)); } catch(ArgumentException ex) { return Results.BadRequest(new {error=ex.Message}); }
});
app.MapPost("/api/reset",(EcosystemConfig config,ExperimentHost host)=> {
    try { return Results.Ok(host.Reset(config)); } catch(ArgumentException ex) { return Results.BadRequest(new {error=ex.Message}); }
});
app.Run();
public sealed record ControlRequest(string Command,double? Speed);

public sealed class ExperimentHost : IDisposable
{
    private readonly object gate=new();
    private EcosystemConfig config=ExperimentPresets.Default.Config;
    private readonly SimulationSession<EcosystemSimulation> session;
    private double accumulatedSeconds;
    public ExperimentHost() => session=new(()=>new(config));
    public object Read() { lock(gate) return Snapshot(); }
    private object Snapshot()
    {
        var world=session.Simulation; var observation=world.Observe(); var statistics=world.Statistics;
        var waiting=world.IsWaitingForDecisions&&(session.IsRunning||session.StepPending);
        var executionState=waiting?"WaitingForDecisions":session.IsRunning?"Running":session.StepPending?"Stepping":"Paused";
        return new {config,session.IsRunning,session.StepPending,session.Speed,executionState,isWaitingForDecisions=waiting,
            world.Generation,world.Clock.Tick,world.Clock.SimulatedSeconds,observation.Sources,observation.Animals,
            world.LivingAnimals,world.DeadAnimals,world.TotalFood,statistics.Births,statistics.StarvationDeaths,statistics.OldAgeDeaths,
            world.PopulationLimitReached,world.PopulationLimitBlocks,History=world.History.ToArray(),Events=world.Events.ToArray()};
    }
    public object Control(ControlRequest request)
    {
        lock(gate)
        {
            if(request.Command is not ("start" or "pause" or "step" or "speed")) throw new ArgumentException("Unknown control command.");
            if(request.Speed is double speed) session.SetSpeed(speed);
            switch(request.Command)
            {
                case "start": session.Start(); break;
                case "pause": session.Pause(); accumulatedSeconds=0; break;
                case "step": session.Step(); accumulatedSeconds=0; break;
            }
            return Snapshot();
        }
    }
    public object Reset(EcosystemConfig next)
    {
        next.Validate();
        lock(gate) { config=next; session.Reset(); accumulatedSeconds=0; return Snapshot(); }
    }
    public void Advance(double elapsedSeconds)
    {
        lock(gate)
        {
            if(session.StepPending) { session.Pump(); accumulatedSeconds=0; return; }
            if(!session.IsRunning) { accumulatedSeconds=0; return; }
            accumulatedSeconds=Math.Min(accumulatedSeconds+Math.Min(elapsedSeconds,.25)*session.Speed,Math.Max(session.Simulation.Clock.TickSeconds,.25*session.Speed));
            var tickSeconds=session.Simulation.Clock.TickSeconds;
            var ticks=0;
            while(accumulatedSeconds+1e-9>=tickSeconds && ticks++<256)
            {
                if(!session.Pump()) { accumulatedSeconds=0; break; }
                accumulatedSeconds-=tickSeconds;
            }
        }
    }
    public void Dispose() { lock(gate) session.Dispose(); }
}
public sealed class SimulationWorker(ExperimentHost host) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMilliseconds(20)); var clock=Stopwatch.StartNew();
        try {
            while(await timer.WaitForNextTickAsync(stoppingToken)) {
                var elapsed=clock.Elapsed.TotalSeconds; clock.Restart(); host.Advance(elapsed);
            }
        } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) { }
    }
}
