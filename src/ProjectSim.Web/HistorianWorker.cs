using System.Text;
using System.Text.Json;

internal sealed record HistorianWorld(Guid WorldId, Guid TimelineId, string Name, DateTimeOffset CreatedAtUtc, double DaySeconds);
internal sealed record HistorianBoundary(double Seconds, DateTimeOffset AtUtc);
internal sealed record HistorianGenerate(string Level, double Start);
internal sealed record HistorianBackfill(int? Limit, bool? Preview);

internal sealed class HistorianWorker : BackgroundService
{
    private sealed record Job(HistorianPeriod Period, Guid TimelineId, bool Backfill, int Revision = 1);
    private sealed record Attempt(HistorianPeriod Period, int Count, DateTimeOffset RetryAtUtc, string State, string? Error,
        int Revision = 1);
    private sealed record Usage(int Requests = 0, long InputTokens = 0, long OutputTokens = 0,
        int UnmeteredRequests = 0, decimal? EstimatedCost = 0m);
    private sealed class State
    {
        public Dictionary<string, long> ScheduleStart { get; set; } = [];
        public Dictionary<string, Attempt> Attempts { get; set; } = [];
        public List<Job> Jobs { get; set; } = [];
        public DateTimeOffset? LastRequestAtUtc { get; set; }
        public DateOnly UtcDay { get; set; }
        public int RequestsToday { get; set; }
        public Usage Usage { get; set; } = new();
    }

    private readonly object gate = new();
    private readonly HistorianWorld world;
    private readonly TimelineHistory history;
    private readonly Func<HistorianBoundary> boundary;
    private readonly IConfiguration configuration;
    private readonly IHistorianApi api;
    private readonly ILogger<HistorianWorker> logger;
    private readonly string statePath;
    private readonly HistorianArchive archive;
    private readonly Dictionary<string, bool> journalPresence = [];
    private readonly SemaphoreSlim wake = new(0, 1);
    private HistorianSettings settings = new();
    private State state = new();
    private bool initialized;
    private string status = "starting";
    private string credentialStatus = "checking";
    private double? historyStart;
    private string? activePeriodId;

    public HistorianWorker(HistorianWorld world, TimelineHistory history, string dataDirectory,
        Func<HistorianBoundary> boundary, IConfiguration configuration, IHistorianApi api, ILogger<HistorianWorker> logger)
    {
        this.world = world;
        this.history = history;
        this.boundary = boundary;
        this.configuration = configuration;
        this.api = api;
        this.logger = logger;
        var root = Path.Combine(dataDirectory, "chronicle", world.WorldId.ToString("N"));
        archive = new(Path.Combine(root, world.TimelineId.ToString("N")), world);
        statePath = Path.Combine(root, "scheduler.json");
    }

    public object Status()
    {
        var persisted = boundary();
        lock (gate)
        {
            var dependencies = Dependencies();
            var levels = settings.Levels.Select(level =>
            {
                var interval = level.Interval(world.DaySeconds);
                var completed = level.Enabled && initialized ? HistorianPeriod.Completed(persisted.Seconds, interval) : 0;
                var first = First(interval);
                var latest = new List<object>();
                var failed = state.Attempts.Values.Where(attempt => attempt.State == "failed" && attempt.Period.Level == level.Id &&
                    !archive.Latest.ContainsKey(attempt.Period.Id) && IsEligible(attempt.Period, persisted.Seconds))
                    .OrderByDescending(attempt => attempt.Period.End).Take(4).ToArray();
                var displayed = failed.Select(attempt => attempt.Period.Id).ToHashSet();
                foreach (var attempt in failed)
                    latest.Add(DescribePeriod(attempt.Period, dependencies));
                for (var index = completed - 1; index >= first && latest.Count < 8; index--)
                {
                    var period = Period(level, interval, index);
                    if (archive.Latest.ContainsKey(period.Id) || displayed.Contains(period.Id)) continue;
                    latest.Add(DescribePeriod(period, dependencies));
                }
                var (missingCount, unavailableCount) = CountMissing(level, completed, interval);
                return new { level.Id, level.Enabled, level.Model, level.ReasoningEffort, intervalSimulatedSeconds = interval,
                    nextEnd = level.Enabled && initialized ? (completed + 1) * interval : (double?)null,
                    missingCount, unavailableCount, latestMissing = latest };
            }).ToArray();
            var affected = archive.Latest.Values.Where(report => initialized &&
                IsEligible(ReportPeriod(report), persisted.Seconds) && dependencies.Assess(ReportPeriod(report)).Affected)
                .OrderByDescending(report => report.End).ToArray();
            var usage = state.Usage;
            return new
            {
                state = status, credentialStatus, world.TimelineId, world.WorldId, world.Name,
                dayLengthSeconds = world.DaySeconds, persistedSimulatedSeconds = persisted.Seconds,
                persistedAtUtc = persisted.AtUtc,
                lastSuccessfulAtUtc = archive.Latest.Values.Select(report => (DateTimeOffset?)report.GeneratedAtUtc).Max(),
                nextApiRequestAtUtc = NextRequestUtc(),
                latestReport = archive.Latest.Values.OrderByDescending(report => report.End).ThenBy(report => report.Start).FirstOrDefault(),
                affectedReportCount = affected.Length,
                affectedReports = affected.Take(20).ToArray(),
                levels,
                usage = new { usage.Requests, usage.InputTokens, usage.OutputTokens, usage.UnmeteredRequests,
                    estimatedCost = usage.Requests == 0 || usage.UnmeteredRequests > 0 ? null : usage.EstimatedCost,
                    requestsToday = RequestsToday(), dailyLimit = settings.MaxRequestsPerUtcDay, currency = "USD" },
                backfill = new { pending = state.Jobs.Count(job => job.Backfill && job.TimelineId == world.TimelineId),
                    limit = settings.BackfillLimit }
            };
        }
    }

