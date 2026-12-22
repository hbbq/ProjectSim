using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ProjectSim.Ecosystem;
using ProjectSim.Experiments;
using ProjectSim.Mechanisms;

internal sealed record WorldSave(int FormatVersion, Guid Id, string Name, DateTimeOffset CreatedAtUtc,
    string ApplicationVersion, DateTimeOffset SavedAtUtc, bool IsRunning, double Speed,
    HistoryCursor HistoryCursor, double MetricsIntervalSeconds, double NextMetricAt, EcosystemCheckpoint Simulation, double? ReviewSampleAt = null);

internal sealed class WorldStore : IDisposable
{
    internal const int SaveFormatVersion = 15;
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
        var records = new List<HistoryRecord>
        {
            journal.Record(1, 0, 0, "event", "WorldCreated",
                new { name = "Forever World", simulation.Config.Seed, applicationVersion = ApplicationVersion, metricsIntervalSeconds },
                $"Forever World created with seed {simulation.Config.Seed}."),
            journal.Record(2, 0, 0, "event", "ContentIntroduced",
                new { entityTypes = new[] { "appleTree", "berryBush", "animal", "populationSpawner" },
                    species = simulation.Config.Species.Select(s => s.Name).ToArray() },
                "Introduced apple trees, berry bushes, Species A, Species B, and their population spawners."),
            journal.Record(3, 0, 0, "event", "WorldObservabilityIntroduced", WorldMetrics.Definition(simulation)),
            journal.Record(4, 0, 0, "event", "SurvivalConfigurationChanged", SurvivalConfiguration(simulation.Config))
        };
        foreach (var lifecycle in simulation.DrainLifecycleRecords())
            records.Add(journal.Record(records.Count + 1, lifecycle.Tick, lifecycle.SimulatedSeconds, "lifecycle", lifecycle.Type,
                IndividualPayload.Lifecycle(lifecycle), payloadOptions: IndividualPayload.JsonOptions));
        records.Add(journal.Record(records.Count + 1, 0, 0, "metric", "WorldMetrics", WorldMetrics.Sample(simulation)));
        await journal.AppendAsync(records.ToArray());
        var newWorld = new WorldSave(SaveFormatVersion, id, "Forever World", now, ApplicationVersion, now,
            true, 1, journal.PublishedCursor, metricsIntervalSeconds, metricsIntervalSeconds, simulation.CaptureCheckpoint() with { History = [], Events = [] });
        await store.WriteAsync(newWorld, initial: true);
        Console.WriteLine($"Initialized {newWorld.Name} ({id}) at {store.SavePath}.");
    }

    public static Task<WorldSave> ReadAsync(string path, string expectedVersion) =>
        ReadAsync(path, expectedVersion, expandWorld: false, introducePredators: false, updateBehavior: false, introduceWater: false,
            refineBehavior: false, introduceHumans: false, introduceSettlements: false, introduceObservability: false, introduceBuilders: false, introduceAgriculture: false);

    private static async Task<WorldSave> ReadAsync(string path, string expectedVersion, bool expandWorld, bool introducePredators,
        bool updateBehavior, bool introduceWater, bool refineBehavior, bool introduceHumans, bool introduceSettlements, bool introduceObservability, bool introduceBuilders, bool introduceAgriculture, bool introduceSurvival = false, bool ecologicalRecovery = false)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete,
            bufferSize: 4096, FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var document = await JsonDocument.ParseAsync(stream);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("formatVersion", out var format) ||
            !format.TryGetInt32(out int version))
            throw new InvalidDataException("Missing world save format.");
        WorldSave? save;
        if (expandWorld)
        {
            if (version != 3)
                throw new InvalidDataException("World expansion requires a format 3 save.");
            var migrated = JsonNode.Parse(document.RootElement.GetRawText())!.AsObject();
            IntroduceMovementModes(migrated);
            save = migrated.Deserialize<WorldSave>(JsonOptions);
        }
        else
        {
            var expectedFormat = introducePredators ? 4 : updateBehavior ? 5 : introduceWater ? 6 : refineBehavior ? 7 :
                introduceHumans ? 8 : introduceSettlements ? 9 : introduceObservability ? 10 : introduceBuilders ? 11 : introduceAgriculture ? 12 : introduceSurvival ? 13 : ecologicalRecovery ? 14 : SaveFormatVersion;
            if (version != expectedFormat)
                throw new InvalidDataException($"Unsupported world save format. Expected format {expectedFormat} for this operation.");
            if (version is >= 5 and <= 7)
            {
                var migrated = JsonNode.Parse(document.RootElement.GetRawText())!.AsObject();
                foreach (var species in migrated["simulation"]!["config"]!["species"]!.AsArray())
                    if (species?["predator"] is JsonObject predator)
                        predator.Remove("attackDurationSeconds");
                save = migrated.Deserialize<WorldSave>(JsonOptions);
            }
            else
                save = document.Deserialize<WorldSave>(JsonOptions);
        }
        if (save is null) throw new InvalidDataException("Empty world save.");
        if (!string.Equals(save.ApplicationVersion, expectedVersion, StringComparison.Ordinal))
            throw new InvalidDataException($"World save requires application '{save.ApplicationVersion}'; expected '{expectedVersion}'. Use the matching deployment or prepare an upgrade on a copy.");
        if (save.Id == Guid.Empty || string.IsNullOrWhiteSpace(save.Name) || save.CreatedAtUtc == default ||
            save.SavedAtUtc == default || !double.IsFinite(save.Speed) || save.Speed is < 0.1 or > 100 ||
            save.HistoryCursor is null || save.HistoryCursor.TimelineId == Guid.Empty || save.HistoryCursor.Sequence < 0 ||
            save.Simulation is null || !ValidMetricsInterval(save.MetricsIntervalSeconds) ||
            !double.IsFinite(save.NextMetricAt) || save.NextMetricAt < save.Simulation.SimulatedSeconds)
            throw new InvalidDataException("Invalid world metadata or history cursor.");
        if (version >= 13 &&
            (save.Simulation.Observability is null || save.Simulation.Animals.Any(animal => animal.Individual is null)))
            throw new InvalidDataException("Missing individual observability in the current checkpoint.");
        return save;
    }

    public static bool ValidMetricsInterval(double seconds) => double.IsFinite(seconds) && seconds is >= 1 and <= 86400;

    public static EcosystemSimulation Restore(WorldSave save)
    {
        if (save.Simulation.Config is not { RequireAsynchronousDecisions: true, DecisionPolicy: DecisionTimingPolicy.Asynchronous })
            throw new InvalidDataException("Forever World requires Asynchronous decisions.");
        return EcosystemSimulation.RestoreCheckpoint(save.Simulation);
    }

    public static async Task PrepareUpgradeAsync(string directory, string previousVersion, string? migration,
        bool expandWorld = false, bool reduceFoodProduction = false, double? metricsInterval = null, bool introducePredators = false, bool updateBehavior = false, bool introduceWater = false, bool refineBehavior = false, bool introduceHumans = false, bool introduceSettlements = false, bool introduceObservability = false, bool introduceBuilders = false, bool introduceAgriculture = false, bool introduceSurvival = false, bool ecologicalRecovery = false)
    {
        using var store = Open(directory);
        if (introducePredators && (expandWorld || reduceFoodProduction))
            throw new ArgumentException("Predator introduction must be prepared as its own upgrade.");
        if (updateBehavior && (expandWorld || reduceFoodProduction || introducePredators))
            throw new ArgumentException("Behavior adjustment must be prepared as its own upgrade.");
        if (introduceWater && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior))
            throw new ArgumentException("Water introduction must be prepared as its own upgrade.");
        if (refineBehavior && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater || metricsInterval is not null))
            throw new ArgumentException("Behavior refinements must be prepared as their own upgrade.");
        if (introduceHumans && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater || refineBehavior || metricsInterval is not null))
            throw new ArgumentException("Human introduction must be prepared as its own upgrade.");
        if (introduceSettlements && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater || refineBehavior || introduceHumans || metricsInterval is not null))
            throw new ArgumentException("Settlement introduction must be prepared as its own upgrade.");
        if (introduceObservability && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater ||
            refineBehavior || introduceHumans || introduceSettlements || metricsInterval is not null))
            throw new ArgumentException("Observability introduction must be prepared as its own upgrade.");
        if (introduceBuilders && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater ||
            refineBehavior || introduceHumans || introduceSettlements || introduceObservability || metricsInterval is not null))
            throw new ArgumentException("Builder introduction must be prepared as its own upgrade.");
        if (introduceAgriculture && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater ||
            refineBehavior || introduceHumans || introduceSettlements || introduceObservability || introduceBuilders || metricsInterval is not null))
            throw new ArgumentException("Agriculture introduction must be prepared as its own upgrade.");
        if (introduceSurvival && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater ||
            refineBehavior || introduceHumans || introduceSettlements || introduceObservability || introduceBuilders ||
            introduceAgriculture || metricsInterval is not null))
            throw new ArgumentException("Survival must be prepared as its own upgrade.");
        if (ecologicalRecovery && (expandWorld || reduceFoodProduction || introducePredators || updateBehavior || introduceWater ||
            refineBehavior || introduceHumans || introduceSettlements || introduceObservability || introduceBuilders ||
            introduceAgriculture || introduceSurvival || metricsInterval is not null))
            throw new ArgumentException("Ecological recovery must be prepared as its own upgrade.");
        var previous = await ReadAsync(store.SavePath, previousVersion, expandWorld, introducePredators, updateBehavior,
            introduceWater, refineBehavior, introduceHumans, introduceSettlements, introduceObservability, introduceBuilders, introduceAgriculture, introduceSurvival, ecologicalRecovery);
        if (previousVersion == ApplicationVersion)
            throw new InvalidOperationException("Publish the upgrade with a new application version.");
        WorldExpansionReport? expansion = null;
        if (expandWorld)
        {
            var result = ForeverWorldExpansion.Expand(previous.Simulation);
            previous = previous with { Simulation = result.Checkpoint };
            expansion = result.Report;
        }
        FoodProductionAdjustment[]? foodAdjustment = null;
        if (reduceFoodProduction)
        {
            var result = ForeverWorldFoodProduction.Reduce(previous.Simulation);
            previous = previous with { Simulation = result.Checkpoint };
            foodAdjustment = result.Food;
        }
        PredatorIntroductionReport? predators = null;
        if (introducePredators)
        {
            var result = ForeverWorldPredators.Introduce(previous.Simulation);
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = result.Checkpoint };
            predators = result.Report;
        }
        BehaviorAdjustmentReport? behaviorAdjustment = null;
        if (updateBehavior)
        {
            var result = ForeverWorldBehavior.Update(previous.Simulation);
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = result.Checkpoint };
            behaviorAdjustment = result.Report;
        }
        WaterIntroductionReport? waterIntroduction = null;
        if (introduceWater)
        {
            var result = ForeverWorldWater.Introduce(previous.Simulation);
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = result.Checkpoint };
            waterIntroduction = result.Report;
        }
        if (refineBehavior)
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = ForeverWorldRefinements.Apply(previous.Simulation) };
        HumanIntroductionReport? humanIntroduction = null;
        if (introduceHumans)
        {
            var result = ForeverWorldHumans.Introduce(previous.Simulation);
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = result.Checkpoint };
            humanIntroduction = result.Report;
        }
        SettlementIntroductionReport? settlementIntroduction = null;
        if (introduceSettlements)
        {
            var result = ForeverWorldSettlements.Introduce(previous.Simulation);
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = result.Checkpoint };
            settlementIntroduction = result.Report;
        }
        BuilderIntroductionReport? builderIntroduction = null;
        if (introduceBuilders)
        {
            var result = ForeverWorldBuilders.Introduce(previous.Simulation);
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = result.Checkpoint };
            builderIntroduction = result.Report;
        }
        AgricultureIntroductionReport? agricultureIntroduction = null;
        if (introduceAgriculture)
        {
            var result = ForeverWorldAgriculture.Upgrade(previous.Simulation);
            previous = previous with { FormatVersion = SaveFormatVersion, Simulation = result.Checkpoint };
            agricultureIntroduction = result.Report;
        }
        if (introduceSurvival) previous = UpgradeSurvival(previous);
        var priorConfig = previous.Simulation.Config;
        if (ecologicalRecovery)
        {
            if (previous.IsRunning || previousVersion != "1.0.0-forever.20")
                throw new InvalidDataException("Ecological recovery requires paused Forever .20 data.");
            var upgraded = EcologicalRecovery.Upgrade(previous.Simulation);
            previous = previous with
            {
                FormatVersion = SaveFormatVersion, Simulation = upgraded,
                ReviewSampleAt = (upgraded.Tick + Math.Round(14 * priorConfig.DayNight.DayLengthSeconds / priorConfig.TickSeconds)) * priorConfig.TickSeconds
            };
        }
        using var simulation = Restore(previous);
        var now = DateTimeOffset.UtcNow;
        var history = TimelineHistory.Restore(store.HistoryDirectory, previous.Id, previous.HistoryCursor,
            allowFork: !introduceBuilders && !introduceAgriculture && !introduceSurvival && !ecologicalRecovery, maxTick: simulation.Clock.Tick, maxSimulatedSeconds: simulation.Clock.SimulatedSeconds);
        var sequence = history.PublishedCursor.Sequence;
        var tick = simulation.Clock.Tick;
        var seconds = simulation.Clock.SimulatedSeconds;
        var addObservability = previous.Simulation.Observability is null;
        if (addObservability)
        {
            var observed = simulation.CaptureCheckpoint();
            var observedAnimals = observed.Animals.ToDictionary(animal => animal.Id, animal => animal.Individual);
            previous = previous with
            {
                Simulation = previous.Simulation with
                {
                    Observability = observed.Observability,
                    Animals = previous.Simulation.Animals.Select(animal => animal with { Individual = observedAnimals[animal.Id] }).ToArray()
                }
            };
        }
        var records = new List<HistoryRecord>();
        if (history.TimelineId != previous.HistoryCursor.TimelineId)
            records.Add(history.Record(++sequence, tick, seconds, "event", "TimelineForked",
                new { parent = previous.HistoryCursor }, "Continued from an older saved boundary."));
        records.Add(history.Record(++sequence, tick, seconds, "event", "ApplicationUpgraded",
            new { previousVersion, currentVersion = ApplicationVersion }, $"{previousVersion} to {ApplicationVersion}."));
        if (ecologicalRecovery)
        {
            migration ??= "Format 14 to 15. Full endurance, eight unoccupied burrows, existing sowings retain their yield. New counters begin here.";
            var config = simulation.Config;
            records.Add(history.Record(++sequence, tick, seconds, "event", "EcologicalRecoveryConfigured",
                new
                {
                    previous = new
                    {
                        species = priorConfig.Species.Select(s => new { s.Name, s.MovementSpeed, s.MovementModes, s.CompatibleFoodTypes, s.Predator, s.Hydration, s.Perception, s.ThreatSpecies, s.BasalEnergyPerSecond, s.MovementEnergyPerMeter, s.HungerThreshold }),
                        priorConfig.Spawners, priorConfig.Agriculture, priorConfig.WaterSources, enduranceEnabled = false
                    },
                    config.Species, config.Spawners, config.Agriculture, config.Burrows, burrowSpecies = BurrowConfig.ResidentSpecies, config.WaterSources, well = config.Wells,
                    cooldownMigration = "New interval from last successful spawn. No accumulated credits. Human deadline unchanged.",
                    deadlines = simulation.ObserveSpawners().Select(s => new { s.Id, s.Species, s.NextSpawnAt }),
                    previousCropYield = 12, previousMinimumPlots = 1, previousWellCount = 0,
                    previous.ReviewSampleAt
                }, "Ecological recovery and agricultural expansion.", payloadOptions: IndividualPayload.JsonOptions));
            records.Add(history.Record(++sequence, tick, seconds, "event", "WorldObservabilityIntroduced", WorldMetrics.Definition(simulation)));
            records.Add(history.Record(++sequence, tick, seconds, "metric", "WorldMetrics", WorldMetrics.Sample(simulation)));
        }
        if (introduceSurvival)
        {
            migration ??= "Format 13 to 14. Empty general memory, full initial cooldowns from cutover, existing stock grandfathered. New counters begin here.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "SurvivalConfigurationChanged",
                SurvivalConfiguration(simulation.Config), "Distance-based threats, spawn cooldowns, demand-based seed reserves, recovery and individual spatial memory."));
            records.Add(history.Record(++sequence, tick, seconds, "metric", "WorldMetrics", WorldMetrics.Sample(simulation)));
        }
        if (expansion is not null)
        {
            migration = string.IsNullOrWhiteSpace(migration)
                ? "Migrated format 3 to 4, expanded bounds and resources, redistributed excess food without loss, and assigned explicit movement modes to saved movement requests."
                : migration;
            records.Add(history.Record(++sequence, tick, seconds, "event", "WorldExpanded", expansion,
                "Expanded Forever World to 64 by 48 meters with 16 apple trees and 12 berry bushes."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "FoodProductionChanged",
                new { sources = expansion.Food, sourceCapacity = ForeverWorldExpansion.SourceCapacity,
                    appleIntervalSeconds = 192, appleVariationSeconds = 32, berryIntervalSeconds = 184, berryVariationSeconds = 28,
                    discardedFood = 0, existingProductionPhaseMultiplier = 4 },
                "Reduced each source production rate to one quarter and capacity to six. Redistributed excess food to new same-type sources."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "ContentIntroduced",
                new { movementModes = Enum.GetNames<MovementMode>(),
                    species = simulation.Config.Species.Select(species => new { species.Name, species.MovementModes }).ToArray() },
                "Introduced configurable Socialize, Wander, Forage, Run and Flee movement modes."));
        }
        if (foodAdjustment is not null)
            records.Add(history.Record(++sequence, tick, seconds, "event", "FoodProductionChanged",
                new { sources = foodAdjustment, existingProductionDeadlinesPreserved = true },
                "Reduced nominal food production by approximately 25%. Apple intervals are 256 +/- 43 simulated seconds and berry intervals are 245 +/- 37 simulated seconds."));
        if (predators is not null)
        {
            migration ??= "Migrated format 4 to 5, assigned animal perception ranges, and introduced Species C, its spawner, hunting, fleeing and carcasses while preserving existing world state.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "ContentIntroduced", predators,
                "Introduced Species C and its population spawner, limited animal perception, hunting, fleeing and carcasses. No living predators were added during migration."));
        }
        if (behaviorAdjustment is not null)
        {
            migration = string.IsNullOrWhiteSpace(migration)
                ? "Migrated format 5 to 6 with persistent fleeing intentions, predator wander excursions and an independent opportunistic scavenging threshold."
                : migration;
            records.Add(history.Record(++sequence, tick, seconds, "event", "BehaviorAdjusted", behaviorAdjustment,
                "Adjusted prey fleeing persistence and Species C spontaneous wandering and opportunistic scavenging."));
        }
        if (waterIntroduction is not null)
        {
            migration = string.IsNullOrWhiteSpace(migration)
                ? "Migrated format 6 to 7, initialized all existing animals at full hydration, added four unlimited water sources, food hydration and water consumption, and unified animal deaths with persistent carcasses while preserving the existing world boundary."
                : migration;
            records.Add(history.Record(++sequence, tick, seconds, "event", "HydrationIntroduced",
                new { species = waterIntroduction.Species.Select(s => new { s.Name, s.Hydration, s.MovementModes }).ToArray(),
                    waterIntroduction.AnimalsInitialized, initialHydration = "full",
                    waterIntroduction.AppleHydration, waterIntroduction.BerryHydration, waterIntroduction.MeatHydration },
                "Introduced hydration, thirst, dehydration and hydration from food. Existing animals started at full hydration."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "WaterSourcesIntroduced",
                new { sources = waterIntroduction.Sources.Zip(waterIntroduction.WaterSources,
                    (source, settings) => new { source.Id, settings.Position, settings.InteractionRange,
                        settings.HydrationPerDrink, settings.DrinkingDurationSeconds }).ToArray() },
                "Introduced four unlimited spatial water sources and timed drinking activities."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "CarcassLifecycleUnified",
                new { settings = simulation.Config.Carcass,
                    species = simulation.Config.Species.Select(s => new { s.Name, s.CarcassMeatUnits }).ToArray(),
                    existingCarcassesPreserved = simulation.Carcasses.Count, historicalCarcassesCreated = 0,
                    legacyMetadata = "unknown", deadAnimalsRetainedOnMap = false },
                "Unified all animal deaths with one carcass at the death position, configurable meat yields and persisted origin metadata. Existing carcasses were preserved with unknown origin metadata."));
        }
        if (refineBehavior)
        {
            migration ??= "Migrated format 7 to 8, preserving the world boundary, hydration reserves, activity progress and cumulative statistics. Saved search destinations carry forward with their heading. Any in-flight legacy attack continues as recovery with its elapsed time and no retroactive hit.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "HydrationAdjusted",
                new
                {
                    species = simulation.Config.Species.Select(s => new { s.Name, s.Hydration.BasalWaterPerSecond, s.Hydration.WaterPerMeter }).ToArray(),
                    sources = simulation.WaterSources.Select(source => new { source.Id, source.Config.HydrationPerDrink, source.Config.DrinkingDurationSeconds }).ToArray()
                }, "Halved basal and movement water costs. Drinks supply 100 hydration after eight simulated seconds. Current hydration carried forward."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "PredatorAttacksAdjusted",
                new { predators = simulation.Config.Species.Where(s => s.Predator is not null).Select(s => new
                {
                    s.Name, s.Predator!.AttackRange, s.Predator.AttackRecoverySeconds, s.Predator.AttackSuccessProbability
                }).ToArray(), resolution = "activityStart", legacyFailures = previous.Simulation.FailedAttacks },
                "Attacks resolve at activity start with a 1 m range, a 60% success probability and two simulated seconds of recovery."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "EscapeAndSearchAdjusted",
                new { species = simulation.Config.Species.Select(s => new
                {
                    s.Name, s.Behavior.FleeAngleVariationDegrees, s.Behavior.MinSearchLegDistance,
                    s.Behavior.MaxSearchLegDistance, s.Behavior.SearchAngleVariationDegrees
                }).ToArray() },
                "New flee directions vary by up to 30 degrees. Food and water searches use persistent directional Forage legs of 8 to 16 m with up to 30 degrees of variation."));
        }
        if (humanIntroduction is not null)
        {
            migration ??= "Migrated format 8 to 9, expanded the world to 96 by 72 meters, added resources, reusable inventories, shared food storage, and a human species and ordinary population spawner. Existing state and history carried forward at the saved boundary.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "WorldExpanded",
                new { humanIntroduction.PreviousWidth, humanIntroduction.PreviousHeight, humanIntroduction.Width, humanIntroduction.Height,
                    humanIntroduction.PlacementSeed, humanIntroduction.AddedFoodSourceIds, humanIntroduction.AddedWaterSourceIds,
                    appleTrees = 28, berryBushes = 20, waterSources = 7 },
                "Expanded Forever World to 96 by 72 meters with 28 apple trees, 20 berry bushes and seven water sources."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "HumansIntroduced", humanIntroduction,
                "Introduced humans through an asynchronous population spawner with a minimum population of three."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "InventoriesIntroduced",
                new { resourceTypes = new[] { FoodType.Apple, FoodType.Berry }, humanIntroduction.Human.Human,
                    activities = new[] { "Gather", "ConsumeFromInventory", "Deposit", "Withdraw" } },
                "Introduced reusable inventories, gathering, carried food consumption and atomic resource transfers."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "SharedStorageIntroduced",
                new { humanIntroduction.StorageId, humanIntroduction.Storage },
                "Introduced freely accessible shared food storage near the human spawner and water."));
        }
        if (settlementIntroduction is not null)
        {
            migration ??= "Migrated format 9 to 10, established First Settlement around the existing shared storage, assigned human homes and the human spawner, and introduced the day/night cycle derived from preserved simulated time.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "SettlementEstablished", settlementIntroduction,
                "Established First Settlement around the existing shared storage and assigned existing humans and their spawner."));
            records.Add(history.Record(++sequence, tick, seconds, "event", "DayNightCycleIntroduced",
                new { settings = settlementIntroduction.DayNight, current = simulation.WorldTime,
                    humans = simulation.Config.Species.Where(species => species.Human is not null)
                        .Select(species => new { species.Name, species.Human }).ToArray() },
                "Introduced a day/night cycle derived from elapsed simulated time and configurable human daily behavior weights."));
        }
        if (addObservability)
        {
            migration ??= "Migrated to format 11. New measurements begin at the saved boundary. Existing identities, ages and origins carry forward.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "WorldObservabilityIntroduced",
                WorldMetrics.Definition(simulation), "Introduced individual histories and simulated-time measurements."));
            // Close existing counters and provide a zero boundary only for newly instrumented series.
            records.Add(history.Record(++sequence, tick, seconds, "metric", "WorldMetrics", WorldMetrics.Sample(simulation)));
        }
        if (builderIntroduction is not null)
        {
            migration ??= "Migrated format 11 to 12 with new material sources and storage, and display names for living humans.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "BuildersIntroduced", builderIntroduction,
                "Introduced material gathering, stone axe crafting, and cooperative shelter construction."));
            records.Add(history.Record(++sequence, tick, seconds, "metric", "WorldMetrics", WorldMetrics.Sample(simulation)));
        }
        if (agricultureIntroduction is not null)
        {
            migration ??= "Migrated format 12 to 13 with six wild seed sources and agricultural capabilities. Cultivation begins through ordinary human activities.";
            records.Add(history.Record(++sequence, tick, seconds, "event", "AgricultureIntroduced", agricultureIntroduction,
                "Introduced wild root vegetable seed sources, reusable farm plots and cultivation."));
            records.Add(history.Record(++sequence, tick, seconds, "metric", "WorldMetrics", WorldMetrics.Sample(simulation)));
        }
        var nextMetricAt = previous.NextMetricAt;
        var metricsIntervalSeconds = metricsInterval ?? previous.MetricsIntervalSeconds;
        if (metricsIntervalSeconds != previous.MetricsIntervalSeconds)
        {
            nextMetricAt = seconds + metricsIntervalSeconds;
            records.Add(history.Record(++sequence, tick, seconds, "event", "ConfigurationChanged",
                new { setting = "metricsIntervalSeconds", previousValue = previous.MetricsIntervalSeconds, value = metricsIntervalSeconds },
                $"Metrics interval changed to {metricsIntervalSeconds:g} simulated seconds."));
        }
        if (!string.IsNullOrWhiteSpace(migration))
            records.Add(history.Record(++sequence, tick, seconds, "event", "SaveMigrated",
                new { formatVersion = SaveFormatVersion, migration }, migration));
        await history.AppendAsync(records.ToArray());
        await store.WriteAsync(previous with
        {
            FormatVersion = SaveFormatVersion, ApplicationVersion = ApplicationVersion, IsRunning = false, SavedAtUtc = now, HistoryCursor = history.PublishedCursor,
            MetricsIntervalSeconds = metricsIntervalSeconds, NextMetricAt = nextMetricAt
        });
        Console.WriteLine($"Prepared paused world {previous.Id} at tick {simulation.Clock.Tick} for {ApplicationVersion}.");
    }

    internal static WorldSave UpgradeSurvival(WorldSave previous)
    {
        var world = previous.Simulation;
        if (previous.FormatVersion != 13 || previous.IsRunning || world.Config.Agriculture is null ||
            world.Spawners.Length != world.Config.Spawners.Length)
            throw new InvalidDataException("Expected a paused format 13 agricultural world.");
        var spawners = world.Config.Spawners.Select(s => s with
            { CooldownSeconds = SpawnerConfig.SurvivalReleaseCooldown(s.Species) }).ToArray();
        var stores = world.Config.Storages.Select(s => s.AcceptedTypes.Contains(FoodType.RootVegetableSeed)
            ? s with { AcceptanceLimits = new Dictionary<FoodType, int> { [FoodType.RootVegetableSeed] = 25 } }
            : s).ToArray();
        return previous with
        {
            FormatVersion = SaveFormatVersion,
            ReviewSampleAt = (world.Tick + Math.Round(7 * world.Config.DayNight.DayLengthSeconds / world.Config.TickSeconds)) * world.Config.TickSeconds,
            Simulation = world with
            {
                Config = world.Config with { Spawners = spawners, Storages = stores },
                Spawners = world.Spawners.Select((state, index) => state with
                    { NextSpawnAt = world.SimulatedSeconds + spawners[index].CooldownSeconds }).ToArray()
            }
        };
    }

    private static object SurvivalConfiguration(EcosystemConfig config) => new
    {
        spawners = config.Spawners.Select(s => new { s.Species, s.CooldownSeconds, s.MinimumPopulation, s.DecisionIntervalSeconds }),
        threats = config.Species.Select(s =>
        {
            var ranges = ForagingController.ThreatRanges(s);
            return new { species = s.Name, awareness = s.Perception.Predators, ranges.Avoidance, ranges.Escape, s.Behavior.CriticalThreatNeedFraction };
        }),
        config.Diagnostics.CriticalReserveFraction,
        cropGrowthSeconds = config.Agriculture?.Crop.GrowthDurationSeconds,
        seedReserveMultiplier = config.Agriculture?.SeedReserveMultiplier,
        seedAdmissionLimit = config.Storages.FirstOrDefault(s => s.AcceptedTypes.Contains(FoodType.RootVegetableSeed))
            ?.AcceptanceLimits?.GetValueOrDefault(FoodType.RootVegetableSeed)
    };

    private static void IntroduceMovementModes(JsonObject save)
    {
        var simulation = save["simulation"]?.AsObject() ?? throw new InvalidDataException("Missing simulation.");
        var config = simulation["config"]?.AsObject() ?? throw new InvalidDataException("Missing configuration.");
        var species = config["species"]?.AsArray() ?? throw new InvalidDataException("Missing species.");
        foreach (var definition in species)
            definition!["movementModes"] = JsonSerializer.SerializeToNode(new MovementModeConfig(), JsonOptions);

        var animals = simulation["animals"]?.AsArray() ?? throw new InvalidDataException("Missing animals.");
        foreach (var animal in animals)
        {
            var plan = animal?["actor"]?["plan"]?.AsObject() ?? throw new InvalidDataException("Missing animal plan.");
            var purpose = animal!["behavior"]?["kind"]?.GetValue<string>();
            var mode = purpose is "Socialize" or "Wander" or "Forage" ? purpose : "Forage";
            if (plan["current"]?["request"] is JsonObject current) AddMode(current, mode);
            if (plan["remaining"] is JsonArray remaining)
                foreach (var request in remaining.OfType<JsonObject>()) AddMode(request, mode);
        }
        save["formatVersion"] = SaveFormatVersion;

        static void AddMode(JsonObject request, string purpose)
        {
            if (request["kind"]?.GetValue<string>() == "moveTo")
                request["mode"] = request["sourceId"] is null ? purpose : "Forage";
        }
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
