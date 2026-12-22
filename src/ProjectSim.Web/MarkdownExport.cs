using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using ProjectSim.Ecosystem;

internal sealed record ExportQuery(string? Range, double? From, double? To, string? Sections,
    bool? Detailed, string? Level, string? Id, int? Revision, double? CompareFrom = null, double? CompareTo = null);

internal sealed record ExportCapture(HistorianWorld World, long Tick, double Now, DateTimeOffset Utc,
    TimelineHistory History, long Dropped, object? Snapshot);

internal sealed partial class ExperimentHost
{
    internal ExportCapture CaptureExport(bool includeState, bool people)
    {
        lock (gate)
        {
            var world = session.Simulation;
            var identity = new HistorianWorld(worldId, timeline!.TimelineId, worldName!, worldCreatedAtUtc,
                config.DayNight.DayLengthSeconds);
            object? snapshot = null;
            if (includeState)
            {
                var observation = world.ObserveLiving();
                var statistics = world.Statistics;
                snapshot = new
                {
                    config, session.IsRunning, session.Speed, world.Clock.Tick, world.Clock.SimulatedSeconds,
                    threats = config.Species.Select(species =>
                    {
                        var ranges = ForagingController.ThreatRanges(species);
                        return new { species.Name, awareness = species.Perception.Predators, ranges.Avoidance, ranges.Escape };
                    }).ToArray(),
                    observation.Sources, observation.WaterSources, observation.Animals, observation.Containers,
                    world.ResourceTotals, world.WorldTime, settlements = world.ObserveSettlements(),
                    observation.Builders, observation.Agriculture, spawners = world.ObserveSpawners(),
                    burrows = world.ObserveBurrows(),
                    statistics.Species, statistics.Food, statistics.Births, spawned = world.TotalSpawned,
                    statistics.StarvationDeaths, statistics.OldAgeDeaths, statistics.PredationDeaths,
                    statistics.DehydrationDeaths, statistics.CompletedDrinks, statistics.CarcassCount,
                    statistics.SuccessfulAttacks, statistics.FailedAttacks, world.PopulationLimitReached,
                    world.PopulationLimitBlocks, executionState = session.IsRunning ? "Running" : "Paused", world.LivingAnimals, world.DeadAnimals,
                    biographies = people ? world.Animals.Select(a => world.InspectIndividual(a.Id) is { } profile
                        ? IndividualPayload.Biography(profile, a.Position, a.AgeSeconds, a.HomeSettlementId)
                        : null).OfType<object>().ToArray() : []
                };
            }
            return new(identity, world.Clock.Tick, world.Clock.SimulatedSeconds, DateTimeOffset.UtcNow,
                timeline.CaptureForAggregation(pendingHistory), droppedHistory, snapshot);
        }
    }
}

internal static partial class MarkdownExport
{
    private static readonly string[] Categories = ["state", "config", "facts", "people", "reports", "changes"];

    internal static (double From, double To) Interval(ExportQuery q, bool review, double now, double day)
    {
        var (from, to) = (review ? q.Range ?? (q.From.HasValue || q.To.HasValue ? "custom" : "7") : "custom") switch
        {
            "1" or "7" or "30" when q.From is null && q.To is null =>
                (Math.Max(0, now - day * int.Parse(q.Range ?? "7", CultureInfo.InvariantCulture)), now),
            "all" when q.From is null && q.To is null => (0d, now),
            "custom" when !review || q.From.HasValue => (q.From ?? 0, q.To ?? now),
            _ => throw new ArgumentException("Ogiltigt tidsval.")
        };
        if (!double.IsFinite(from) || !double.IsFinite(to) || from < 0 || from >= to || to > now)
            throw new ArgumentException("Välj ett positivt intervall inom världens hittillsvarande tid.");
        return (from, to);
    }

    internal static (double From, double To)? ComparisonInterval(ExportQuery q, double from, double to)
    {
        if (q.CompareFrom is null && q.CompareTo is null)
            return from >= to - from ? (from - (to - from), from) : null;
        if (q.CompareFrom is not double start || q.CompareTo is not double end ||
            !double.IsFinite(start) || !double.IsFinite(end) || start < 0 || start >= end || end > from)
            throw new ArgumentException("Välj ett fullständigt jämförelseintervall som slutar senast vid urvalets början.");
        return (start, end);
    }

    internal static (double From, double To, double PlannedTo, double CompareFrom)? RecoveryInterval(
        TimelineHistory history, ExportQuery query, double now, double day)
    {
        if (query.From is not null || query.To is not null || query.CompareFrom is not null || query.CompareTo is not null)
            throw new ArgumentException("Uppgraderingen anger observationsperiodens gr?nser.");
        var upgrade = history.LatestAtOrBefore("event", now, "EcologicalRecoveryConfigured");
        if (upgrade is null)
            throw new ArgumentException("Ingen uppgradering för ekologisk återhämtning finns i tidslinjen.");
        var start = upgrade.SimulatedSeconds;
        var duration = 14 * day;
        var plannedTo = upgrade.Payload.TryGetProperty("reviewSampleAt", out var deadline) && deadline.TryGetDouble(out var boundary)
            ? boundary : start + duration;
        if (start < duration)
            throw new ArgumentException("Det finns färre än 14 simulerade dygn före uppgraderingen.");
        return (start, Math.Min(plannedTo, now), plannedTo, start - duration);
    }