    public HistorianReportSummary[] Reports(string? level, double? before, int limit)
    {
        lock (gate)
            return archive.Latest.Values.Where(report => (level is null || level == report.Level) &&
                (before is null || report.Start < before))
                .OrderByDescending(report => report.End).ThenBy(report => report.Start).Take(limit).ToArray();
    }

    public HistorianReport? ReadReport(string id, int? revision = null)
    {
        lock (gate) return archive.Read(id, revision);
    }

    internal sealed record ExportArchive(IReadOnlyDictionary<string, HistorianReportSummary> Reports,
        Dictionary<string, double> Intervals, (HistorianPeriod Period, string State, int Revision)[] Attempts);

    internal ExportArchive? ReviewArchive()
    {
        lock (gate) return !initialized ? null : new(
            archive.Latest.ToDictionary(StringComparer.Ordinal),
            settings.Levels.Where(l => l.Enabled).ToDictionary(l => l.Id, l => l.Interval(world.DaySeconds)),
            state.Attempts.Values.Select(a => (a.Period, a.State, a.Revision)).ToArray());
    }

    internal HistorianReport ReadReviewReport(HistorianReportSummary summary, int revision) =>
        archive.ReadPublished(summary.Id, revision);
    public object? Revisions(string id)
    {
        lock (gate)
        {
            var latest = archive.Latest.GetValueOrDefault(id);
            if (latest is null) return null;
            var period = ReportPeriod(latest);
            var eligible = initialized && IsEligible(period, boundary().Seconds);
            var assessment = eligible ? Dependencies().Assess(period) : null;
            var affected = assessment?.Affected == true;
            var blockers = assessment?.Blockers ?? [];
            var queued = state.Jobs.Any(job => job.Period.Id == id && job.Revision > latest.Revision);
            return new { latestRevision = latest.Revision, revisions = archive.Revisions(id), affected,
                canRegenerate = affected && blockers.Length == 0 && !queued && settings.Enabled && credentialStatus == "ready",
                regenerationQueued = queued, blockers };
        }
    }

    public IResult Queue(HistorianGenerate request)
    {
        lock (gate)
        {
            if (!initialized) return Unavailable();
            var level = settings.Levels.FirstOrDefault(level => level.Id == request.Level && level.Enabled);
            if (level is null || !double.IsFinite(request.Start) || request.Start < 0)
                return Results.BadRequest(new { error = "Choose an enabled level and a valid simulated start." });
            var interval = level.Interval(world.DaySeconds);
            if (request.Start > boundary().Seconds) return Results.BadRequest(new { error = "This simulated period has not been saved." });
            var index = (long)Math.Round(request.Start / interval);
            var period = Period(level, interval, index);
            if (Math.Abs(period.Start - request.Start) > 1e-8 || !IsEligible(period, boundary().Seconds))
                return Results.BadRequest(new { error = "This period must be aligned with the world clock and completed in the saved history." });
            if (archive.Latest.ContainsKey(period.Id)) return Results.Conflict(new { error = "This report already exists." });
            if (!HasHistory(period)) return Results.Conflict(new { error = "The saved journal has no observations for this period." });
            return Enqueue(period, revision: 1, Dependencies().Assess(period).Blockers);
        }
    }

