using System.Diagnostics;
using System.Text.Json;
using ProjectSim.Core;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;

var builder = WebApplication.CreateBuilder(args);
var directorySetting = builder.Configuration["World:DataDirectory"];
var operation = builder.Configuration["World:Operation"];
var isForever = !string.IsNullOrWhiteSpace(directorySetting);
string? directory = null;
try
{
    directory = isForever ? Path.GetFullPath(directorySetting!) : null;
    var metricsInterval = builder.Configuration.GetValue<double?>("World:MetricsIntervalSeconds");
    if (isForever && metricsInterval is double interval && !WorldStore.ValidMetricsInterval(interval))
        throw new ArgumentException("World:MetricsIntervalSeconds must be between 1 and 86400.");
    if (operation is not null)
    {
        if (directory is null) throw new ArgumentException("World operations require --World:DataDirectory.");
        switch (operation)
        {
            case "initialize":
                await WorldStore.InitializeAsync(directory, metricsInterval ?? 60);
                break;
            case "validate":
                var save = await WorldStore.ReadAsync(Path.Combine(directory, "world.json"), WorldStore.ApplicationVersion);
                using (var simulation = WorldStore.Restore(save))
                {
                    _ = TimelineHistory.Restore(Path.Combine(directory, "history"), save.Id, save.HistoryCursor, allowFork: false,
                        maxTick: save.Simulation.Tick, maxSimulatedSeconds: save.Simulation.SimulatedSeconds);
                    Console.WriteLine($"Valid world {save.Id} at tick {simulation.Clock.Tick} ({save.ApplicationVersion}).");
                }
                break;
            case "prepare-upgrade":
                await WorldStore.PrepareUpgradeAsync(directory,
                    builder.Configuration["World:PreviousVersion"] ?? throw new ArgumentException("Specify --World:PreviousVersion."),
                    builder.Configuration["World:Migration"],
                    builder.Configuration.GetValue("World:ExpandWorld", false),
                    builder.Configuration.GetValue("World:ReduceFoodProduction", false), metricsInterval,
                    builder.Configuration.GetValue("World:IntroducePredators", false),
                    builder.Configuration.GetValue("World:UpdateBehavior", false),
                    builder.Configuration.GetValue("World:IntroduceWater", false),
                    builder.Configuration.GetValue("World:RefineBehavior", false),
                    builder.Configuration.GetValue("World:IntroduceHumans", false),
                    builder.Configuration.GetValue("World:IntroduceSettlements", false),
                    builder.Configuration.GetValue("World:IntroduceObservability", false),
                    builder.Configuration.GetValue("World:IntroduceBuilders", false),
                    builder.Configuration.GetValue("World:IntroduceAgriculture", false),
                    builder.Configuration.GetValue("World:IntroduceSurvival", false),
                    builder.Configuration.GetValue("World:EcologicalRecovery", false));
                break;
            default:
                throw new ArgumentException($"Unknown world operation '{operation}'.");
        }
        return 0;
    }

    var intervalSeconds = builder.Configuration.GetValue("World:SaveIntervalSeconds", 60);
    if (isForever && intervalSeconds is < 1 or > 86400)
        throw new ArgumentException("World:SaveIntervalSeconds must be between 1 and 86400.");
    using var store = directory is null ? null : WorldStore.Open(directory);
    var restored = store is null ? null : await WorldStore.ReadAsync(store.SavePath, WorldStore.ApplicationVersion);
    using var restoredSimulation = restored is null ? null : WorldStore.Restore(restored);
    var timeline = restored is null ? null : TimelineHistory.Restore(store!.HistoryDirectory, restored.Id, restored.HistoryCursor,
        maxTick: restored.Simulation.Tick, maxSimulatedSeconds: restored.Simulation.SimulatedSeconds);
    using var host = new ExperimentHost(store, restored, restoredSimulation, timeline, intervalSeconds, metricsInterval,
        builder.Configuration.GetValue("World:StartPaused", false));
    builder.WebHost.UseUrls(builder.Configuration["urls"] ?? (isForever ? "http://127.0.0.1:5272" : "http://127.0.0.1:5271"));
    builder.Services.AddSingleton(host);
    if (isForever) builder.Services.AddHostedService<WorldSaveWorker>();
    builder.Services.AddHostedService<SimulationWorker>();
    if (restored is not null)
    {
        var world = new HistorianWorld(restored.Id, timeline!.TimelineId, restored.Name, restored.CreatedAtUtc,
            restored.Simulation.Config.DayNight.DayLengthSeconds);
        builder.Services.AddSingleton<IHistorianApi, HistorianOpenAI>();
        builder.Services.AddSingleton(services => new HistorianWorker(world, timeline, directory!,
            () => host.PersistedHistorianBoundary, builder.Configuration.GetSection("Historian"),
            services.GetRequiredService<IHistorianApi>(), services.GetRequiredService<ILogger<HistorianWorker>>()));
        builder.Services.AddHostedService(services => services.GetRequiredService<HistorianWorker>());
    }
    var app = builder.Build();
    app.UseDefaultFiles();
    app.UseStaticFiles();
    app.MapGet("/api/state", (ExperimentHost simulation) => simulation.Read());
    app.MapGet("/api/aquarium", (ExperimentHost simulation) => simulation.ReadAquarium());
    app.MapGet("/api/individuals/{id:int}", (ExperimentHost simulation, int id) =>
        simulation.ReadIndividual(id) is { } individual ? Results.Ok(individual) :
            Results.NotFound(new { error = "Individual records are unavailable for this identity." }));
    app.MapGet("/api/individuals", (ExperimentHost simulation, string? search, long? before, int? limit) =>
        simulation.SearchIndividuals(search, before, Math.Clamp(limit ?? 30, 1, 100)));
    app.MapPost("/api/control", (ControlRequest request, ExperimentHost simulation) =>
    {
        try { return Results.Ok(simulation.Control(request)); }
        catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    });
    if (isForever)
    {
        app.MapGet("/api/export/{kind}", MarkdownExport.Download);
        app.MapGet("/api/chronicle", (HistorianWorker historian) => historian.Status());
        app.MapGet("/api/chronicle/reports", (HistorianWorker historian, string? level, double? before, int? limit) =>
            historian.Reports(level, before, Math.Clamp(limit ?? 30, 1, 100)));
        app.MapGet("/api/chronicle/reports/{id}", (HistorianWorker historian, string id, int? revision) =>
            historian.ReadReport(id, revision) is { } report ? Results.Ok(report) : Results.NotFound());
        app.MapGet("/api/chronicle/reports/{id}/revisions", (HistorianWorker historian, string id) =>
            historian.Revisions(id) is { } revisions ? Results.Ok(revisions) : Results.NotFound());
        app.MapPost("/api/chronicle/reports/{id}/regenerate", (HistorianWorker historian, string id) =>
            historian.Regenerate(id));
        app.MapPost("/api/chronicle/generate", (HistorianWorker historian, HistorianGenerate request) =>
            historian.Queue(request));
        app.MapPost("/api/chronicle/backfill", (HistorianWorker historian, HistorianBackfill request) =>
            historian.Backfill(request));
        app.MapGet("/api/history", (string? category, double? from, double? to, string? after, int? limit) =>
        {
            if (category is not (null or "event" or "metric" or "lifecycle") ||
                from is double fromValue && (!double.IsFinite(fromValue) || fromValue < 0) ||
                to is double toValue && (!double.IsFinite(toValue) || toValue < 0) ||
                from > to || limit is < 1 or > 1000)
                return Results.BadRequest(new { error = "Use category event or metric, nonnegative simulated times, and a limit of 1ÃƒÆ’Ã‚Â¢ÃƒÂ¢Ã¢â‚¬Å¡Ã‚Â¬ÃƒÂ¢Ã¢â€šÂ¬Ã…â€œ1000." });
            HistoryCursor? cursor = null;
            if (after is not null)
            {
                var parts = after.Split(':');
                if (parts.Length != 2 || !Guid.TryParse(parts[0], out var timelineId) ||
                    !long.TryParse(parts[1], out var sequence) || sequence < 0)
                    return Results.BadRequest(new { error = "Use after=<timeline GUID>:<sequence>." });
                cursor = new(timelineId, sequence);
            }
            try { return Results.Ok(timeline!.Query(category, from, to, cursor, limit ?? 200)); }
            catch (HistoryDivergedException ex)
            {
                return Results.Conflict(new { error = ex.Message, timelineId = timeline!.TimelineId, headCursor = timeline.PublishedCursor });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                return Results.Problem($"World history could not be read: {ex.Message}");
            }
        });
        app.MapPost("/api/save", async (ExperimentHost simulation) =>
        {
            var error = await simulation.SaveAsync();
            return error is null ? Results.Ok(simulation.Read()) : Results.Problem(error);
        });
    }
    else
    {
        app.MapGet("/api/presets", () => ExperimentPresets.All);
        app.MapPost("/api/reset", (EcosystemConfig config, ExperimentHost simulation) =>
        {
            try { return Results.Ok(simulation.Reset(config)); }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
    }
    await app.RunAsync();
    return 0;
}
catch (Exception ex) when (isForever && ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
{
    Console.Error.WriteLine($"Forever World could not complete {(operation ?? "startup")} at '{directory}': {ex.Message}");
    return 1;
}

public sealed record ControlRequest(string Command, double? Speed);

internal sealed partial class ExperimentHost : IDisposable
{
    private readonly object gate = new();
    private readonly SemaphoreSlim saveGate = new(1, 1);
    private EcosystemConfig config;
    private readonly SimulationSession<EcosystemSimulation> session;
    private readonly WorldStore? store;
    private readonly Guid worldId;
    private readonly string? worldName;
    private readonly Guid observationInstance = Guid.NewGuid();
    private readonly DateTimeOffset worldCreatedAtUtc;
    private const int PendingHistoryLimit = 1024;
    private readonly TimelineHistory? timeline;
    private readonly List<HistoryRecord> pendingHistory = [];
    private readonly List<HistoryRecord> recentHistory = [];
    private readonly double metricsIntervalSeconds;
    private double nextMetricAt;
    private double? reviewSampleAt;
    private long historySequence;
    private long droppedHistory;
    private IReadOnlyDictionary<string, int>? previousPopulations;
    private long populationChanges;
    private long predatorSpawns;
    private long humanSpawns;
    private DateTimeOffset? latestSaveAtUtc;
    private string? saveError;
    private bool saving;
    private bool stopping;
    private double accumulatedSeconds;

    private HistorianBoundary? persistedHistorianBoundary;
    public HistorianBoundary PersistedHistorianBoundary => Volatile.Read(ref persistedHistorianBoundary)!;
    public int SaveIntervalSeconds { get; }

    public ExperimentHost(WorldStore? store, WorldSave? restored, EcosystemSimulation? initial, TimelineHistory? timeline,
        int saveIntervalSeconds, double? metricsInterval, bool startPaused)
    {
        this.store = store;
        this.timeline = timeline;
        SaveIntervalSeconds = saveIntervalSeconds;
        config = initial?.Config ?? ExperimentPresets.Default.Config;
        session = new(() =>
        {
            var next = initial ?? new(config);
            initial = null;
            return next;
        });
        if (restored is null)
        {
            RecordLifecycle(session.Simulation);
            return;
        }
        worldId = restored.Id;
        worldName = restored.Name;
        worldCreatedAtUtc = restored.CreatedAtUtc;
        latestSaveAtUtc = restored.SavedAtUtc;
        persistedHistorianBoundary = new(restored.Simulation.SimulatedSeconds, restored.SavedAtUtc);
        metricsIntervalSeconds = metricsInterval ?? restored.MetricsIntervalSeconds;
        nextMetricAt = restored.NextMetricAt;
        reviewSampleAt = restored.ReviewSampleAt;
        historySequence = timeline!.PublishedCursor.Sequence;
        recentHistory.AddRange(timeline.RecentEvents(100));
        previousPopulations = WorldMetrics.LivingPopulations(session.Simulation);
        populationChanges = PopulationChanges(session.Simulation);
        predatorSpawns = PredatorSpawns(session.Simulation);
        humanSpawns = HumanSpawns(session.Simulation);
        if (timeline.TimelineId != restored.HistoryCursor.TimelineId)
            RecordHistory("event", "TimelineForked", new { parent = restored.HistoryCursor },
                "Continued from an older saved boundary.");
        if (metricsIntervalSeconds != restored.MetricsIntervalSeconds)
        {
            nextMetricAt = session.Simulation.Clock.SimulatedSeconds + metricsIntervalSeconds;
            RecordHistory("event", "ConfigurationChanged",
                new { setting = "metricsIntervalSeconds", previousValue = restored.MetricsIntervalSeconds, value = metricsIntervalSeconds },
                $"Metrics interval changed to {metricsIntervalSeconds:g} simulated seconds.");
        }
        session.SetSpeed(restored.Speed);
        if (restored.IsRunning && !startPaused) session.Start();
        if (restored.IsRunning && startPaused)
            RecordHistory("event", "RunStateChanged", new { isRunning = false, source = "startup" }, "Paused at startup by configuration.");
    }

    public object Read()
    {
        lock (gate) return Snapshot();
    }

    public object ReadAquarium()
    {
        lock (gate)
        {
            var world = session.Simulation;
            var observation = world.ObserveLiving();
            var statistics = world.Statistics;
            return new
            {
                id = observationInstance,
                name = worldName ?? (config.Experiment == ExperimentKind.AppleWorld ? "Apple World" : "Population Dynamics"),
                world.Generation, world.Clock.Tick, world.Clock.SimulatedSeconds, session.IsRunning, session.Speed,
                config = new { config.Width, config.Height, species = config.Species.Select(s => new { s.Name }).ToArray() },
                species = statistics.Species.Select(s => new { s.Name, s.Living }).ToArray(),
                statistics.Food,
                containers = world.ObserveContainers(),
                world.WorldTime, settlements = world.ObserveSettlements(), observation.Builders, observation.Agriculture,
                observation.Burrows, world.AgricultureTotals,
                sources = observation.Sources.Select(s => new { s.Id, s.Kind, s.FoodType, s.X, s.Y, s.Food, s.Capacity }).ToArray(),
                waterSources = observation.WaterSources.Select(s => new { s.Id, s.X, s.Y, s.SettlementId }).ToArray(),
                spawners = world.Spawners.Select(s => new { s.Id, s.Position.X, s.Position.Y, s.Config.Enabled }).ToArray(),
                animals = observation.Animals.Select(a => new
                {
                    a.Id, a.Species, a.DisplayName, a.ShelterId, a.BurrowId, a.X, a.Y, a.Behavior, a.CurrentActivity,
                    activity = a.CurrentActivity?.Name, a.Endurance, a.MaxEndurance, a.Exhausted,
                    targetSourceId = a.Behavior == AnimalBehavior.Hunt ? null : a.TargetSourceId,
                    hungry = a.Satiety < a.HungerThreshold,
                    thirsty = a.Hydration < a.HydrationSettings.ThirstThreshold,
                    drinking = a.CurrentActivity is { Name: "Drink", Status: "Running" },
                    eating = a.CurrentActivity is { Name: "ConsumeFood" or "ConsumeFromInventory", Status: "Running" }
                }).ToArray()
            };
        }
    }

    private object Snapshot()
    {
        var world = session.Simulation;
        var observation = world.Observe();
        var statistics = world.Statistics;
        var waiting = world.IsWaitingForDecisions && (session.IsRunning || session.StepPending);
        var executionState = waiting ? "WaitingForDecisions" : session.IsRunning ? "Running" : session.StepPending ? "Stepping" : "Paused";
        var metadata = store is null ? null : new
        {
            id = worldId, name = worldName, createdAtUtc = worldCreatedAtUtc,
            applicationVersion = WorldStore.ApplicationVersion, latestSaveAtUtc, saveIntervalSeconds = SaveIntervalSeconds,
            saveStatus = saving ? "Saving" : saveError is null ? "Saved" : "Error", saveError,
            history = recentHistory.ToArray(), historyTimelineId = timeline!.TimelineId, metricsIntervalSeconds
        };
        return new
        {
            mode = store is null ? "Lab" : "ForeverWorld", id = observationInstance, world = metadata, config,
            session.IsRunning, session.StepPending, session.Speed, executionState, isWaitingForDecisions = waiting,
            world.Generation, world.Clock.Tick, world.Clock.SimulatedSeconds, observation.Sources, observation.WaterSources, observation.Animals,
            Containers = world.ObserveContainers(), world.ResourceTotals,
            world.WorldTime, Settlements = world.ObserveSettlements(), observation.Builders, observation.Agriculture,
            observation.Burrows, world.AgricultureTotals, world.BuilderTotals,
            Spawners = world.ObserveSpawners(), statistics.Species, Food = statistics.Food, Spawned = world.TotalSpawned,
            world.LivingAnimals, world.DeadAnimals, world.TotalFood, statistics.Births, statistics.StarvationDeaths, statistics.OldAgeDeaths,
            statistics.PredationDeaths, statistics.DehydrationDeaths, statistics.CompletedDrinks, statistics.CarcassCount, statistics.SuccessfulAttacks, statistics.FailedAttacks,
            statistics.AttackProbabilityFailures, statistics.AttackEligibilityFailures,
            world.PopulationLimitReached, world.PopulationLimitBlocks, History = world.History.Count == 0 ? new[] { statistics } : world.History.ToArray(), Events = world.Events.ToArray()
        };
    }

    public object Control(ControlRequest request)
    {
        lock (gate)
        {
            if (stopping) throw new InvalidOperationException("The world is shutting down.");
            if (request.Command is not ("start" or "pause" or "step" or "speed") || store is not null && request.Command == "step")
                throw new ArgumentException("Unknown control command for this environment.");
            if (request.Command == "speed" && request.Speed is null)
                throw new ArgumentException("A playback speed is required.");
            var oldSpeed = session.Speed;
            var wasRunning = session.IsRunning;
            if (request.Speed is double speed) session.SetSpeed(speed);
            switch (request.Command)
            {
                case "start": session.Start(); break;
                case "pause": session.Pause(); accumulatedSeconds = 0; break;
                case "step": session.Step(); RecordLifecycle(session.Simulation); accumulatedSeconds = 0; break;
            }
            if (store is not null)
            {
                if (oldSpeed != session.Speed)
                    RecordHistory("event", "PlaybackChanged", new { previousSpeed = oldSpeed, speed = session.Speed },
                        FormattableString.Invariant($"Playback speed changed from {oldSpeed:g}x to {session.Speed:g}x."));
                if (wasRunning != session.IsRunning)
                    RecordHistory("event", "RunStateChanged", new { session.IsRunning, source = "viewer" },
                        session.IsRunning ? "Simulation resumed." : "Simulation paused.");
            }
            return Snapshot();
        }
    }

    private void RecordHistory(string category, string type, object payload, string? description = null, bool force = false)
    {
        if (pendingHistory.Count >= PendingHistoryLimit && !force)
        {
            droppedHistory++;
            return;
        }
        var clock = session.Simulation.Clock;
        var record = timeline!.Record(++historySequence, clock.Tick, clock.SimulatedSeconds, category, type, payload, description);
        pendingHistory.Add(record);
        if (category != "event") return;
        recentHistory.Add(record);
        if (recentHistory.Count > 100) recentHistory.RemoveAt(0);
    }

    private static long PopulationChanges(EcosystemSimulation world) => (long)world.TotalBirths + world.DeadAnimals + world.TotalSpawned;

    private static long PredatorSpawns(EcosystemSimulation world) =>
        world.Spawners.Where(s => s.Config.Species == "Species C").Sum(s => s.TotalSpawned);

    private static long HumanSpawns(EcosystemSimulation world) =>
        world.Spawners.Where(s => world.Config.Species.Single(definition => definition.Name == s.Config.Species).Human is not null)
            .Sum(s => s.TotalSpawned);

    private void RecordTickHistory(EcosystemSimulation world)
    {
        var currentHumanSpawns = HumanSpawns(world);
        if (humanSpawns == 0 && currentHumanSpawns > 0)
        {
            var human = world.Animals.FirstOrDefault(a => a.Species.Human is not null && a.Origin == AnimalOrigin.Spawned);
            var spawner = world.Spawners.First(s => s.TotalSpawned > 0 &&
                world.Config.Species.Single(definition => definition.Name == s.Config.Species).Human is not null);
            RecordHistory("event", "FirstHumanSpawned",
                new { species = human?.Species.Name ?? spawner.Config.Species, animalId = human?.Id,
                    spawnerId = spawner.Id, spawned = currentHumanSpawns },
                "The first human appeared through the ordinary asynchronous population spawner.", force: true);
        }
        humanSpawns = currentHumanSpawns;
        var currentPredatorSpawns = PredatorSpawns(world);
        if (predatorSpawns == 0 && currentPredatorSpawns > 0)
        {
            var predator = world.Animals.FirstOrDefault(a => a.Species.Name == "Species C" && a.Origin == AnimalOrigin.Spawned);
            var spawner = world.Spawners.First(s => s.Config.Species == "Species C" && s.TotalSpawned > 0);
            RecordHistory("event", "FirstSpeciesSpawned",
                new { species = "Species C", animalId = predator?.Id, spawnerId = spawner.Id, spawned = currentPredatorSpawns },
                "The first Species C animal appeared through its ordinary population spawner.", force: true);
        }
        predatorSpawns = currentPredatorSpawns;
        var currentChanges = PopulationChanges(world);
        if (currentChanges != populationChanges)
        {
            var populations = WorldMetrics.LivingPopulations(world);
            foreach (var (species, living) in populations)
            {
                var previous = previousPopulations![species];
                if (living == 0 && previous > 0)
                    RecordHistory("event", "SpeciesExtinct", new { species, previousLiving = previous, living },
                        $"{species} has no living animals.");
                if (previous == 0 && living > 0)
                    RecordHistory("event", "SpeciesReintroduced", new { species, living },
                        $"{species} returned to the world.");
            }
            previousPopulations = populations;
            populationChanges = currentChanges;
        }
        var now = world.Clock.SimulatedSeconds;
        var regular = now + 1e-9 >= nextMetricAt;
        var review = now + 1e-9 >= reviewSampleAt;
        if (!regular && !review) return;
        RecordHistory("metric", "WorldMetrics", WorldMetrics.Sample(world));
        if (regular) nextMetricAt = now + metricsIntervalSeconds;
        if (review) reviewSampleAt = null;
    }

    public object Reset(EcosystemConfig next)
    {
        if (store is not null) throw new InvalidOperationException("The world does not support experiment reset.");
        next.Validate();
        lock (gate)
        {
            config = next;
            session.Reset();
            pendingDeaths.Clear();
            labLifeSequence = 0;
            RecordLifecycle(session.Simulation);
            accumulatedSeconds = 0;
            return Snapshot();
        }
    }

    public void Advance(double elapsedSeconds)
    {
        lock (gate)
        {
            if (stopping) return;
            if (session.StepPending)
            {
                if (session.Pump()) RecordLifecycle(session.Simulation);
                accumulatedSeconds = 0;
                return;
            }
            if (!session.IsRunning) { accumulatedSeconds = 0; return; }
            var tickSeconds = session.Simulation.Clock.TickSeconds;
            accumulatedSeconds = Math.Min(accumulatedSeconds + Math.Min(elapsedSeconds, .25) * session.Speed,
                Math.Max(tickSeconds, .25 * session.Speed));
            var ticks = 0;
            while (accumulatedSeconds + 1e-9 >= tickSeconds && ticks++ < 256)
            {
                if (!session.Pump()) { accumulatedSeconds = 0; break; }
                accumulatedSeconds -= tickSeconds;
                RecordLifecycle(session.Simulation);
                if (timeline is not null) RecordTickHistory(session.Simulation);
            }
        }
    }

    public async Task<string?> SaveAsync(bool shutdown = false)
    {
        if (store is null) throw new InvalidOperationException("Saving requires a persistent world.");
        if (shutdown)
        {
            lock (gate) stopping = true;
        }
        await saveGate.WaitAsync();
        try
        {
            WorldSave snapshot;
            HistoryRecord[] historyBatch;
            lock (gate)
            {
                if (stopping && !shutdown) return "The world is shutting down.";
                saving = true;
                if (droppedHistory > 0 && pendingHistory.Count <= PendingHistoryLimit)
                {
                    RecordHistory("event", "HistoryGap", new { droppedRecords = droppedHistory },
                        "History storage could not keep up during a save failure.", force: true);
                    droppedHistory = 0;
                }
                historyBatch = pendingHistory.ToArray();
                snapshot = new(WorldStore.SaveFormatVersion, worldId, worldName!, worldCreatedAtUtc,
                    WorldStore.ApplicationVersion, DateTimeOffset.UtcNow, session.IsRunning, session.Speed,
                    new(timeline!.TimelineId, historySequence), metricsIntervalSeconds, nextMetricAt,
                    session.Simulation.CaptureCheckpoint() with { History = [], Events = [] }, reviewSampleAt);
            }
            await timeline!.AppendAsync(historyBatch);
            lock (gate)
            {
                pendingHistory.RemoveRange(0, historyBatch.Length);
                foreach (var record in historyBatch)
                    if (record is { Category: "lifecycle", Type: "Death" })
                        pendingDeaths.Remove(record.Payload.GetProperty("id").GetInt32());
            }
            await store.WriteAsync(snapshot);
            Volatile.Write(ref persistedHistorianBoundary, new(snapshot.Simulation.SimulatedSeconds, snapshot.SavedAtUtc));
            lock (gate)
            {
                latestSaveAtUtc = snapshot.SavedAtUtc;
                saveError = null;
            }
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or InvalidOperationException)
        {
            var error = $"Could not save world at '{store.SavePath}': {ex.Message}";
            lock (gate) saveError = error;
            Console.Error.WriteLine(error);
            return error;
        }
        finally
        {
            lock (gate) saving = false;
            saveGate.Release();
        }
    }

    public void Dispose()
    {
        lock (gate) session.Dispose();
        saveGate.Dispose();
    }
}

internal sealed class SimulationWorker(ExperimentHost host) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        var clock = Stopwatch.StartNew();
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var elapsed = clock.Elapsed.TotalSeconds;
                clock.Restart();
                host.Advance(elapsed);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}

internal sealed class WorldSaveWorker(ExperimentHost host) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(host.SaveIntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await host.SaveAsync();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);
        await host.SaveAsync(shutdown: true);
    }
}
