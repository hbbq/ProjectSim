using System.Text.Json;

internal sealed record HistorianEvidence(
    DateTimeOffset? AtUtcStart, DateTimeOffset? AtUtcEnd, bool HasEvidence,
    HistorianSampling Sampling, HistorianMetricSummary[] Statistics,
    HistorianEventReference[] Events, string[] Limitations, string? StartApplicationVersion,
    HistorianPopulationBalance[]? PopulationBalances = null,
    HistorianLifecycleCount[]? LifecycleCounts = null, HistorianEventReference[]? SelectedIndividuals = null,
    HistorianDefinitionChange[]? DefinitionChanges = null, HistorianMetricSummary[]? DaylightStatistics = null,
    HistorianDeathAggregate[]? IndividualDeathAggregates = null,
    HistorianSpawnCohort[]? SpawnCohorts = null);

internal sealed record HistorianSpawnCohort(string Species, int RecordedSpawns, int DeathsWithinPeriod,
    int DeathsWithAge, double? MinimumAgeAtDeathSeconds, double? AverageAgeAtDeathSeconds, double? MaximumAgeAtDeathSeconds);

internal sealed record HistorianPopulationBalance(string Species, double FromSeconds, double ToSeconds,
    decimal? InitialPopulation, decimal? FinalPopulation, decimal? NaturalBirths, decimal? ArtificialSpawns,
    decimal? Deaths, decimal? LargestTurnover, double? TurnoverFromSeconds, double? TurnoverToSeconds);
internal sealed record HistorianLifecycleCount(string Type, string Species, string? Cause, int Count);
internal sealed record HistorianDefinitionChange(string Type, double SimulatedSeconds, JsonElement Payload);
internal sealed record HistorianDeathAggregate(string Species, string? Cause, int Count, double? MinimumAgeSeconds,
    double? MaximumAgeSeconds, double? AverageAgeSeconds, int FullLifetimeRecords, int PartialLifetimeRecords,
    double? RecordedLifetimeObservedSeconds, double? RecordedLifetimeHungrySeconds, double? RecordedLifetimeThirstySeconds,
    IReadOnlyDictionary<string, int>? IntentionsAtDeath = null, double? RecordedLifetimeFleeingSeconds = null,
    double? RecordedLifetimeCriticalSatietySeconds = null, double? RecordedLifetimeCriticalHydrationSeconds = null,
    HistorianDeathDistance[]? RecordedDistances = null);
internal sealed record HistorianDeathDistance(string Category, int Count, double MinimumMeters, double AverageMeters);

internal sealed record HistorianSampling(
    int MetricSamples, double? FirstSampleSeconds, double? LastSampleSeconds,
    double? MaximumGapSeconds, int EventCount, int OmittedEvents);

internal sealed record HistorianMetricSummary(
    string Metric, IReadOnlyDictionary<string, string> Dimensions, string Kind,
    int SampleCount, int MissingSamples, decimal? Initial, decimal? Final,
    decimal? Minimum, decimal? Maximum, decimal? Average, decimal? Delta,
    int CounterResets, double? ObservedFromSeconds, double? ObservedToSeconds,
    double? BaselineSeconds, string? Measurement = null);

internal sealed record HistorianEventReference(
    string Id, string Type, double SimulatedSeconds, DateTimeOffset AtUtc,
    string? Description, JsonElement Payload);