    public IResult Regenerate(string id)
    {
        lock (gate)
        {
            if (!initialized) return Unavailable();
            var latest = archive.Latest.GetValueOrDefault(id);
            if (latest is null) return Results.NotFound();
            var period = ReportPeriod(latest);
            if (!IsEligible(period, boundary().Seconds))
                return Results.Conflict(new { error = "This report period is outside the current schedule." });
            var assessment = Dependencies().Assess(period);
            if (!assessment.Affected)
                return Results.Conflict(new { error = "The saved report already uses its current required sources." });
            return Enqueue(period, latest.Revision + 1, assessment.Blockers);
        }
    }

    private IResult Enqueue(HistorianPeriod period, int revision, HistorianBlocker[] blockers)
    {
        if (blockers.Length > 0)
            return Results.Conflict(new { error = "This report is blocked by its required source reports.", blockers });
        if (!settings.Enabled || credentialStatus != "ready") return Unavailable();
        if (state.Jobs.Any(job => job.Period.Id == period.Id))
            return Results.Accepted(value: new { queued = true, period.Id, revision });
        if (ReservedJobs(Dependencies()).Length >= 20)
            return Results.Conflict(new { error = "The historian queue is full." });
        var oldAttempt = state.Attempts.GetValueOrDefault(period.Id);
        if (oldAttempt?.State is "failed" or "no_evidence") state.Attempts.Remove(period.Id);
        state.Jobs.Add(new(period, world.TimelineId, false, revision));
        if (!TrySaveState())
        {
            state.Jobs.RemoveAt(state.Jobs.Count - 1);
            if (oldAttempt is not null) state.Attempts[period.Id] = oldAttempt;
            return Unavailable();
        }
        Signal();
        return Results.Accepted(value: new { queued = true, period.Id, revision });
    }


