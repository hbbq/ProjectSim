using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;
using ProjectSim.Mechanisms;

internal sealed record WorldSave(int FormatVersion, Guid Id, string Name, DateTimeOffset CreatedAtUtc,
    string ApplicationVersion, DateTimeOffset SavedAtUtc, bool IsRunning, double Speed,
    HistoryCursor HistoryCursor, double MetricsIntervalSeconds, double NextMetricAt, EcosystemCheckpoint Simulation);

internal sealed class WorldStore : IDisposable
{
    internal const int SaveFormatVersion = 2;
    private const string LockName = ".world.lock";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        WriteIndented = true
    };
    public static string ApplicationVersion { get; } = typeof(WorldStore).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;

    private readonly FileStream ownership;
    public string SavePath { get; }
    public string HistoryDirectory { get; }

    private WorldStore(string directory)
    {
        SavePath = Path.Combine(directory, "world.json");
        HistoryDirectory = Path.Combine(directory, "history");
        ownership = new(Path.Combine(directory, LockName), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public static WorldStore Open(string directory)
    {
        var path = Path.Combine(directory, "world.json");
        // Opening an existing world must never create a data directory or a save file.
        _ = File.GetAttributes(path);
        return new(directory);
    }

    public static async Task InitializeAsync(string directory, double metricsIntervalSeconds)
    {
        Directory.CreateDirectory(directory);
        using var store = new WorldStore(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any(path => Path.GetFileName(path) != LockName))
            throw new InvalidOperationException("Initialization requires an empty world data directory.");
        using var simulation = new EcosystemSimulation(ForeverWorldPreset.Config);
        var now = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var journal = TimelineHistory.Create(store.HistoryDirectory, id);
        await journal.AppendAsync(
        [
            journal.Record(1, 0, 0, "event", "WorldCreated",
                new { name = "Forever World", simulation.Config.Seed, applicationVersion = ApplicationVersion, metricsIntervalSeconds },
                $"Forever World created with seed {simulation.Config.Seed}."),
            journal.Record(2, 0, 0, "event", "ContentIntroduced",
                new { entityTypes = new[] { "appleTree", "berryBush", "animal", "populationSpawner" },
                    species = simulation.Config.Species.Select(s => s.Name).ToArray() },
                "Introduced apple trees, berry bushes, Species A, Species B, and their population spawners."),
            journal.Record(3, 0, 0, "metric", "WorldMetrics", WorldMetrics.Sample(simulation))
        ]);
        var newWorld = new WorldSave(SaveFormatVersion, id, "Forever World", now, ApplicationVersion, now,
            true, 1, journal.PublishedCursor, metricsIntervalSeconds, metricsIntervalSeconds, simulation.CaptureCheckpoint() with { History = [], Events = [] });
        await store.WriteAsync(newWorld, initial: true);
        Console.WriteLine($"Initialized {newWorld.Name} ({id}) at {store.SavePath}.");
    }

    public static async Task<WorldSave> ReadAsync(string path, string expectedVersion)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var document = await JsonDocument.ParseAsync(stream);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("formatVersion", out var format) ||
            !format.TryGetInt32(out int version) || version != SaveFormatVersion)
            throw new InvalidDataException($"Unsupported world save format. This application requires format {SaveFormatVersion}.");
        var save = document.Deserialize<WorldSave>(JsonOptions) ?? throw new InvalidDataException("Empty world save.");
        if (!string.Equals(save.ApplicationVersion, expectedVersion, StringComparison.Ordinal))
            throw new InvalidDataException($"World save requires application '{save.ApplicationVersion}'; expected '{expectedVersion}'. Use the matching deployment or prepare an upgrade on a copy.");
        if (save.Id == Guid.Empty || string.IsNullOrWhiteSpace(save.Name) || save.CreatedAtUtc == default ||
            save.SavedAtUtc == default || !double.IsFinite(save.Speed) || save.Speed is < 0.1 or > 100 ||
            save.HistoryCursor is null || save.HistoryCursor.TimelineId == Guid.Empty || save.HistoryCursor.Sequence < 0 ||
            save.Simulation is null || !ValidMetricsInterval(save.MetricsIntervalSeconds) ||
            !double.IsFinite(save.NextMetricAt) || save.NextMetricAt < save.Simulation.SimulatedSeconds)
            throw new InvalidDataException("Invalid world metadata or history cursor.");
        return save;
    }

    public static bool ValidMetricsInterval(double seconds) => double.IsFinite(seconds) && seconds is >= 1 and <= 86400;

    public static EcosystemSimulation Restore(WorldSave save)
    {
        if (save.Simulation.Config is not { RequireAsynchronousDecisions: true, DecisionPolicy: DecisionTimingPolicy.Asynchronous })
            throw new InvalidDataException("Forever World requires Asynchronous decisions.");
        return EcosystemSimulation.RestoreCheckpoint(save.Simulation);
    }

    public static async Task PrepareUpgradeAsync(string directory, string previousVersion, string? migration)
    {
        using var store = Open(directory);
        var previous = await ReadAsync(store.SavePath, previousVersion);
        if (previousVersion == ApplicationVersion)
            throw new InvalidOperationException("Publish the upgrade with a new application version.");
        using var simulation = Restore(previous);
        var now = DateTimeOffset.UtcNow;
        var history = TimelineHistory.Restore(store.HistoryDirectory, previous.Id, previous.HistoryCursor,
            maxTick: simulation.Clock.Tick, maxSimulatedSeconds: simulation.Clock.SimulatedSeconds);
        var sequence = history.PublishedCursor.Sequence;
        var tick = simulation.Clock.Tick;
        var seconds = simulation.Clock.SimulatedSeconds;
        var records = new List<HistoryRecord>();
        if (history.TimelineId != previous.HistoryCursor.TimelineId)
            records.Add(history.Record(++sequence, tick, seconds, "event", "TimelineForked",
                new { parent = previous.HistoryCursor }, "Continued from an older saved boundary."));
        records.Add(history.Record(++sequence, tick, seconds, "event", "ApplicationUpgraded",
            new { previousVersion, currentVersion = ApplicationVersion }, $"{previousVersion} to {ApplicationVersion}."));
        if (!string.IsNullOrWhiteSpace(migration))
            records.Add(history.Record(++sequence, tick, seconds, "event", "SaveMigrated",
                new { formatVersion = SaveFormatVersion, migration }, migration));
        await history.AppendAsync(records.ToArray());
        await store.WriteAsync(previous with
        {
            ApplicationVersion = ApplicationVersion, IsRunning = false, SavedAtUtc = now, HistoryCursor = history.PublishedCursor
        });
        Console.WriteLine($"Prepared paused world {previous.Id} at tick {simulation.Clock.Tick} for {ApplicationVersion}.");
    }

    public async Task WriteAsync(WorldSave save, bool initial = false)
    {
        var temporary = SavePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 65536, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                await JsonSerializer.SerializeAsync(stream, save, JsonOptions);
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);
            }
            if (initial)
            {
                File.Move(temporary, SavePath);
            }
            else
            {
                var latest = SavePath + ".bak.1";
                if (File.Exists(latest)) File.Move(latest, SavePath + ".bak.2", overwrite: true);
                File.Replace(temporary, SavePath, latest);
            }
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public void Dispose() => ownership.Dispose();
}