internal static class HistorianFacts
{
    private const int EventLimit = 200;
    private const int EventPayloadLimit = 4096;
    private static readonly string[] DefinitionTypes =
    [
        "WorldObservabilityIntroduced", "BuildersIntroduced", "AgricultureIntroduced", "ConfigurationChanged",
        "ApplicationUpgraded", "SurvivalConfigurationChanged", "EcologicalRecoveryConfigured"
    ];
    private static readonly HashSet<string> Counters = new(StringComparer.Ordinal)
    {
        "population.natural_births", "population.spawned", "population.deaths",
        "human.population.natural_births", "human.population.spawned", "human.population.deaths",
        "water.drinks_completed", "hunting.attacks_succeeded", "hunting.attacks_failed",
        "hunting.attacks_failed_probability", "hunting.attacks_failed_eligibility",
        "resources.gathered", "resources.consumed", "resources.deposited", "resources.withdrawn",
        "animal.observed_seconds", "animal.hungry_seconds", "animal.thirsty_seconds",
        "animal.critical_reserve_seconds", "animal.critical_satiety_seconds", "animal.critical_hydration_seconds",
        "food.consumed", "water.hydration_received",
        "hunting.attacks_rejected", "storage.transferred", "materials.gathered", "materials.deposited", "materials.withdrawn",
        "tools.crafted", "construction.projects_initiated", "construction.work_seconds", "buildings.completed",
        "shelter.occupied_seconds", "shelter.resting_seconds",
        "agriculture.seeds_gathered", "agriculture.plots_established", "agriculture.crops_sown", "agriculture.crops_matured",
        "agriculture.food_harvested", "agriculture.seeds_harvested", "agriculture.work_seconds", "agriculture.food_produced",
        "agriculture.root_vegetables_consumed", "agriculture.resources_deposited", "agriculture.resources_withdrawn",
        "animal.intention_seconds", "threat.aware_seconds", "threat.avoidance_seconds",
        "threat.critical_seconds", "threat.critical_flee_seconds", "threat.food_interruptions", "threat.water_interruptions",
        "spawner.cooldown_restrictions", "memory.destinations", "memory.successes", "memory.misses",
        "agriculture.seeds_withdrawn", "dropped_resources.recovered",
        "endurance.exhausted_seconds", "endurance.sprint_seconds", "endurance.recovery_seconds",
        "agriculture.expanded_crops_matured", "agriculture.expanded_food_harvested",
        "endurance.observed_seconds", "endurance.reserve_seconds", "spawner.predator_deferrals", "spawned.deaths", "spawned.survival_seconds",
        "burrow.attempts", "burrow.entries", "burrow.exits", "burrow.occupied_seconds",
        "well.started", "well.completed", "water.well_drinks", "water.natural_drinks",
        "water.source_drinks", "water.source_hydration"
    };

    public static HistorianEvidence Build(TimelineHistory history, double start, double end,
        bool metrics, bool events, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(start) || !double.IsFinite(end) || start < 0 || end <= start)
            throw new ArgumentException("A finite positive reporting interval is required.");

        var summaries = new Dictionary<string, MetricAccumulator>(StringComparer.Ordinal);
        var selectedEvents = new List<HistoryRecord>();
        var selectedIndividuals = new List<HistoryRecord>();
        var lifecycleCounts = new Dictionary<(string Type, string Species, string? Cause), int>();
        var deathAggregates = new Dictionary<(string Species, string? Cause), DeathAccumulator>();
        var spawnedIndividuals = new Dictionary<int, SpawnCohortAccumulator>();
        var spawnCohorts = new Dictionary<string, SpawnCohortAccumulator>(StringComparer.Ordinal);
        var populations = new Dictionary<string, PopulationAccumulator>(StringComparer.Ordinal);
        var daylightSummaries = new Dictionary<string, MetricAccumulator>(StringComparer.Ordinal);
        var phaseSamples = new Dictionary<string, int>(StringComparer.Ordinal);
        var definitionChanges = new List<HistorianDefinitionChange>();
        var limitations = new List<string>();
        var metricSamples = 0;
        var eventCount = 0;
        var malformedMetrics = 0;
        var oversizedEvents = 0;
        var historyGaps = 0;
        var definitionBoundaryCount = 0;
        double? firstSample = null;
        double? lastSample = null;
        double? maximumGap = null;
        DateTimeOffset? firstUtc = null;
        DateTimeOffset? lastUtc = null;
        var baseline = metrics ? history.LatestAtOrBefore("metric", start, "WorldMetrics") : null;
        if (baseline is not null) AddMetricRecord(baseline, isBaseline: true);