    public static IResult Download(string kind, [AsParameters] ExportQuery query, ExperimentHost host,
        HistorianWorker historian, HttpResponse response, CancellationToken token)
    {
        if (kind is not ("review" or "chronicle")) return Results.NotFound();
        response.Headers.CacheControl = "no-store";
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            var review = kind == "review";
            var sections = query.Sections?.Split(',') ?? Categories;
            if (sections.Except(Categories).Any()) throw new ArgumentException("Okänd kategori.");
            var people = sections.Contains("people");
            var facts = sections.Contains("facts");
            var changes = sections.Contains("changes");
            var c = host.CaptureExport(review && (people || sections.Contains("state") || sections.Contains("config")), people);
            var w = c.World;
            var recovery = review && query.Range == "recovery"
                ? RecoveryInterval(c.History, query, c.Now, w.DaySeconds) : null;
            if (recovery is { } pending && pending.To <= pending.From)
                throw new ArgumentException($"Observationsperioden börjar vid {pending.From:R} simulerade sekunder. Inga sekunder har ännu förflutit.");
            var (from, to) = recovery is { } observation
                ? (observation.From, observation.To) : Interval(query, review, c.Now, w.DaySeconds);
            var comparison = recovery is { } window
                ? ((double From, double To)?)(window.CompareFrom, window.From)
                : review ? ComparisonInterval(query, from, to) : null;
            var detailed = !review || query.Detailed == true;
            double Day(double time) => 1 + Math.Floor(time / w.DaySeconds);
            var b = new StringBuilder();
            b.AppendLine(review ? "# ProjectSim – World Review" : "# ProjectSim – Chronicle").AppendLine()
                .AppendLine($"**{w.Name}** · {w.WorldId} · tidslinje {w.TimelineId}  ")
                .AppendLine($"Skapad {w.CreatedAtUtc:O} · version {WorldStore.ApplicationVersion} · export {c.Utc:O}  ")
                .AppendLine($"Ögonblicksbild vid {c.Now:R} simulerade sekunder (dag {Day(c.Now)}, tick {c.Tick}). Ett dygn är {w.DaySeconds:R} s.  ")
                .AppendLine($"Urval [{from:R}, {to:R}) s från världens start. Händelser på slutgränsen ingår inte.  ")
                .AppendLine("Nuläge, aktuell konfiguration och levande individers profiler hämtas vid exporten. Historikens avsnitt följer urvalet.  ")
                .AppendLine($"Detaljnivå {(detailed ? "Detaljerad" : "Standard")}").AppendLine();
            if (recovery is { } observationWindow)
            {
                b.AppendLine($"Observationsperiod efter uppgraderingen [{from:R}, {observationWindow.PlannedTo:R}) s.")
                    .AppendLine($"Föregående 14 dygn [{observationWindow.CompareFrom:R}, {from:R}) s.");
                if (to < observationWindow.PlannedTo)
                    b.AppendLine($"Pågående observation · {((to - from) / w.DaySeconds):0.##} av 14 simulerade dygn har förflutit. Jämförelseperioden omfattar samtliga 14 dygn.");
                b.AppendLine();
            }
            var reports = new StringBuilder();
            if (!review || sections.Contains("reports"))
                ReviewReports.Write(reports, historian, from, to, review, detailed, review ? null : query.Level,
                    review ? null : query.Id, review ? null : query.Revision);
            if (review)
            {
                response.Headers["X-Review-Start"] = from.ToString("R", CultureInfo.InvariantCulture);
                response.Headers["X-Review-End"] = to.ToString("R", CultureInfo.InvariantCulture);
                var omitted = Categories.Except(sections).ToArray();
                if (omitted.Length > 0) b.AppendLine($"Bortvalda avsnitt: {string.Join(", ", omitted)}").AppendLine();
                var snapshot = JsonSerializer.SerializeToElement(c.Snapshot, IndividualPayload.JsonOptions);
                if (sections.Contains("state")) ReviewState.State(b, snapshot, detailed);
                if (sections.Contains("config")) ReviewState.Config(b, snapshot, detailed);
                if (facts || changes || people)
                {
                    if (c.Dropped > 0) b.AppendLine($"Journalen saknar {c.Dropped} ännu ej redovisade poster.");
                    var evidence = HistorianFacts.Build(c.History, from, to, true, true, token);
                    var previous = facts && comparison is { } bounds
                        ? HistorianFacts.Build(c.History, bounds.From, bounds.To, true, true, token) : null;
                    if (facts) ReviewStatistics.Write(b, evidence, previous, detailed, comparison);
                    ReviewFacts.Write(b, evidence, c.History, snapshot, from, to, changes, people, detailed);
                }
            }
            b.Append(reports);
            var name = review ? $"projectsim-world-review-day-{Day(from):000}-to-{Day(Math.BitDecrement(to)):000}.md"
                : "projectsim-chronicle.md";
            return Results.File(Encoding.UTF8.GetBytes(Redact(b.ToString())), "text/markdown; charset=utf-8", name);
        }
        catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
    }

    // Only simulation and report fields are rendered. Also protect against key-shaped text in free prose.
    [GeneratedRegex(@"(?i)\b(?:sk-[a-z0-9_-]{10,}|bearer\s+\S+|(?:api[_ -]?key|password|secret|access_token)[""']?\s*[:=]\s*[""']?[^""'\s,}]+)")]
    private static partial Regex Credential();
    internal static string Redact(string markdown) => Credential().Replace(markdown, "[maskerat]");
}