    public IResult Backfill(HistorianBackfill request)
    {
        lock (gate)
        {
            if (!initialized) return Unavailable();
            var limit = request.Limit ?? settings.BackfillLimit;
            if (limit < 1 || limit > settings.BackfillLimit)
                return Results.BadRequest(new { error = $"Backfill limit must be between 1 and {settings.BackfillLimit}." });
            var persisted = boundary().Seconds;
            var dependencies = Dependencies();
            var batch = Candidates(persisted, historical: true, limit, dependencies);
            var missingCount = settings.Levels.Where(level => level.Enabled).Sum(level =>
            {
                var interval = level.Interval(world.DaySeconds);
                return CountMissing(level, HistorianPeriod.Completed(persisted, interval), interval).Missing;
            });
            if (request.Preview != false)
                return Results.Ok(new { missingCount, requestCount = batch.Length, limit, periods = batch });
            if (!settings.Enabled || credentialStatus != "ready") return Unavailable();
            var reservations = ReservedJobs(dependencies);
            if (reservations.Length + batch.Length > 20 ||
                reservations.Count(job => job.Backfill) + batch.Length > settings.BackfillLimit)
                return Results.Conflict(new { error = "Wait for the current backfill batch before starting another." });
            var previousJobs = state.Jobs.Count;
            state.Jobs.AddRange(batch.Select(period => new Job(period, world.TimelineId, true)));
            if (!TrySaveState())
            {
                state.Jobs.RemoveRange(previousJobs, batch.Length);
                return Unavailable();
            }
            Signal();
            return Results.Accepted(value: new { missingCount, requestCount = batch.Length, limit, periods = batch });
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            configuration.Bind(settings);
            settings.Validate(world.DaySeconds);
        }
        catch (Exception)
        {
            lock (gate) { settings = new(); status = "configuration_error"; }
            logger.LogWarning("Historian configuration is invalid. The world continues without reports.");
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!initialized) Initialize(stoppingToken);
                await RunOnce(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception)
            {
                lock (gate) status = "storage_error";
                logger.LogWarning("The historian could not process local history or chronicle storage.");
            }
            finally
            {
                lock (gate) activePeriodId = null;
            }
            try { await wake.WaitAsync(TimeSpan.FromSeconds(settings.PollSeconds), stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }

    private void Initialize(CancellationToken token)
    {
        var stored = File.Exists(statePath) ? ReadFile<State>(statePath) : new State();
        var firstRecord = history.Query(null, null, null, null, 1).Records.FirstOrDefault();
        lock (gate)
        {
            archive.Initialize(token);
            state = stored;
            historyStart = firstRecord?.SimulatedSeconds;
            var persisted = boundary().Seconds;
            foreach (var level in settings.Levels.Where(level => level.Enabled))
            {
                var interval = level.Interval(world.DaySeconds);
                state.ScheduleStart.TryAdd(ScheduleKey(level, interval),
                    Math.Max(First(interval), HistorianPeriod.Completed(persisted, interval) - 1));
            }
            foreach (var attempt in state.Attempts.Values.ToArray())
            {
                var latest = archive.Latest.GetValueOrDefault(attempt.Period.Id);
                if (latest is null || latest.Revision < attempt.Revision) continue;
                state.Attempts.Remove(attempt.Period.Id);
                // Recover a request receipt published before its scheduler update.
                if (attempt.State == "retry_pending" && archive.Read(attempt.Period.Id, attempt.Revision) is { } recovered)
                    RecordUsage(recovered.InputTokens, recovered.OutputTokens, recovered.Model);
            }
            state.Jobs.RemoveAll(job => job.TimelineId != world.TimelineId ||
                archive.Latest.GetValueOrDefault(job.Period.Id)?.Revision >= job.Revision ||
                !IsEligible(job.Period, persisted) || !HasHistory(job.Period));
            SaveState();
            initialized = true;
        }
    }

    // Deferred legacy jobs retain their place without reserving the slots needed by their sources.
    private Job[] ReservedJobs(HistorianDependencies dependencies) =>
        state.Jobs.Where(job => job.TimelineId == world.TimelineId &&
            dependencies.Assess(job.Period).Blockers.Length == 0).ToArray();

    private async Task RunOnce(CancellationToken stoppingToken)
    {
        var credential = settings.Enabled ? api.CredentialStatus : "disabled";
        var saved = boundary();
        Job work;
        HistorianLevel level;
        HistorianReportSummary[] sources;
        HistorianCoverage[] coverage;
        lock (gate)
        {
            credentialStatus = credential;
            status = !settings.Enabled ? "disabled" : credential == "ready" ? "idle" : "credentials_unavailable";
            if (!settings.Enabled || credential != "ready") return;
            var expired = state.Attempts.Where(entry => entry.Value.State == "retry_pending" &&
                entry.Value.Count >= settings.MaxAttempts && entry.Value.RetryAtUtc <= DateTimeOffset.UtcNow)
                .Select(entry => entry.Key).ToHashSet();
            if (expired.Count > 0)
            {
                foreach (var id in expired) state.Attempts[id] = state.Attempts[id] with { State = "failed" };
                state.Jobs.RemoveAll(job => expired.Contains(job.Period.Id));
                SaveState();
            }
            if (NextRequestUtc() > DateTimeOffset.UtcNow)
            {
                status = "rate_limited";
                return;
            }

            var dependencies = Dependencies();
            var queued = state.Jobs.Where(job => job.TimelineId == world.TimelineId)
                .FirstOrDefault(job => CanRun(job, saved.Seconds, dependencies));
            if (queued is not null)
                work = queued;
            else if (Candidates(saved.Seconds, historical: false, 1, dependencies).FirstOrDefault() is { } next)
                work = new(next, world.TimelineId, false);
            else return;

            var assessment = dependencies.Assess(work.Period);
            sources = assessment.Sources;
            coverage = assessment.Coverage;
            level = settings.Levels.Single(level => level.Id == work.Period.Level);
            activePeriodId = work.Period.Id;
            status = "preparing";
        }

        var period = work.Period;
        HistorianEvidence evidence;
        HistorianSource? previousReport;
        string input;
        try
        {
            evidence = HistorianFacts.Build(history, period.Start, period.End, level.IncludeMetrics, level.IncludeEvents, stoppingToken);
            if (!evidence.HasEvidence && sources.Length == 0)
            {
                lock (gate)
                {
                    state.Attempts[period.Id] = new(period, 0, DateTimeOffset.UtcNow, "no_evidence",
                        "The configured input sources produced no usable observations for this period.", work.Revision);
                    state.Jobs.RemoveAll(job => job.Period.Id == period.Id);
                    status = "idle";
                    SaveState();
                }
                return;
            }
            if (coverage.Any(item => item.State == "history_unavailable"))
                evidence = evidence with { Limitations = [.. evidence.Limitations,
                    "Intervals marked history_unavailable have no saved journal observations. This includes gaps within required source reports."] };
            input = BuildInput(period, saved, evidence, coverage, sources, stoppingToken, out previousReport);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            lock (gate) RecordPreparationFailure(work);
            return;
        }

        lock (gate)
        {
            var now = DateTimeOffset.UtcNow;
            var previous = state.Attempts.GetValueOrDefault(period.Id);
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            var requestCount = RequestsToday();
            var oldDay = state.UtcDay;
            var oldDailyCount = state.RequestsToday;
            var oldLastRequest = state.LastRequestAtUtc;
            var oldUsage = state.Usage;
            state.UtcDay = today;
            state.RequestsToday = requestCount + 1;
            state.Usage = oldUsage with { Requests = oldUsage.Requests + 1, UnmeteredRequests = oldUsage.UnmeteredRequests + 1 };
            state.LastRequestAtUtc = now;
            var attempts = previous?.Revision == work.Revision ? previous.Count : 0;
            state.Attempts[period.Id] = new(period, attempts + 1, now.AddSeconds(settings.TimeoutSeconds + settings.RetrySeconds),
                "retry_pending", "A request was started and has no saved result yet.", work.Revision);
            try { SaveState(); }
            catch
            {
                state.UtcDay = oldDay;
                state.RequestsToday = oldDailyCount;
                state.LastRequestAtUtc = oldLastRequest;
                state.Usage = oldUsage;
                if (previous is null) state.Attempts.Remove(period.Id);
                else state.Attempts[period.Id] = previous;
                throw;
            }
            status = "generating";
        }

        HistorianResult result;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
            result = await api.GenerateAsync(level, settings.Language, input, timeout.Token);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            var failure = ex as HistorianApiException;
            var error = ex is OperationCanceledException ? "The historian request timed out." :
                failure?.Message ?? "The historian API request failed.";
            lock (gate)
            {
                RecordUsage(failure?.InputTokens, failure?.OutputTokens, level.Model);
                Fail(work, error);
            }
            return;
        }

        var sourceReferences = sources.Select(source =>
            new HistorianSource(source.Id, source.Level, source.Start, source.End, source.Revision)).ToArray();
        var report = new HistorianReport(period.Id, world.WorldId, world.TimelineId, level.Id, period.Start, period.End,
            evidence.AtUtcStart, evidence.AtUtcEnd, DateTimeOffset.UtcNow, result.Model, settings.Language, level.ReasoningEffort,
            level.MaxOutputTokens, level.Instructions, level.IncludeMetrics, level.IncludeEvents, level.SourceLevels,
            result.InputTokens, result.OutputTokens, result.Narrative, evidence, sourceReferences, coverage, work.Revision, previousReport);
        lock (gate)
        {
            archive.Write(report);
            RecordUsage(result.InputTokens, result.OutputTokens, result.Model);
            state.Attempts.Remove(report.Id);
            state.Jobs.RemoveAll(job => job.Period.Id == report.Id);
            status = "idle";
            SaveState();
        }
    }


    private string BuildInput(HistorianPeriod period, HistorianBoundary saved, HistorianEvidence evidence,
        HistorianCoverage[] coverage, HistorianReportSummary[] sources, CancellationToken token,
        out HistorianSource? previousReport)
    {
        previousReport = null;
        var sourceIds = sources.Select(source => new { source.Id, source.Level, source.Start, source.End, source.Revision });
        var wireStatistics = evidence.Statistics.Where(statistic => !IsUnchangedCompleteCounter(statistic)).ToArray();
        var zeroCounters = evidence.Statistics.Where(IsUnchangedCompleteCounter).ToArray();
        var omittedCounters = zeroCounters.Length;
        var wireEvidence = new
        {
            evidence.AtUtcStart, evidence.AtUtcEnd, evidence.HasEvidence, evidence.Sampling,
            statistics = wireStatistics.Select(ProjectMetric),
            zeroCounterSeries = zeroCounters.GroupBy(statistic => statistic.Metric).Select(group => new
                { metric = group.Key, dimensions = group.Select(statistic => statistic.Dimensions) }),
            evidence.Events,
            limitations = evidence.Limitations.Append($"Request projection lists {omittedCounters} fully observed zero-delta counters compactly in zeroCounterSeries. Each listed series has a start baseline, an exact-end reading, no missing samples and no resets. Their observed interval total is zero. Full factual aggregation is preserved in the archived report."),
            evidence.StartApplicationVersion, evidence.PopulationBalances, evidence.LifecycleCounts,
            evidence.SelectedIndividuals, evidence.DefinitionChanges,
            daylightStatistics = evidence.DaylightStatistics?.Select(ProjectMetric), evidence.IndividualDeathAggregates,
            evidence.SpawnCohorts,
            metricDefinitions = new
            {
                counter = "Cumulative observed quantity. Delta covers its stated observed interval. Null means unavailable.",
                simulatedTimeCounter = "Cumulative simulated individual-seconds. Deltas measure elapsed exposure weighted by living individuals.",
                enduranceReserveSeconds = "endurance.reserve_seconds integrates the reserve over simulated individual-seconds.",
                spawnedSurvivalSeconds = "spawned.survival_seconds sums age at death for artificially spawned individuals who died in the measured interval, including those spawned before it.",
                sampled = "Instantaneous measurements. Average is an arithmetic sample mean."
            }
        };
        var facts = JsonSerializer.Serialize(new { world, period, persistedThrough = saved, evidence = wireEvidence, sourceCoverage = coverage, sourceIds },
            HistorianJson.Options);
        var input = new StringBuilder(facts.Length + 100);
        input.Append(facts);
        input.AppendLine().AppendLine("Previous reports (one JSON object per line, in simulated-time order):");
        var allowance = Math.Max(0, (settings.MaxInputCharacters - input.Length - 200) / Math.Max(1, sources.Length));
        var compacted = 0;
        foreach (var source in sources)
        {
            token.ThrowIfCancellationRequested();
            var report = ReadReport(source.Id, source.Revision) ?? throw new InvalidDataException("A source report revision is missing.");
            var content = JsonSerializer.Serialize(new { source.Id, source.Revision, report.Narrative }, HistorianJson.Options);
            if (content.Length > allowance)
            {
                compacted++;
                content = JsonSerializer.Serialize(new { source.Id, source.Revision, source.Title, source.Summary }, HistorianJson.Options);
            }
            if (content.Length > allowance)
            {
                var prefix = JsonSerializer.Serialize(new { source.Id, source.Revision, excerpt = "" }, HistorianJson.Options);
                // JSON escaping takes at most six characters per UTF-16 code unit.
                var length = (allowance - prefix.Length) / 6;
                if (length <= 0) throw new InvalidDataException("A required source narrative cannot fit in the historian input limit.");
                var excerpt = source.Title + " — " + source.Summary;
                length = Math.Min(length, excerpt.Length);
                if (char.IsHighSurrogate(excerpt[length - 1])) length--;
                content = JsonSerializer.Serialize(new { source.Id, source.Revision, excerpt = excerpt[..length] }, HistorianJson.Options);
            }
            input.AppendLine(content);
        }
        if (compacted > 0) input.AppendLine($"{compacted} source narratives were reduced to summaries or excerpts to fit the input limit.");
        HistorianReportSummary? previous;
        lock (gate)
            previous = archive.Latest.Values.FirstOrDefault(report => report.Level == period.Level &&
                HistorianPeriod.SameBoundary(report.End, period.Start) &&
                HistorianPeriod.SameBoundary(report.End - report.Start, period.End - period.Start));
        if (previous is not null)
        {
            token.ThrowIfCancellationRequested();
            HistorianReport? report;
            try { report = ReadReport(previous.Id, previous.Revision); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
            {
                report = null;
            }
            if (report is not null)
            {
                var context = JsonSerializer.Serialize(new { previous.Id, previous.Level, previous.Start,
                    previous.End, previous.Revision, report.Narrative }, HistorianJson.Options);
                var allowanceForContext = Math.Min(6000, settings.MaxInputCharacters - input.Length - 200);
                if (context.Length > allowanceForContext)
                    context = JsonSerializer.Serialize(new { previous.Id, previous.Level, previous.Start,
                        previous.End, previous.Revision, previous.Title, previous.Summary,
                        report.Narrative.QuestionsWorthInvestigating }, HistorianJson.Options);
                if (context.Length <= allowanceForContext)
                {
                    input.AppendLine("Optional preceding report of the same level. Background for follow-up only. Its observations are outside this report's factual interval.");
                    input.AppendLine(context);
                    previousReport = new(previous.Id, previous.Level, previous.Start, previous.End, previous.Revision);
                }
            }
        }
        if (input.Length > settings.MaxInputCharacters)
            throw new InvalidDataException("Evidence exceeds the configured historian input limit.");
        return input.ToString();

        bool IsUnchangedCompleteCounter(HistorianMetricSummary statistic) => statistic.Kind == "counter" &&
            statistic.Delta == 0 && statistic.CounterResets == 0 && statistic.MissingSamples == 0 &&
            statistic.BaselineSeconds <= period.Start && statistic.ObservedToSeconds == period.End;
    }

    private static object ProjectMetric(HistorianMetricSummary statistic)
    {
        if (statistic.Kind == "counter")
            return new
            {
                statistic.Metric, statistic.Dimensions,
                kind = statistic.Metric.EndsWith("_seconds", StringComparison.Ordinal) &&
                    statistic.Metric is not ("endurance.reserve_seconds" or "spawned.survival_seconds") ? "simulated_time_counter" : "counter",
                statistic.Delta, statistic.CounterResets, statistic.MissingSamples,
                statistic.ObservedFromSeconds, statistic.ObservedToSeconds, statistic.BaselineSeconds
            };
        return new
        {
            statistic.Metric, statistic.Dimensions, statistic.Kind, statistic.SampleCount, statistic.MissingSamples,
            statistic.Initial, statistic.Final, statistic.Minimum, statistic.Maximum, statistic.Average,
            statistic.ObservedFromSeconds, statistic.ObservedToSeconds
        };
    }

    private HistorianPeriod[] Candidates(double persisted, bool historical, int take, HistorianDependencies dependencies)
    {
        var queued = state.Jobs.Where(job => job.TimelineId == world.TimelineId).ToArray();
        var queuedIds = queued.Select(job => job.Period.Id).ToHashSet();
        var eligible = new Dictionary<string, HistorianPeriod>();
        foreach (var level in settings.Levels.Where(level => level.Enabled))
        {
            var interval = level.Interval(world.DaySeconds);
            var first = historical ? First(interval) : state.ScheduleStart[ScheduleKey(level, interval)];
            var last = HistorianPeriod.Completed(persisted, interval);
            var considered = new HashSet<string>();
            var found = new Dictionary<string, HistorianPeriod>();
            if (!historical)
                foreach (var job in queued.Where(job => job.Period.Level == level.Id))
                    Collect(job.Period, root: false);
            for (var index = first; index < last && found.Count < take; index++)
                Collect(Period(level, interval, index), root: true);
            foreach (var candidate in found.Values) eligible.TryAdd(candidate.Id, candidate);

            void Collect(HistorianPeriod period, bool root)
            {
                if (found.Count >= take || !considered.Add(period.Id) ||
                    period.Id == activePeriodId || !IsEligible(period, persisted) || !HasHistory(period)) return;
                var existing = archive.Latest.ContainsKey(period.Id);
                if (root && existing) return;
                var ready = !existing && !queuedIds.Contains(period.Id) && AttemptReady(period.Id, revision: 1);
                if (historical && !ready) return;

                var assessment = dependencies.Assess(period);
                if (assessment.Blockers.Length == 0)
                {
                    if (ready) found.Add(period.Id, period);
                    return;
                }
                if (historical) return;
                foreach (var blocker in assessment.Blockers)
                    Collect(new(blocker.Id, blocker.Level, blocker.Start, blocker.End), root: false);
            }
        }
        return eligible.Values.OrderBy(period => period.End).ThenBy(period => period.End - period.Start).Take(take).ToArray();
    }

    private bool CanRun(Job job, double persisted, HistorianDependencies dependencies)
    {
        var period = job.Period;
        if (!IsEligible(period, persisted) || !HasHistory(period) || !AttemptReady(period.Id, job.Revision)) return false;
        var latestRevision = archive.Latest.GetValueOrDefault(period.Id)?.Revision ?? 0;
        if (job.Revision != latestRevision + 1) return false;
        var assessment = dependencies.Assess(period);
        return assessment.Blockers.Length == 0 && (latestRevision == 0 || assessment.Affected);
    }

    private bool AttemptReady(string id, int revision)
    {
        var attempt = state.Attempts.GetValueOrDefault(id);
        return attempt is null || attempt.Revision != revision ||
            attempt.State == "retry_pending" && attempt.Count < settings.MaxAttempts && attempt.RetryAtUtc <= DateTimeOffset.UtcNow;
    }

    private bool HasHistory(HistorianPeriod period)
    {
        if (journalPresence.TryGetValue(period.Id, out var present)) return present;
        // Exact-end observations belong to the following period. Cache only saved windows.
        var record = history.Query(null, period.Start, period.End, null, 1).Records.FirstOrDefault();
        present = record is not null && record.SimulatedSeconds < period.End;
        journalPresence.Add(period.Id, present);
        return present;
    }

    private HistorianDependencies Dependencies() => new(world, settings.Levels, archive.Latest, HasHistory, DescribeMissing, historyStart);

    private HistorianBlocker DescribeMissing(HistorianPeriod period)
    {
        var attempt = state.Attempts.GetValueOrDefault(period.Id);
        var enabled = settings.Levels.Any(level => level.Id == period.Level && level.Enabled);
        var periodState = !enabled ? "disabled" : period.Id == activePeriodId ? "generating" :
            attempt?.State ?? (state.Jobs.Any(job => job.Period.Id == period.Id) ? "queued" : "missing");
        return new(period.Id, period.Level, period.Start, period.End, periodState,
            attempt?.State == "retry_pending" ? attempt.RetryAtUtc : null, attempt?.Error);
    }

    private object DescribePeriod(HistorianPeriod period, HistorianDependencies dependencies)
    {
        var detail = DescribeMissing(period);
        var hasHistory = HasHistory(period);
        var blockers = hasHistory ? dependencies.Assess(period).Blockers : [];
        var periodState = !hasHistory ? "history_unavailable" : blockers.Length > 0 ? "dependency_blocked" : detail.State;
        return new { level = period.Level, period.Start, period.End, state = periodState, detail.RetryAtUtc, detail.Error, blockers };
    }

    private bool IsEligible(HistorianPeriod period, double persisted)
    {
        var level = settings.Levels.FirstOrDefault(level => level.Enabled && level.Id == period.Level);
        if (level is null) return false;
        var interval = level.Interval(world.DaySeconds);
        var index = (long)Math.Round(period.Start / interval);
        return index >= First(interval) && period.End <= persisted && Period(level, interval, index) == period;
    }

    private (long Missing, long Unavailable) CountMissing(HistorianLevel level, long completed, double interval)
    {
        long missing = 0;
        long unavailable = 0;
        for (var index = First(interval); index < completed; index++)
        {
            var period = Period(level, interval, index);
            if (archive.Latest.ContainsKey(period.Id)) continue;
            if (HasHistory(period)) missing++;
            else unavailable++;
        }
        return (missing, unavailable);
    }

    private long First(double interval) => HistorianPeriod.Completed(historyStart ?? 0, interval);

    private HistorianPeriod Period(HistorianLevel level, double interval, long index) =>
        HistorianPeriod.At(world.WorldId, world.TimelineId, level.Id, interval, index);
    private static HistorianPeriod ReportPeriod(HistorianReportSummary report) => new(report.Id, report.Level, report.Start, report.End);
    private string ScheduleKey(HistorianLevel level, double interval) =>
        $"{world.TimelineId:N}/{level.Id}/{HistorianJson.Number(interval)}";
    private int RequestsToday() => state.UtcDay == DateOnly.FromDateTime(DateTime.UtcNow) ? state.RequestsToday : 0;

    private DateTimeOffset? NextRequestUtc()
    {
        if (RequestsToday() >= settings.MaxRequestsPerUtcDay)
            return new(DateTime.UtcNow.Date.AddDays(1), TimeSpan.Zero);
        var next = state.LastRequestAtUtc?.AddSeconds(settings.RequestSpacingSeconds);
        return next > DateTimeOffset.UtcNow ? next : null;
    }

    private void RecordUsage(int? input, int? output, string model)
    {
        if (input is null && output is null)
        {
            state.Usage = state.Usage with { EstimatedCost = null };
            return;
        }
        var usage = state.Usage;
        var priced = input is not null && output is not null && settings.Pricing.TryGetValue(model, out var price) &&
            price.InputPerMillion >= 0 && price.OutputPerMillion >= 0;
        var cost = priced && settings.Pricing.TryGetValue(model, out var rate)
            ? (input.GetValueOrDefault() * rate.InputPerMillion + output.GetValueOrDefault() * rate.OutputPerMillion) / 1_000_000
            : (decimal?)null;
        state.Usage = usage with { InputTokens = usage.InputTokens + input.GetValueOrDefault(),
            OutputTokens = usage.OutputTokens + output.GetValueOrDefault(),
            UnmeteredRequests = usage.UnmeteredRequests - (input is not null && output is not null ? 1 : 0),
            EstimatedCost = usage.EstimatedCost + cost };
    }

    private void RecordPreparationFailure(Job work)
    {
        var period = work.Period;
        var count = state.Attempts.GetValueOrDefault(period.Id)?.Count ?? 0;
        state.Attempts[period.Id] = new(period, count + 1, DateTimeOffset.UtcNow, "failed",
            "Local report input could not be prepared. Check history storage and the historian input limit.", work.Revision);
        state.Jobs.RemoveAll(job => job.Period.Id == period.Id);
        status = "report_failed";
        SaveState();
    }

    private void Fail(Job work, string error)
    {
        var period = work.Period;
        var count = state.Attempts[period.Id].Count;
        var failed = count >= settings.MaxAttempts;
        state.Attempts[period.Id] = new(period, count, DateTimeOffset.UtcNow.AddSeconds(settings.RetrySeconds),
            failed ? "failed" : "retry_pending", error, work.Revision);
        if (failed) state.Jobs.RemoveAll(job => job.Period.Id == period.Id);
        status = "report_failed";
        SaveState();
    }

    private IResult Unavailable() => Results.Json(new { error = "The historian is unavailable.", state = status, credentialStatus },
        statusCode: StatusCodes.Status503ServiceUnavailable);

    private void Signal()
    {
        if (wake.CurrentCount == 0) wake.Release();
    }

    private void SaveState()
    {
        var stage = statePath + ".tmp";
        using (var file = new FileStream(stage, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(file, state, HistorianJson.Options);
            file.Flush(flushToDisk: true);
        }
        File.Move(stage, statePath, overwrite: true);
    }

    private bool TrySaveState()
    {
        try { SaveState(); return true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status = "storage_error";
            return false;
        }
    }

    private static T ReadFile<T>(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        return JsonSerializer.Deserialize<T>(file, HistorianJson.Options) ??
            throw new InvalidDataException("The chronicle contains an empty file.");
    }
}
