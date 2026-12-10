using System.Text.Json;

internal sealed record HistorianEvidence(
    DateTimeOffset? AtUtcStart, DateTimeOffset? AtUtcEnd, bool HasEvidence,
    HistorianSampling Sampling, HistorianMetricSummary[] Statistics,
    HistorianEventReference[] Events, string[] Limitations, string? StartApplicationVersion);

internal sealed record HistorianSampling(
    int MetricSamples, double? FirstSampleSeconds, double? LastSampleSeconds,
    double? MaximumGapSeconds, int EventCount, int OmittedEvents);

internal sealed record HistorianMetricSummary(
    string Metric, IReadOnlyDictionary<string, string> Dimensions, string Kind,
    int SampleCount, int MissingSamples, decimal? Initial, decimal? Final,
    decimal? Minimum, decimal? Maximum, decimal? Average, decimal? Delta,
    int CounterResets, double? ObservedFromSeconds, double? ObservedToSeconds,
    double? BaselineSeconds);

internal sealed record HistorianEventReference(
    string Id, string Type, double SimulatedSeconds, DateTimeOffset AtUtc,
    string? Description, JsonElement Payload);

internal static class HistorianFacts
{
    private const int EventLimit = 200;
    private const int EventPayloadLimit = 4096;
    private static readonly HashSet<string> Counters = new(StringComparer.Ordinal)
    {
        "population.natural_births", "population.spawned", "population.deaths",
        "human.population.natural_births", "human.population.spawned", "human.population.deaths",
        "water.drinks_completed", "hunting.attacks_succeeded", "hunting.attacks_failed",
        "hunting.attacks_failed_probability", "hunting.attacks_failed_eligibility",
        "resources.gathered", "resources.consumed", "resources.deposited", "resources.withdrawn"
    };

    public static HistorianEvidence Build(TimelineHistory history, double start, double end,
        bool metrics, bool events, CancellationToken cancellationToken = default)
    {
        if (!double.IsFinite(start) || !double.IsFinite(end) || start < 0 || end <= start)
            throw new ArgumentException("A finite positive reporting interval is required.");

        var summaries = new Dictionary<string, MetricAccumulator>(StringComparer.Ordinal);
        var selectedEvents = new List<HistoryRecord>();
        var limitations = new List<string>();
        var metricSamples = 0;
        var eventCount = 0;
        var malformedMetrics = 0;
        var oversizedEvents = 0;
        var historyGaps = 0;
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
                        if (record.Type == "HistoryGap") historyGaps++;
                        if (events)
                        {
                            eventCount++;
                            SelectEvent(record, selectedEvents);
                        }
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
        limitations.Add("UTC timestamps identify available journal observations. Exact UTC times of simulated period boundaries are unavailable unless a record exists there. The visible timeline lineage supplies all evidence.");
        return new(firstUtc, lastUtc, metricSamples > 0 || eventCount > 0,
            new(metricSamples, firstSample, lastSample, maximumGap, eventCount, eventCount - selectedEvents.Count),
            statistics, eventReferences, limitations.ToArray(), startVersion);

        void AddMetricRecord(HistoryRecord record, bool isBaseline)
        {
            if (record.Payload.ValueKind != JsonValueKind.Array)
            {
                malformedMetrics++;
                return;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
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
                if (!summaries.TryGetValue(key, out var accumulator))
                {
                    accumulator = new(metric, dimensions, Counters.Contains(metric));
                    summaries.Add(key, accumulator);
                }
                if (isBaseline) accumulator.SetBaseline(record.SimulatedSeconds, value);
                else accumulator.Add(record.SimulatedSeconds, value, start, end);
            }
        }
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
        if (!IsMilestone(record.Type)) return;
        var ordinary = selected.FindIndex(item => !IsMilestone(item.Type));
        if (ordinary < 0) return;
        selected.RemoveAt(ordinary);
        selected.Add(record);
    }

    private static bool IsMilestone(string type) => type is not ("RunStateChanged" or "PlaybackChanged");

    private sealed class MetricAccumulator(string metric, IReadOnlyDictionary<string, string> dimensions, bool counter)
    {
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
            observedFrom, observedTo, baselineSeconds);
    }
}