        var versionRecord = history.LatestAtOrBefore("event", start, "ApplicationUpgraded") ??
            history.LatestAtOrBefore("event", start, "WorldCreated");
        var startVersion = ReadVersion(versionRecord);
        foreach (var type in DefinitionTypes)
        {
            var definitionBaseline = history.LatestAtOrBefore("event", start, type);
            if (definitionBaseline is not null) AddDefinitionChange(definitionBaseline);
        }
        HistoryCursor? cursor = null;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = history.Query(null, start, end, cursor, 1000);
            foreach (var record in page.Records)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // The exact end sample is available for counter deltas. Events and sampled values use [start, end).
                lastUtc = lastUtc is null || record.AtUtc > lastUtc ? record.AtUtc : lastUtc;
                if (record.SimulatedSeconds < end)
                {
                    firstUtc = firstUtc is null || record.AtUtc < firstUtc ? record.AtUtc : firstUtc;
                    if (record.Category == "event")
                    {
                        if (DefinitionTypes.Contains(record.Type))
                        {
                            AddDefinitionChange(record);
                        }
                        if (record.Type == "HistoryGap") historyGaps++;
                        if (events)
                        {
                            eventCount++;
                            SelectEvent(record, selectedEvents);
                        }
                    }
                    if (events && record.Category == "lifecycle")
                    {
                        var species = ReadString(record.Payload, "species") ?? "unknown";
                        var cause = ReadCause(record.Payload);
                        var key = (record.Type, species, cause);
                        lifecycleCounts[key] = lifecycleCounts.GetValueOrDefault(key) + 1;
                        if (record.Type == "ArtificialSpawn" && ReadId(record.Payload) is int spawnedId)
                        {
                            if (!spawnCohorts.TryGetValue(species, out var cohort))
                                spawnCohorts.Add(species, cohort = new());
                            if (spawnedIndividuals.TryAdd(spawnedId, cohort))
                                cohort.CountSpawn();
                        }
                        if (record.Type == "Death")
                        {
                            if (ReadId(record.Payload) is int deceasedId && spawnedIndividuals.Remove(deceasedId, out var cohort))
                                cohort.CountDeath(Age(record));
                            if (!deathAggregates.TryGetValue((species, cause), out var aggregate))
                                deathAggregates.Add((species, cause), aggregate = new());
                            aggregate.Add(record.Payload);
                        }
                        SelectIndividual(record, selectedIndividuals, species, cause);
                    }
                }
                if (metrics && record.Category == "metric" && record.Type == "WorldMetrics")
                {
                    if (record.SimulatedSeconds < end)
                    {
                        metricSamples++;
                        firstSample ??= record.SimulatedSeconds;
                        if (lastSample is double previous)
                            maximumGap = Math.Max(maximumGap ?? 0, record.SimulatedSeconds - previous);
                        lastSample = record.SimulatedSeconds;
                    }
                    AddMetricRecord(record, isBaseline: false);
                }
            }
            if (page.Records.Count < 1000) break;
            cursor = page.NextCursor;
        }

        if (firstSample is double first && lastSample is double last)
            maximumGap = Math.Max(maximumGap ?? 0, Math.Max(first - start, end - last));

        var statistics = summaries.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Value.Summarize(metricSamples)).ToArray();
        if (metrics)
        {
            limitations.Add("Sampled summaries are arithmetic means of recorded samples, not time-weighted averages. Missing fields are unmeasured, not zero. Samples at the exclusive end are used only for counter deltas.");
            if (metricSamples == 0) limitations.Add("No metric samples exist inside this period.");
            if (baseline is null) limitations.Add("No metric sample is available at or before the period start. Initial counter changes are unavailable.");
            else if (baseline.SimulatedSeconds < start)
                limitations.Add($"The initial counter baseline is sampled at simulated second {baseline.SimulatedSeconds:R}, before the period start. Deltas cover their stated observed interval and may include changes before this period.");
            if (statistics.Any(statistic => statistic.MissingSamples > 0))
                limitations.Add("Some metric dimensions are absent from one or more samples, including fields introduced by later application versions or metrics omitted for empty groups. Their summaries use only observed values.");
            if (statistics.Any(statistic => statistic.Kind == "counter" && statistic.ObservedToSeconds != end))
                limitations.Add("Some counter endpoints precede the period end. Deltas cover the observed interval only, without extrapolation.");
            if (statistics.Any(statistic => statistic.CounterResets > 0))
                limitations.Add("Counter decreases were treated as resets. Deltas add the new value after each reset and are lower bounds if activity occurred before an unobserved reset.");
            if (statistics.Any(statistic => statistic.Kind == "counter" && statistic.BaselineSeconds is null))
                limitations.Add("Some counters have no start baseline. Their delta, when available, begins at the first in-period observation.");
            if (statistics.Any(statistic => statistic.Metric == "threat.aware_seconds"))
                limitations.Add("Threat awareness measures perceived contact, including the avoidance band. Avoidance measures exposure between avoidance and immediate-escape distances. Flee is a distinct intention and can continue after contact is lost.");
            if (statistics.Any(statistic => statistic.Metric == "memory.destinations"))
                limitations.Add("Memory destinations count initiated visits. Success is revalidation of a usable target, while a miss is an unavailable target when rechecked. Interruptions and interval boundaries can separate visits from their outcomes.");
            if (malformedMetrics > 0) limitations.Add($"Skipped {malformedMetrics} unrecognized or invalid metric entries. Historical schema fields were not inferred.");
        }
        if (historyGaps > 0) limitations.Add($"The journal records {historyGaps} HistoryGap events inside this period. Missing historical activity cannot be reconstructed.");
        if (eventCount > selectedEvents.Count)
            limitations.Add($"Event input is limited to {EventLimit} references. {eventCount - selectedEvents.Count} events were omitted, prioritizing upgrades, introductions, configuration changes and population milestones.");
        var eventReferences = selectedEvents.OrderBy(record => record.Sequence).Select(record =>
        {
            var payload = record.Payload.Clone();
            if (payload.GetRawText().Length > EventPayloadLimit)
            {
                oversizedEvents++;
                payload = JsonSerializer.SerializeToElement(new { omitted = true, reason = "Event payload exceeds historian input limit. Retrieve the event by its reference for complete content." });
            }
            return new HistorianEventReference($"{record.TimelineId}:{record.Sequence}", record.Type,
                record.SimulatedSeconds, record.AtUtc, record.Description, payload);
        }).ToArray();
        if (oversizedEvents > 0) limitations.Add($"{oversizedEvents} event payloads exceed the input limit. Their event identities, types, descriptions and timestamps are retained.");
        if (lifecycleCounts.Count > 0)
            limitations.Add("Lifecycle counts cover recorded events in this interval. Selected individual records contain at most two examples per lifecycle kind, species and cause, with 24 examples overall. Deaths take priority, with the shortest and longest recorded lifespans retained within each group. Examples contain at most six recent diagnostic entries and bounded fields. Earlier unrecorded biographies remain unavailable.");
        if (deathAggregates.Count > 0)
            limitations.Add("IndividualDeathAggregates summarizes individuals who died within this interval. RecordedLifetime exposure totals cover each individual's instrumented life, which can begin before this report. FullLifetimeRecords and PartialLifetimeRecords distinguish coverage. Distance summaries include only deaths with a recorded distance for that category. These totals describe the deceased cohort and must not be used as period-wide population exposure.");
        if (spawnCohorts.Count > 0)
            limitations.Add("SpawnCohorts matches journal-recorded artificial spawns within the interval with their recorded deaths before the interval ends. Living individuals and missing deaths are censored at the boundary. Mean age at death describes the observed deaths only.");
        if (definitionChanges.Count > 0)
            limitations.Add("DefinitionChanges identifies recorded instrumentation, configuration and application boundaries, including the latest known boundary of each type before this period. Period-wide summaries can cross these boundaries. Compare measurements within compatible definitions, and retrieve narrower intervals for comparisons across a changed definition. Newly introduced cumulative counters begin at instrumentation, with absent earlier fields left unknown. Daylight dimensions on elapsed-time and consumption counters describe the phase when the measurement accumulated.");
        if (definitionBoundaryCount > definitionChanges.Count)
            limitations.Add($"Definition context is limited to 50 boundaries. {definitionBoundaryCount - definitionChanges.Count} older in-period boundaries were omitted.");
        if (populations.Count > 0)
            limitations.Add("Population balance uses matching observed sample boundaries. Turnover is natural births plus artificial spawns plus deaths between consecutive complete counter samples. Intervals with missing or decreasing counters have unknown turnover. Stable sampled population can coexist with turnover between samples.");
        if (daylightSummaries.Count > 0)
            limitations.Add("DaylightStatistics groups instantaneous samples using the recorded active world.daylight_phase indicator. Phase averages are arithmetic sample means. Phase exposure counters in Statistics measure accumulated simulated time. Historical samples without a recorded phase remain ungrouped.");
        limitations.Add("UTC timestamps identify available journal observations. Exact UTC times of simulated period boundaries are unavailable unless a record exists there. The visible timeline lineage supplies all evidence.");
        return new(firstUtc, lastUtc, metricSamples > 0 || eventCount > 0 || lifecycleCounts.Count > 0,
            new(metricSamples, firstSample, lastSample, maximumGap, eventCount, eventCount - selectedEvents.Count),
            statistics, eventReferences, limitations.ToArray(), startVersion,
            populations.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => pair.Value.Summarize(pair.Key)).ToArray(),
            lifecycleCounts.OrderBy(pair => pair.Key.Species, StringComparer.Ordinal).ThenBy(pair => pair.Key.Type, StringComparer.Ordinal)
                .ThenBy(pair => pair.Key.Cause, StringComparer.Ordinal).Select(pair => new HistorianLifecycleCount(pair.Key.Type, pair.Key.Species, pair.Key.Cause, pair.Value)).ToArray(),
            selectedIndividuals.Select(record => new HistorianEventReference($"{record.TimelineId}:{record.Sequence}", record.Type,
                record.SimulatedSeconds, record.AtUtc, record.Description, CompactIndividual(record.Payload))).ToArray(),
            definitionChanges.ToArray(), daylightSummaries.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Value.Summarize(phaseSamples[pair.Value.Phase!])).ToArray(),
            deathAggregates.OrderBy(pair => pair.Key.Species, StringComparer.Ordinal).ThenBy(pair => pair.Key.Cause, StringComparer.Ordinal)
                .Select(pair => pair.Value.Summarize(pair.Key.Species, pair.Key.Cause)).ToArray(),
            spawnCohorts.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Value.Summarize(pair.Key)).ToArray());

        void AddDefinitionChange(HistoryRecord record)
        {
            if (definitionChanges.Any(change => change.Type == record.Type && change.SimulatedSeconds == record.SimulatedSeconds)) return;
            definitionBoundaryCount++;
            if (definitionChanges.Count == 50) definitionChanges.RemoveAt(3);
            var payload = record.Type == "EcologicalRecoveryConfigured"
                ? HistorianConfiguration.Recovery(record.Payload, includePrevious: record.SimulatedSeconds >= start)
                : record.Payload.GetRawText().Length <= EventPayloadLimit
                    ? record.Payload.Clone()
                    : JsonSerializer.SerializeToElement(new { omitted = true, reason = "Retrieve this configuration boundary for complete settings." });
            definitionChanges.Add(new(record.Type, record.SimulatedSeconds, payload));
        }

        void AddMetricRecord(HistoryRecord record, bool isBaseline)
        {
            if (record.Payload.ValueKind != JsonValueKind.Array)
            {
                malformedMetrics++;
                return;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var populationPoints = new Dictionary<string, Dictionary<string, decimal>>(StringComparer.Ordinal);
            var activePhases = record.Payload.EnumerateArray().Where(point => TryReadPoint(point, out var metric,
                out var dimensions, out var value) && metric == "world.daylight_phase" && value == 1 && dimensions.ContainsKey("daylightPhase"))
                .Select(point => point.GetProperty("dimensions").GetProperty("daylightPhase").GetString()!).ToArray();
            var phase = activePhases.Length == 1 ? activePhases[0] : null;
            if (phase is not null && !isBaseline && record.SimulatedSeconds < end)
                phaseSamples[phase] = phaseSamples.GetValueOrDefault(phase) + 1;
            foreach (var point in record.Payload.EnumerateArray())
            {
                if (!TryReadPoint(point, out var metric, out var dimensions, out var value))
                {
                    malformedMetrics++;
                    continue;
                }
                var key = JsonSerializer.Serialize(new { metric, dimensions });
                if (!seen.Add(key))
                {
                    malformedMetrics++;
                    continue;
                }
                if (metric is "population.living" or "population.natural_births" or "population.spawned" or "population.deaths" &&
                    (dimensions.Count == 0 || dimensions.Count == 1 && dimensions.ContainsKey("species")))
                {
                    var species = dimensions.GetValueOrDefault("species") ?? "all species";
                    if (!populationPoints.TryGetValue(species, out var values)) populationPoints.Add(species, values = []);
                    values[metric] = value;
                }
                if (!summaries.TryGetValue(key, out var accumulator))
                {
                    accumulator = new(metric, dimensions, Counters.Contains(metric));
                    summaries.Add(key, accumulator);
                }
                if (isBaseline) accumulator.SetBaseline(record.SimulatedSeconds, value);
                else accumulator.Add(record.SimulatedSeconds, value, start, end);
                if (phase is not null && !isBaseline && record.SimulatedSeconds < end &&
                    metric != "world.daylight_phase" && !Counters.Contains(metric) && !dimensions.ContainsKey("daylightPhase"))
                {
                    var phaseDimensions = new SortedDictionary<string, string>(dimensions.ToDictionary(pair => pair.Key, pair => pair.Value), StringComparer.Ordinal)
                        { ["daylightPhase"] = phase };
                    var phaseKey = JsonSerializer.Serialize(new { metric, dimensions = phaseDimensions });
                    if (!daylightSummaries.TryGetValue(phaseKey, out var phaseAccumulator))
                        daylightSummaries.Add(phaseKey, phaseAccumulator = new(metric, phaseDimensions, false));
                    phaseAccumulator.Add(record.SimulatedSeconds, value, start, end);
                }
            }
            foreach (var (species, values) in populationPoints)
            {
                if (!populations.TryGetValue(species, out var accumulator)) populations.Add(species, accumulator = new());
                accumulator.Add(record.SimulatedSeconds, values);
            }
        }
    }

    private static int? ReadId(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("id", out var id) &&
        id.ValueKind == JsonValueKind.Number && id.TryGetInt32(out var value) ? value : null;

    private sealed class SpawnCohortAccumulator
    {
        private int spawned;
        private int deaths;
        private int withAge;
        private double ageSum;
        private double? minimum;
        private double? maximum;

        public void CountSpawn() => spawned++;

        public void CountDeath(double? age)
        {
            deaths++;
            if (age is not { } value || !double.IsFinite(value) || value < 0) return;
            withAge++;
            ageSum += value;
            minimum = minimum is null ? value : Math.Min(minimum.Value, value);
            maximum = maximum is null ? value : Math.Max(maximum.Value, value);
        }

        public HistorianSpawnCohort Summarize(string species) => new(species, spawned, deaths, withAge,
            minimum, withAge > 0 ? ageSum / withAge : null, maximum);
    }

    private static string? ReadString(JsonElement payload, string name) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static string? ReadCause(JsonElement payload) => ReadString(payload, "cause") ??
        (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("death", out var death)
            ? ReadString(death, "cause") : null);

    private static void SelectIndividual(HistoryRecord record, List<HistoryRecord> selected, string species, string? cause)
    {
        var group = selected.Where(item => item.Type == record.Type && ReadString(item.Payload, "species") == species &&
            ReadCause(item.Payload) == cause).ToArray();
        if (group.Length >= 2)
        {
            if (record.Type != "Death") return;
            var extremes = group.Append(record).OrderBy(Age).ToArray();
            var middle = extremes[1];
            if (middle == record) return;
            selected.Remove(middle);
        }
        if (selected.Count >= 24)
        {
            if (record.Type != "Death") return;
            var ordinary = selected.FindIndex(item => item.Type != "Death");
            if (ordinary < 0) return;
            selected.RemoveAt(ordinary);
        }
        selected.Add(record);

    }

    private static double? Age(HistoryRecord item) => item.Payload.TryGetProperty("death", out var death) &&
        death.ValueKind == JsonValueKind.Object && death.TryGetProperty("ageSeconds", out var age) &&
        age.ValueKind == JsonValueKind.Number && age.TryGetDouble(out var value) ? value : null;

    private static JsonElement CompactIndividual(JsonElement payload)
    {
        if (payload.ValueKind != JsonValueKind.Object) return JsonSerializer.SerializeToElement(new { unavailable = true });
        var fields = new Dictionary<string, object?>();
        foreach (var name in new[] { "id", "displayName", "species", "position", "simulatedSeconds", "birthSimulatedSeconds",
            "birthPosition", "origin", "parentIds", "parentageKnown", "spawnerId", "cause", "death", "lifetime" })
            if (payload.TryGetProperty(name, out var value))
                fields[name] = name == "lifetime" ? CompactLifetime(value) : value.GetRawText().Length <= 3000 ? value.Clone() :
                    JsonSerializer.SerializeToElement(new { omitted = true, reason = "Retrieve this lifecycle record for complete detail." });
        if (payload.TryGetProperty("diagnostics", out var diagnostics) && diagnostics.ValueKind == JsonValueKind.Array)
            fields["diagnostics"] = diagnostics.EnumerateArray().TakeLast(6)
                .Where(entry => entry.GetRawText().Length <= 600).Select(entry => entry.Clone()).ToArray();
        var compact = JsonSerializer.SerializeToElement(fields);
        if (compact.GetRawText().Length <= 8000) return compact;
        fields["diagnostics"] = new { omitted = true, reason = "Retrieve this lifecycle record for recent diagnostics." };
        return JsonSerializer.SerializeToElement(fields);
    }

    private static JsonElement CompactLifetime(JsonElement lifetime)
    {
        if (lifetime.ValueKind != JsonValueKind.Object || lifetime.GetRawText().Length <= 3000) return lifetime.Clone();
        var fields = new Dictionary<string, object?> { ["compacted"] = true };
        foreach (var field in lifetime.EnumerateObject())
        {
            if (field.Value.ValueKind == JsonValueKind.Array)
            {
                fields[field.Name + "Count"] = field.Value.GetArrayLength();
                fields[field.Name] = field.Value.EnumerateArray().Take(16).Select(value => value.Clone()).ToArray();
            }
            else if (field.Value.GetRawText().Length <= 1500) fields[field.Name] = field.Value.Clone();
        }
        return JsonSerializer.SerializeToElement(fields);
    }

    private static double? ReadNumber(JsonElement payload, string property) =>
        payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty(property, out var number) &&
        number.ValueKind == JsonValueKind.Number && number.TryGetDouble(out var value) && double.IsFinite(value) ? value : null;

    private sealed class DeathAccumulator
    {
        private int count;
        private int ageCount;
        private double ageSum;
        private double? minimumAge;
        private double? maximumAge;
        private int full;
        private int partial;
        private double? observed;
        private double? hungry;
        private double? thirsty;
        private double? fleeing;
        private double? criticalSatiety;
        private double? criticalHydration;
        private readonly Dictionary<string, int> intentions = new(StringComparer.Ordinal);
        private readonly Dictionary<string, (int Count, double Min, double Sum)> distances = new(StringComparer.Ordinal);

        public void Add(JsonElement individual)
        {
            count++;
            if (individual.TryGetProperty("death", out var death))
            {
                if (ReadNumber(death, "ageSeconds") is double age)
                {
                    ageCount++;
                    ageSum += age;
                    minimumAge = Math.Min(minimumAge ?? age, age);
                    maximumAge = Math.Max(maximumAge ?? age, age);
                }
                if (ReadString(death, "intention") is { } intention)
                    intentions[intention] = intentions.GetValueOrDefault(intention) + 1;
                foreach (var field in new[] { "threatDistance", "foodDistance", "waterDistance", "rememberedFoodDistance", "rememberedWaterDistance" })
                {
                    if (ReadNumber(death, field) is not double distance || distance < 0) continue;
                    var (count, minimum, sum) = distances.GetValueOrDefault(field, (0, distance, 0));
                    distances[field] = (count + 1, Math.Min(minimum, distance), sum + distance);
                }
            }
            if (!individual.TryGetProperty("lifetime", out var lifetime) || lifetime.ValueKind != JsonValueKind.Object) return;
            if (lifetime.TryGetProperty("fullLifetime", out var coverage))
            {
                if (coverage.ValueKind == JsonValueKind.True) full++;
                if (coverage.ValueKind == JsonValueKind.False) partial++;
            }
            if (ReadNumber(lifetime, "observedSeconds") is double seconds) observed = (observed ?? 0) + seconds;
            if (ReadNumber(lifetime, "hungrySeconds") is double hunger) hungry = (hungry ?? 0) + hunger;
            if (ReadNumber(lifetime, "thirstySeconds") is double thirst) thirsty = (thirsty ?? 0) + thirst;
            if (ReadNumber(lifetime, "criticalSatietySeconds") is double lowSatiety)
                criticalSatiety = (criticalSatiety ?? 0) + lowSatiety;
            if (ReadNumber(lifetime, "criticalHydrationSeconds") is double lowHydration)
                criticalHydration = (criticalHydration ?? 0) + lowHydration;
            if (lifetime.TryGetProperty("intentionSeconds", out var lifeIntentions) && lifeIntentions.ValueKind == JsonValueKind.Object)
                fleeing = (fleeing ?? 0) + (ReadNumber(lifeIntentions, "Flee") ?? 0);
        }

        public HistorianDeathAggregate Summarize(string species, string? cause) => new(species, cause, count,
            minimumAge, maximumAge, ageCount == 0 ? null : ageSum / ageCount, full, partial, observed, hungry, thirsty,
            intentions.Count == 0 ? null : new SortedDictionary<string, int>(intentions, StringComparer.Ordinal),
            fleeing, criticalSatiety, criticalHydration,
            distances.Count == 0 ? null : distances.OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => new HistorianDeathDistance(entry.Key, entry.Value.Count, entry.Value.Min, entry.Value.Sum / entry.Value.Count)).ToArray());
    }

    private sealed class PopulationAccumulator
    {
        private sealed record Reading(double Seconds, decimal? Living, decimal? Births, decimal? Spawns, decimal? Deaths);
        private Reading? first;
        private Reading? previous;
        private decimal? largestTurnover;
        private double? turnoverFrom;
        private double? turnoverTo;
        private bool continuousBirths = true;
        private bool continuousSpawns = true;
        private bool continuousDeaths = true;

        public void Add(double seconds, Dictionary<string, decimal> values)
        {
            if (previous?.Seconds == seconds) return;
            var current = new Reading(seconds, Get("population.living"), Get("population.natural_births"),
                Get("population.spawned"), Get("population.deaths"));
            first ??= current;
            if (previous is { } before)
            {
                continuousBirths &= Change(before.Births, current.Births) is not null;
                continuousSpawns &= Change(before.Spawns, current.Spawns) is not null;
                continuousDeaths &= Change(before.Deaths, current.Deaths) is not null;
                var turnover = Change(before.Births, current.Births) + Change(before.Spawns, current.Spawns) + Change(before.Deaths, current.Deaths);
                if (turnover is not null && (largestTurnover is null || turnover > largestTurnover))
                {
                    largestTurnover = turnover;
                    turnoverFrom = before.Seconds;
                    turnoverTo = seconds;
                }
            }
            previous = current;
            decimal? Get(string name) => values.TryGetValue(name, out var value) ? value : null;
        }

        public HistorianPopulationBalance Summarize(string species) => new(species, first!.Seconds, previous!.Seconds,
            first.Living, previous.Living, continuousBirths ? Change(first.Births, previous.Births) : null,
            continuousSpawns ? Change(first.Spawns, previous.Spawns) : null,
            continuousDeaths ? Change(first.Deaths, previous.Deaths) : null, largestTurnover, turnoverFrom, turnoverTo);

        private static decimal? Change(decimal? initial, decimal? final) =>
            initial is not null && final >= initial ? final - initial : null;
    }

    private static bool TryReadPoint(JsonElement point, out string metric,
        out IReadOnlyDictionary<string, string> dimensions, out decimal value)
    {
        metric = "";
        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        dimensions = sorted;
        value = 0;
        if (point.ValueKind != JsonValueKind.Object ||
            !point.TryGetProperty("metric", out var name) || name.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(name.GetString()) ||
            !point.TryGetProperty("value", out var number) || number.ValueKind != JsonValueKind.Number ||
            !number.TryGetDecimal(out value)) return false;
        metric = name.GetString()!;
        if (!point.TryGetProperty("dimensions", out var fields) || fields.ValueKind != JsonValueKind.Object) return false;
        foreach (var field in fields.EnumerateObject())
        {
            if (field.Value.ValueKind != JsonValueKind.String) return false;
            sorted[field.Name] = field.Value.GetString()!;
        }
        return true;
    }

    private static string? ReadVersion(HistoryRecord? record)
    {
        if (record is null || record.Payload.ValueKind != JsonValueKind.Object) return null;
        var property = record.Type == "ApplicationUpgraded" ? "currentVersion" : "applicationVersion";
        return record.Payload.TryGetProperty(property, out var version) && version.ValueKind == JsonValueKind.String
            ? version.GetString() : null;
    }

    private static void SelectEvent(HistoryRecord record, List<HistoryRecord> selected)
    {
        if (selected.Count < EventLimit)
        {
            selected.Add(record);
            return;
        }
        var priority = EventPriority(record.Type);
        var replacement = -1;
        for (var index = 0; index < selected.Count; index++)
        {
            var existing = EventPriority(selected[index].Type);
            if (existing >= priority) continue;
            replacement = index;
            priority = existing;
            if (priority == 0) break;
        }
        if (replacement < 0) return;
        selected.RemoveAt(replacement);
        selected.Add(record);
    }

    private static int EventPriority(string type)
    {
        if (type is "RunStateChanged" or "PlaybackChanged") return 0;
        if (type.StartsWith("First", StringComparison.Ordinal) || DefinitionTypes.Contains(type) || type == "SaveMigrated") return 2;
        return 1;
    }

    private sealed class MetricAccumulator(string metric, IReadOnlyDictionary<string, string> dimensions, bool counter)
    {
        public string? Phase => dimensions.GetValueOrDefault("daylightPhase");
        private int samples;
        private int counterReadings;
        private int resets;
        private decimal sum;
        private decimal? initial;
        private decimal? final;
        private decimal? minimum;
        private decimal? maximum;
        private decimal? previousCounter;
        private decimal delta;
        private double? baselineSeconds;
        private double? observedFrom;
        private double? observedTo;

        public void SetBaseline(double seconds, decimal value)
        {
            baselineSeconds = seconds;
            if (!counter) return;
            previousCounter = value;
            observedFrom = seconds;
            observedTo = seconds;
            counterReadings = 1;
        }

        public void Add(double seconds, decimal value, double start, double end)
        {
            if (counter && seconds > start)
            {
                if (previousCounter is decimal previous)
                {
                    if (value < previous)
                    {
                        resets++;
                        delta += value;
                    }
                    else delta += value - previous;
                }
                previousCounter = value;
                observedFrom ??= seconds;
                observedTo = seconds;
                counterReadings++;
            }
            // A new series at exactly start is also a valid counter baseline.
            if (counter && seconds == start && previousCounter is null) SetBaseline(seconds, value);
            if (seconds >= end) return;
            samples++;
            initial ??= value;
            final = value;
            minimum = minimum is null ? value : Math.Min(minimum.Value, value);
            maximum = maximum is null ? value : Math.Max(maximum.Value, value);
            sum += value;
            if (counter) return;
            observedFrom ??= seconds;
            observedTo = seconds;
        }

        public HistorianMetricSummary Summarize(int totalSamples) => new(
            metric, dimensions, counter ? "counter" : "sampled", samples, totalSamples - samples,
            initial, final, minimum, maximum, samples == 0 ? null : sum / samples,
            counter && counterReadings >= 2 ? delta : null, resets,
            observedFrom, observedTo, baselineSeconds,
            metric switch
            {
                "spawned.survival_seconds" => "Sum of ages at death of artificially spawned individuals who died during the observed counter interval. Includes individuals spawned before the interval.",
                "spawned.average_age_seconds" => "Mean age of living artificially spawned individuals at each sample. Does not estimate lifespan.",
                "endurance.reserve_seconds" => "Cumulative integral of normalized endurance reserve over simulated individual-seconds.",
                _ when metric.EndsWith("_seconds", StringComparison.Ordinal) && counter
                    => "Accumulated simulated individual-seconds. Counter deltas measure elapsed exposure, weighted by living individuals, within each dimension.",
                _ when counter => "Cumulative observed quantity. Use deltas over the stated observed interval.",
                _ => "Recorded instantaneous value. Average is an arithmetic sample mean."
            });
    }
}
