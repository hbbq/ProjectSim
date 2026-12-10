using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

internal static class HistorianTests
{
    private static readonly HistorianNarrative Narrative = new("En stilla period", "Befolkningen observerades.", [], [], [], [], [], []);

    public static Task PeriodBoundaries()
    {
        var settings = new HistorianSettings();
        settings.Validate(86400);
        Equal(21600d, settings.Period.Interval(86400));
        Equal(86400d, settings.Daily.Interval(86400));
        Equal(604800d, settings.Weekly.Interval(86400));
        Equal(2592000d, settings.Monthly.Interval(86400));
        Equal(30d, settings.Period.Interval(120));
        Equal(0L, HistorianPeriod.Completed(21599.99, 21600));
        Equal(1L, HistorianPeriod.Completed(21600, 21600));
        Equal(1L, HistorianPeriod.Completed(21600, 21600));
        Equal(4L, HistorianPeriod.Completed(86400, 21600));
        var world = Guid.NewGuid();
        var timeline = Guid.NewGuid();
        var period = HistorianPeriod.At(world, timeline, "period", 21600, 2);
        Equal(period, HistorianPeriod.At(world, timeline, "period", 21600, 2));
        Equal(43200d, period.Start);
        Equal(64800d, period.End);
        Check(period.Id != HistorianPeriod.At(world, Guid.NewGuid(), "period", 21600, 2).Id);
        Check(period.Id != HistorianPeriod.At(Guid.NewGuid(), timeline, "period", 21600, 2).Id);
        return Task.CompletedTask;
    }

    public static Task MonthlyCoverage()
    {
        var settings = new HistorianSettings();
        var world = Guid.NewGuid();
        var timeline = Guid.NewGuid();
        var daily = Period(settings.Daily, 0);
        var dailyPlan = HistorianSources.Plan(daily, settings.Levels, settings.Daily, 86400, world, timeline);
        Equal(4, dailyPlan.Length);
        Check(dailyPlan.All(period => period.Level == "period"));
        Equal(0d, dailyPlan[0].Start);
        Equal(86400d, dailyPlan[^1].End);
        var weeklyPlan = HistorianSources.Plan(Period(settings.Weekly, 0), settings.Levels, settings.Weekly, 86400, world, timeline);
        Equal(7, weeklyPlan.Length);
        Check(weeklyPlan.All(period => period.Level == "daily"));
        foreach (var index in new[] { 0, 1, 2 })
        {
            var parent = Period(settings.Monthly, index);
            var plan = HistorianSources.Plan(parent, settings.Levels, settings.Monthly, 86400, world, timeline);
            Check(plan.Any(period => period.Level == "weekly"));
            Check(plan.Any(period => period.Level == "daily"));
            var position = parent.Start;
            foreach (var dependency in plan)
            {
                Equal(position, dependency.Start);
                Check(dependency.End <= parent.End);
                Check(dependency.Level is "weekly" or "daily");
                position = dependency.End;
            }
            Equal(parent.End, position);
            Equal(30d, plan.Sum(period => (period.End - period.Start) / 86400));
        }
        var secondMonth = HistorianSources.Plan(Period(settings.Monthly, 1), settings.Levels, settings.Monthly, 86400, world, timeline);
        Equal("daily", secondMonth[0].Level);
        Equal("daily", secondMonth[^1].Level);
        foreach (var daySeconds in new[] { 86400.1, 86400.01 })
        {
            foreach (var (level, index) in new[] { (settings.Weekly, 18), (settings.Monthly, 0) })
            {
                var parent = HistorianPeriod.At(world, timeline, level.Id, level.Interval(daySeconds), index);
                var plan = HistorianSources.Plan(parent, settings.Levels, level, daySeconds, world, timeline);
                Check(HistorianPeriod.SameBoundary(parent.Start, plan[0].Start));
                Check(HistorianPeriod.SameBoundary(parent.End, plan[^1].End));
                for (var child = 1; child < plan.Length; child++)
                    Check(HistorianPeriod.SameBoundary(plan[child - 1].End, plan[child].Start));
            }
        }
        return Task.CompletedTask;

        HistorianPeriod Period(HistorianLevel level, long index) =>
            HistorianPeriod.At(world, timeline, level.Id, level.Interval(86400), index);
    }
    public static async Task FactualAggregation()
    {
        using var fixture = new Fixture();
        var journal = fixture.History;
        await journal.AppendAsync([
            journal.Record(1, 0, 0, "event", "WorldCreated", new { applicationVersion = "old" }),
            Metric(journal, 2, 0, Point("population.living", 10), Point("population.spawned", 9), Point("construction.work_seconds", 0)),
            Metric(journal, 3, 5, Point("population.living", 14), Point("population.spawned", 2),
                Point("animal.average_hydration", 45), Point("construction.work_seconds", 20)),
            Metric(journal, 4, 10, Point("population.living", 0), Point("population.spawned", 5), Point("construction.work_seconds", 60)),
            journal.Record(5, 10, 10, "event", "ApplicationUpgraded", new { currentVersion = "new" })
        ]);
        var facts = HistorianFacts.Build(journal, 0, 10, true, true);
        Equal(2, facts.Sampling.MetricSamples);
        Equal("old", facts.StartApplicationVersion);
        var population = facts.Statistics.Single(stat => stat.Metric == "population.living");
        Equal(10m, population.Initial);
        Equal(14m, population.Final);
        Equal(12m, population.Average);
        var hydration = facts.Statistics.Single(stat => stat.Metric == "animal.average_hydration");
        Equal(1, hydration.SampleCount);
        Equal(1, hydration.MissingSamples);
        Equal(45m, hydration.Average);
        var spawned = facts.Statistics.Single(stat => stat.Metric == "population.spawned");
        Equal(60m, facts.Statistics.Single(stat => stat.Metric == "construction.work_seconds").Delta);
        Equal(5m, spawned.Delta);
        Equal(1, spawned.CounterResets);
        Equal(0d, spawned.BaselineSeconds);
        Equal(10d, spawned.ObservedToSeconds);
        Check(facts.Events.All(item => item.Type != "ApplicationUpgraded"));
        Check(facts.Limitations.Any(item => item.Contains("reset", StringComparison.OrdinalIgnoreCase)));
        var after = HistorianFacts.Build(journal, 10, 20, true, true);
        Equal("new", after.StartApplicationVersion);
        Equal(0m, after.Statistics.Single(stat => stat.Metric == "population.living").Average);

        using var unknown = new Fixture();
        await unknown.History.AppendAsync([
            Metric(unknown.History, 1, 2, Point("population.natural_births", 4)),
            Metric(unknown.History, 2, 6, Point("population.natural_births", 7))
        ]);
        var partial = HistorianFacts.Build(unknown.History, 0, 10, true, true);
        var births = partial.Statistics.Single();
        Equal<double?>(null, births.BaselineSeconds);
        Equal(2d, births.ObservedFromSeconds);
        Equal(3m, births.Delta);
        Check(partial.Limitations.Any(item => item.Contains("baseline", StringComparison.OrdinalIgnoreCase)));

        using var observed = new Fixture();
        var observedJournal = observed.History;
        await observedJournal.AppendAsync([
            Population(1, 0, 0, 0, 0, 0, 0),
            Population(2, 5, 1, 2, 3, 100, 40),
            observedJournal.Record(3, 6, 6, "lifecycle", "Death", new
            {
                id = 42, displayName = "Alva", species = "A", cause = "Dehydration", lifetime = new { observedSeconds = 6 },
                death = new { cause = "Dehydration", ageSeconds = 6 },
                diagnostics = Enumerable.Range(0, 10).Select(index => new { simulatedSeconds = index }).ToArray()
            }),
            observedJournal.Record(4, 7, 7, "event", "WorldObservabilityIntroduced", new { metricDefinitionVersion = 1 }),
            Population(5, 10, 1, 3, 4, 200, 50)
        ]);
        var instrumented = HistorianFacts.Build(observedJournal, 0, 10, true, true);
        var balance = instrumented.PopulationBalances!.Single();
        Equal(10m, balance.InitialPopulation);
        Equal(10m, balance.FinalPopulation);
        Equal(1m, balance.NaturalBirths);
        Equal(3m, balance.ArtificialSpawns);
        Equal(4m, balance.Deaths);
        Equal(6m, balance.LargestTurnover);
        Equal(0d, balance.TurnoverFromSeconds);
        Equal(5d, balance.TurnoverToSeconds);
        Equal(1, instrumented.LifecycleCounts!.Single().Count);
        Equal("Alva", instrumented.SelectedIndividuals!.Single().Payload.GetProperty("displayName").GetString());
        Equal(6, instrumented.SelectedIndividuals!.Single().Payload.GetProperty("diagnostics").GetArrayLength());
        Equal(1, instrumented.DefinitionChanges!.Length);
        var hungry = instrumented.Statistics.Single(stat => stat.Metric == "animal.hungry_seconds");
        Equal("counter", hungry.Kind);
        Equal(50m, hungry.Delta);
        Check(hungry.Measurement!.Contains("simulated individual-seconds", StringComparison.Ordinal));
        var daylightPopulation = instrumented.DaylightStatistics!.Single(stat => stat.Metric == "population.living");
        Equal("Day", daylightPopulation.Dimensions["daylightPhase"]);
        Equal(10m, daylightPopulation.Average);
        Equal(2, daylightPopulation.SampleCount);
        var lifecycleOnly = HistorianFacts.Build(observedJournal, 6, 7, false, true);
        Check(lifecycleOnly.HasEvidence);
        Equal(1, lifecycleOnly.SelectedIndividuals!.Length);

        HistoryRecord Population(long sequence, double seconds, decimal naturalBirths, decimal artificialSpawns,
            decimal deaths, decimal observedSeconds, decimal hungrySeconds) => Metric(observedJournal, sequence, seconds,
            Point("population.living", 10, ("species", "A")),
            Point("population.natural_births", naturalBirths, ("species", "A")),
            Point("population.spawned", artificialSpawns, ("species", "A")),
            Point("population.deaths", deaths, ("species", "A")),
            Point("world.daylight_phase", 1, ("daylightPhase", "Day")),
            Point("animal.observed_seconds", observedSeconds, ("species", "A"), ("daylightPhase", "Day")),
            Point("animal.hungry_seconds", hungrySeconds, ("species", "A"), ("daylightPhase", "Day")));
    }

    public static async Task TimelineIsolation()
    {
        using var fixture = new Fixture();
        var original = fixture.History;
        await original.AppendAsync([
            Metric(original, 1, 0, Point("population.living", 3)),
            original.Record(2, 5, 5, "event", "SpeciesExtinct", new { species = "abandoned" })
        ]);
        var fork = TimelineHistory.Restore(fixture.HistoryDirectory, fixture.WorldId,
            new(original.TimelineId, 1), maxTick: 0, maxSimulatedSeconds: 0);
        Check(fork.TimelineId != original.TimelineId);
        await fork.AppendAsync([
            fork.Record(2, 5, 5, "event", "ContentIntroduced", new { species = "current" }),
            Metric(fork, 3, 10, Point("population.living", 4))
        ]);
        var evidence = HistorianFacts.Build(fork, 0, 20, true, true);
        Equal(1, evidence.Events.Length);
        Equal("ContentIntroduced", evidence.Events[0].Type);
        Check(evidence.Events[0].Id.StartsWith(fork.TimelineId.ToString(), StringComparison.Ordinal));
        Equal(4m, evidence.Statistics.Single().Final);
    }

    public static async Task ResponsesTransport()
    {
        Check(!HistorianCredential.IsValidApiKey("\u0016"));
        Check(!HistorianCredential.IsValidApiKey("sk-proj-test\r\n"));
        Check(HistorianCredential.IsValidApiKey("sk-proj-test_123"));
        using var malformed = new HistorianOpenAI(new HttpClient(new FakeHttpHandler()),
            () => throw new HistorianCredentialFormatException());
        Check(malformed.CredentialStatus.Contains("malformed", StringComparison.Ordinal));
        var handler = new FakeHttpHandler();
        using var api = new HistorianOpenAI(new HttpClient(handler), () => "fake-projectsim-key");
        var level = new HistorianSettings().Period;
        var result = await api.GenerateAsync(level, "Swedish", "local evidence", CancellationToken.None);
        Equal("En stilla period", result.Narrative.Title);
        Equal(120, result.InputTokens);
        Equal(30, result.OutputTokens);
        var body = handler.Body;
        Check(!body.GetProperty("store").GetBoolean());
        Equal("local evidence", body.GetProperty("input").GetString());
        Check(!body.TryGetProperty("conversation", out _));
        Check(!body.TryGetProperty("previous_response_id", out _));
        Check(!body.TryGetProperty("tools", out _));
        Equal("json_schema", body.GetProperty("text").GetProperty("format").GetProperty("type").GetString());
        handler.Truncate = true;
        try
        {
            await api.GenerateAsync(level, "Swedish", "local evidence", CancellationToken.None);
            throw new InvalidOperationException("Expected an output-limit failure.");
        }
        catch (HistorianApiException ex)
        {
            Check(ex.Message.Contains($"{level.MaxOutputTokens}-token output limit", StringComparison.Ordinal));
            Equal(level.MaxOutputTokens, ex.OutputTokens);
        }
        handler.Truncate = false;
        handler.Fail = true;
        try
        {
            await api.GenerateAsync(level, "Swedish", "local evidence", CancellationToken.None);
            throw new InvalidOperationException("Expected sanitized API failure.");
        }
        catch (HistorianApiException ex)
        {
            Check(ex.Message.Contains("429", StringComparison.Ordinal));
            Check(!ex.Message.Contains("sensitive-server-body", StringComparison.Ordinal));
        }
    }

    public static async Task WorkerLifecycle()
    {
        using var fixture = new Fixture();
        await fixture.History.AppendAsync([
            Metric(fixture.History, 1, 0, Point("population.living", 3)),
            Metric(fixture.History, 2, 21600, Point("population.living", 4))
        ]);
        var current = new HistorianBoundary(21600, DateTimeOffset.UtcNow);
        var api = new FakeApi { FailuresRemaining = 1, Block = true };
        using (var worker = fixture.Worker(api, () => Volatile.Read(ref current)))
        {
            await worker.StartAsync(CancellationToken.None);
            await Until(() => Volatile.Read(ref api.Calls) >= 1);
            // Reading viewer status and changing the detached saved boundary remain possible while the API is pending.
            var status = JsonSerializer.SerializeToElement(worker.Status(), HistorianJson.Options);
            Equal("generating", status.GetProperty("state").GetString());
            Volatile.Write(ref current, new(21601, DateTimeOffset.UtcNow));
            Equal(21601d, JsonSerializer.SerializeToElement(worker.Status(), HistorianJson.Options)
                .GetProperty("persistedSimulatedSeconds").GetDouble());
            api.Release.TrySetResult();
            await Until(() => worker.Reports(null, null, 10).Length == 1, 12000);
            Equal(2, api.Calls);
            var report = worker.Reports(null, null, 10).Single();
            Check(worker.ReadReport(report.Id) is not null);
            var duplicate = worker.Queue(new("period", 0));
            Equal(409, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)duplicate).StatusCode);
            await worker.StopAsync(CancellationToken.None);
        }
        var restartApi = new FakeApi();
        using (var restarted = fixture.Worker(restartApi, () => Volatile.Read(ref current)))
        {
            await restarted.StartAsync(CancellationToken.None);
            await Until(() => restarted.Reports(null, null, 10).Length == 1);
            await Task.Delay(150);
            Equal(0, restartApi.Calls);
            var status = JsonSerializer.SerializeToElement(restarted.Status(), HistorianJson.Options);
            Equal(2, status.GetProperty("usage").GetProperty("requests").GetInt32());
            Equal(120L, status.GetProperty("usage").GetProperty("inputTokens").GetInt64());
            await restarted.StopAsync(CancellationToken.None);
        }
    }

    public static async Task MissingCredentials()
    {
        using var fixture = new Fixture();
        await fixture.History.AppendAsync([
            Metric(fixture.History, 1, 0, Point("population.living", 3)),
            Metric(fixture.History, 2, 21600, Point("population.living", 4))
        ]);
        var api = new FakeApi { CredentialStatus = "credential unavailable" };
        using var worker = fixture.Worker(api, () => new(21600, DateTimeOffset.UtcNow));
        await worker.StartAsync(CancellationToken.None);
        await Until(() => JsonSerializer.SerializeToElement(worker.Status(), HistorianJson.Options)
            .GetProperty("state").GetString() == "credentials_unavailable");
        Equal(0, api.Calls);
        var status = JsonSerializer.SerializeToElement(worker.Status(), HistorianJson.Options);
        Equal(1L, status.GetProperty("levels")[0].GetProperty("missingCount").GetInt64());
        Equal(0, worker.Reports(null, null, 10).Length);
        await worker.StopAsync(CancellationToken.None);
    }

    public static async Task DependencyOrdering()
    {
        using var fixture = new Fixture();
        await fixture.SampleDay();
        var api = new FakeApi();
        using var worker = fixture.Worker(api, () => new(86400, DateTimeOffset.UtcNow),
            new() { ["Daily:Enabled"] = "true" });
        await worker.StartAsync(CancellationToken.None);
        await Until(() => Status(worker).GetProperty("credentialStatus").GetString() == "ready");
        var backfillPreview = JsonSerializer.SerializeToElement(
            ((Microsoft.AspNetCore.Http.IValueHttpResult)worker.Backfill(new(2, true))).Value, HistorianJson.Options);
        Check(backfillPreview.GetProperty("requestCount").GetInt32() <= 2);
        Check(backfillPreview.GetProperty("periods").EnumerateArray().All(period =>
            period.GetProperty("level").GetString() == "period"));
        var blocked = worker.Queue(new("daily", 0));
        Equal(409, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)blocked).StatusCode);
        await Until(() => worker.Reports("daily", null, 10).Length == 1, 15000);
        var calls = api.Requests.ToArray();
        Equal(5, calls.Length);
        Check(calls.Take(4).All(call => call.Level == "period"));
        Equal("daily", calls[^1].Level);
        Equal(4, calls.Take(4).Select(call => call.Start).Distinct().Count());
        var daily = worker.ReadReport(worker.Reports("daily", null, 1).Single().Id)!;
        Equal(4, daily.Sources.Length);
        Check(daily.Sources.All(source => source.Level == "period" && source.Revision == 1));
        Equal(4, daily.Evidence.Sampling.MetricSamples);
        Equal(0m, daily.Evidence.Statistics.Single(stat => stat.Metric == "resources.withdrawn").Delta);
        var wireEvidence = JsonDocument.Parse(calls[^1].Input.Split('\n')[0]).RootElement.GetProperty("evidence");
        Check(wireEvidence.GetProperty("statistics").EnumerateArray().All(stat => stat.GetProperty("metric").GetString() != "resources.withdrawn"));
        Check(wireEvidence.GetProperty("zeroCounterSeries").EnumerateArray().Any(stat => stat.GetProperty("metric").GetString() == "resources.withdrawn"));
        var consumption = wireEvidence.GetProperty("statistics").EnumerateArray().Single(stat => stat.GetProperty("metric").GetString() == "food.consumed");
        Equal(4m, consumption.GetProperty("delta").GetDecimal());
        Check(!consumption.TryGetProperty("average", out _));
        Check(!consumption.TryGetProperty("initial", out _));
        Check(calls[^1].Input.Contains("En stilla period", StringComparison.Ordinal));
        var secondPeriod = worker.ReadReport(worker.Reports("period", null, 10).Single(report => report.Start == 21600).Id)!;
        Equal(0, secondPeriod.Sources.Length);
        Equal(0d, secondPeriod.PreviousReport!.Start);
        Equal(1, secondPeriod.PreviousReport.Revision);
        Check(calls.Single(call => call.Level == "period" && call.Start == 21600).Input
            .Contains("Optional preceding report of the same level", StringComparison.Ordinal));
        Check(!calls.Single(call => call.Level == "period" && call.Start == 0).Input
            .Contains("Optional preceding report of the same level", StringComparison.Ordinal));
        var preview = worker.Backfill(new(4, true));
        Equal(200, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)preview).StatusCode);
        await worker.StopAsync(CancellationToken.None);
    }

    public static async Task DeferredLegacyBackfill()
    {
        using var fixture = new Fixture();
        await fixture.SampleDay();
        var parent = fixture.Period(new HistorianSettings().Daily, 0);
        var directory = Path.GetDirectoryName(fixture.ReportDirectory)!;
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "scheduler.json"), JsonSerializer.Serialize(new
        {
            jobs = new[] { new { period = parent, timelineId = fixture.History.TimelineId, backfill = true } },
            utcDay = DateOnly.FromDateTime(DateTime.UtcNow),
            requestsToday = 1,
            usage = new { requests = 1 }
        }, HistorianJson.Options));

        var api = new FakeApi();
        using var worker = fixture.Worker(api, () => new(86400, DateTimeOffset.UtcNow),
            new() { ["Daily:Enabled"] = "true", ["BackfillLimit"] = "1", ["MaxRequestsPerUtcDay"] = "1" });
        await worker.StartAsync(CancellationToken.None);
        await Until(() => Status(worker).GetProperty("state").GetString() == "rate_limited");
        var result = worker.Backfill(new(1, false));
        Equal(202, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)result).StatusCode);
        Equal(2, Status(worker).GetProperty("backfill").GetProperty("pending").GetInt32());
        Equal(0, api.Calls);
        await worker.StopAsync(CancellationToken.None);
    }

    public static async Task FailedDependencyRecovery()
    {
        using var fixture = new Fixture();
        await fixture.SampleDay();
        var api = new FakeApi { FailStart = 0 };
        var options = new Dictionary<string, string?> { ["Daily:Enabled"] = "true", ["MaxAttempts"] = "1" };
        using (var worker = fixture.Worker(api, () => new(86400, DateTimeOffset.UtcNow), options))
        {
            await worker.StartAsync(CancellationToken.None);
            await Until(() => worker.Reports("period", null, 10).Length == 3, 15000);
            Equal(0, worker.Reports("daily", null, 10).Length);
            Equal(4, api.Calls);
            var daily = Status(worker).GetProperty("levels")[1].GetProperty("latestMissing")[0];
            Equal("dependency_blocked", daily.GetProperty("state").GetString());
            Check(daily.GetProperty("blockers").EnumerateArray().Any(blocker =>
                blocker.GetProperty("state").GetString() == "failed" && blocker.GetProperty("start").GetDouble() == 0));
            Equal(409, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)worker.Queue(new("daily", 0))).StatusCode);
            await worker.StopAsync(CancellationToken.None);
        }
        var recovery = new FakeApi();
        using (var restarted = fixture.Worker(recovery, () => new(86400, DateTimeOffset.UtcNow), options))
        {
            await restarted.StartAsync(CancellationToken.None);
            await Until(() => Status(restarted).GetProperty("credentialStatus").GetString() == "ready");
            await Task.Delay(150);
            Equal(0, recovery.Calls);
            Equal(4, Status(restarted).GetProperty("usage").GetProperty("requests").GetInt32());
            Equal(202, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)restarted.Queue(new("period", 0))).StatusCode);
            await Until(() => restarted.Reports("daily", null, 10).Length == 1, 10000);
            Equal(2, recovery.Calls);
            Equal(6, Status(restarted).GetProperty("usage").GetProperty("requests").GetInt32());
            await restarted.StopAsync(CancellationToken.None);
        }
    }

    public static async Task HistoricalGapCoverage()
    {
        using var fixture = new Fixture();
        await fixture.History.AppendAsync(Enumerable.Range(2, 27).Select(index =>
            Metric(fixture.History, index - 1, index * 21600, Point("population.living", 3))).ToArray());
        var api = new FakeApi();
        using var worker = fixture.Worker(api, () => new(86400, DateTimeOffset.UtcNow),
            new() { ["Daily:Enabled"] = "true" });
        await worker.StartAsync(CancellationToken.None);
        await Until(() => worker.Reports("daily", null, 10).Length == 1, 10000);
        var daily = worker.ReadReport(worker.Reports("daily", null, 1).Single().Id)!;
        Equal(2, daily.Sources.Length);
        Equal(3, api.Calls);
        Check(daily.Coverage.Any(coverage => coverage.State == "history_unavailable" && coverage.Start == 0));
        Equal(43200d, daily.Coverage.Where(coverage => coverage.State == "history_unavailable")
            .Sum(coverage => coverage.End - coverage.Start));
        Check(api.Requests.Last().Input.Contains("history_unavailable", StringComparison.Ordinal));
        await worker.StopAsync(CancellationToken.None);

        var settings = new HistorianSettings();
        var archive = new HistorianArchive(fixture.ReportDirectory,
            new(fixture.WorldId, fixture.History.TimelineId, "Test world", DateTimeOffset.UtcNow, 86400));
        archive.Initialize(CancellationToken.None);
        for (var day = 1; day < 7; day++)
        {
            var sources = new List<HistorianSource>();
            for (var quarter = 0; quarter < 4; quarter++)
            {
                var period = fixture.Period(settings.Period, day * 4 + quarter);
                archive.Write(fixture.Report(period));
                sources.Add(new(period.Id, period.Level, period.Start, period.End));
            }
            archive.Write(fixture.Report(fixture.Period(settings.Daily, day)) with
            {
                Sources = sources.ToArray(),
                Coverage = sources.Select(source => new HistorianCoverage(source.Level, source.Start, source.End, "reported")).ToArray()
            });
        }
        var higherApi = new FakeApi();
        using var higher = fixture.Worker(higherApi, () => new(604800, DateTimeOffset.UtcNow),
            new() { ["Daily:Enabled"] = "true", ["Weekly:Enabled"] = "true" });
        await higher.StartAsync(CancellationToken.None);
        await Until(() => higher.Reports("weekly", null, 10).Length == 1, 6000);
        var weekly = higher.ReadReport(higher.Reports("weekly", null, 1).Single().Id)!;
        Equal(7, weekly.Sources.Length);
        Equal(1, higherApi.Calls);
        Check(weekly.Coverage.Any(coverage => coverage.State == "history_unavailable" && coverage.Start == 0));
        await higher.StopAsync(CancellationToken.None);
    }

    public static async Task ControlledRegeneration()
    {
        using var fixture = new Fixture();
        await fixture.SampleDay();
        var settings = new HistorianSettings();
        var archive = new HistorianArchive(fixture.ReportDirectory,
            new(fixture.WorldId, fixture.History.TimelineId, "Test world", DateTimeOffset.UtcNow, 86400));
        archive.Initialize(CancellationToken.None);
        for (var index = 0; index < 4; index++)
        {
            var period = fixture.Period(settings.Period, index);
            archive.Write(fixture.Report(period));
            if (index == 0) archive.Write(fixture.Report(period) with { Revision = 2 });
        }
        var dailyPeriod = fixture.Period(settings.Daily, 0);
        var old = fixture.Report(dailyPeriod) with
        {
            Coverage = [new(null, 0, 86400, "facts_only")],
            Narrative = Narrative with { Title = "Tidigare ofullständig dag" }
        };
        archive.Write(old);
        var originalPath = Path.Combine(fixture.ReportDirectory, old.Id + ".json");
        var legacy = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(originalPath))!.AsObject();
        legacy.Remove("revision");
        var originalContent = legacy.ToJsonString(HistorianJson.Options);
        File.WriteAllText(originalPath, originalContent);
        var api = new FakeApi();
        using (var worker = fixture.Worker(api, () => new(86400, DateTimeOffset.UtcNow),
            new() { ["Daily:Enabled"] = "true" }))
        {
            await worker.StartAsync(CancellationToken.None);
            await Until(() => Status(worker).GetProperty("credentialStatus").GetString() == "ready");
            Equal(0, api.Calls);
            var revisions = JsonSerializer.SerializeToElement(worker.Revisions(old.Id), HistorianJson.Options);
            Check(revisions.GetProperty("affected").GetBoolean());
            Check(revisions.GetProperty("canRegenerate").GetBoolean());
            Equal(202, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)worker.Regenerate(old.Id)).StatusCode);
            await Until(() => worker.ReadReport(old.Id)?.Revision == 2, 6000);
            var current = worker.ReadReport(old.Id)!;
            Equal(4, current.Sources.Length);
            Equal(2, current.Sources.Single(source => source.Start == 0).Revision);
            Equal("Tidigare ofullständig dag", worker.ReadReport(old.Id, 1)!.Narrative.Title);
            Equal(originalContent, File.ReadAllText(originalPath));
            revisions = JsonSerializer.SerializeToElement(worker.Revisions(old.Id), HistorianJson.Options);
            Equal(2, revisions.GetProperty("revisions").GetArrayLength());
            Check(!revisions.GetProperty("affected").GetBoolean());
            Equal(409, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)worker.Regenerate(old.Id)).StatusCode);
            await worker.StopAsync(CancellationToken.None);
        }
        var restartedApi = new FakeApi();
        using (var restarted = fixture.Worker(restartedApi, () => new(86400, DateTimeOffset.UtcNow),
            new() { ["Daily:Enabled"] = "true" }))
        {
            await restarted.StartAsync(CancellationToken.None);
            await Until(() => restarted.ReadReport(old.Id)?.Revision == 2);
            Equal(0, restartedApi.Calls);
            Equal("Tidigare ofullständig dag", restarted.ReadReport(old.Id, 1)!.Narrative.Title);
            Equal(1, Status(restarted).GetProperty("usage").GetProperty("requests").GetInt32());
            await restarted.StopAsync(CancellationToken.None);
        }
    }

    private static JsonElement Status(HistorianWorker worker) =>
        JsonSerializer.SerializeToElement(worker.Status(), HistorianJson.Options);
    private static HistoryRecord Metric(TimelineHistory journal, long sequence, double seconds, params object[] points) =>
        journal.Record(sequence, (long)seconds, seconds, "metric", "WorldMetrics", points);

    private static object Point(string metric, decimal value, params (string Name, string Value)[] dimensions) =>
        new { metric, dimensions = dimensions.ToDictionary(pair => pair.Name, pair => pair.Value), value };

    private static async Task Until(Func<bool> condition, int milliseconds = 6000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline) throw new InvalidOperationException("Historian did not reach the expected state.");
            await Task.Delay(20);
        }
    }

    private static void Equal<T>(T expected, T actual) =>
        Check(EqualityComparer<T>.Default.Equals(expected, actual), $"Expected {expected}, got {actual}.");
    private static void Check(bool condition, string message = "Assertion failed.")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Fixture : IDisposable
    {
        public Guid WorldId { get; } = Guid.NewGuid();
        private string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "ProjectSim-historian-" + Guid.NewGuid().ToString("N"));
        public string HistoryDirectory => Path.Combine(DirectoryPath, "history");
        public TimelineHistory History { get; }

        public Fixture() => History = TimelineHistory.Create(HistoryDirectory, WorldId);

        public HistorianWorker Worker(IHistorianApi api, Func<HistorianBoundary> boundary,
            Dictionary<string, string?>? overrides = null)
        {
            var values = new Dictionary<string, string?>
            {
                ["PollSeconds"] = "1", ["RetrySeconds"] = "1", ["RequestSpacingSeconds"] = "1",
                ["MaxAttempts"] = "2", ["Daily:Enabled"] = "false", ["Weekly:Enabled"] = "false", ["Monthly:Enabled"] = "false"
            };
            if (overrides is not null)
                foreach (var entry in overrides) values[entry.Key] = entry.Value;
            var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            return new(new(WorldId, History.TimelineId, "Test world", DateTimeOffset.UtcNow, 86400),
                History, DirectoryPath, boundary, config, api, NullLogger<HistorianWorker>.Instance);
        }

        public string ReportDirectory => Path.Combine(DirectoryPath, "chronicle", WorldId.ToString("N"), History.TimelineId.ToString("N"));

        public HistorianPeriod Period(HistorianLevel level, long index) =>
            HistorianPeriod.At(WorldId, History.TimelineId, level.Id, level.Interval(86400), index);

        public HistorianReport Report(HistorianPeriod period) => new(period.Id, WorldId, History.TimelineId,
            period.Level, period.Start, period.End, null, null, DateTimeOffset.UtcNow, "fake-model",
            "Swedish", "none", 2400, "", true, true, [], 120, 30, Narrative,
            HistorianFacts.Build(History, period.Start, period.End, true, true), [], []);

        public Task SampleDay() => History.AppendAsync([
            Metric(History, 1, 0, Point("population.living", 3), Point("resources.withdrawn", 0), Point("food.consumed", 0)),
            Metric(History, 2, 21600, Point("population.living", 4), Point("resources.withdrawn", 0), Point("food.consumed", 1)),
            Metric(History, 3, 43200, Point("population.living", 5), Point("resources.withdrawn", 0), Point("food.consumed", 2)),
            Metric(History, 4, 64800, Point("population.living", 6), Point("resources.withdrawn", 0), Point("food.consumed", 3)),
            Metric(History, 5, 86400, Point("population.living", 7), Point("resources.withdrawn", 0), Point("food.consumed", 4))
        ]);

        public void Dispose()
        {
            var full = Path.GetFullPath(DirectoryPath);
            Check(full.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase));
            if (Directory.Exists(full)) Directory.Delete(full, recursive: true);
        }
    }

    private sealed class FakeApi : IHistorianApi
    {
        public string CredentialStatus { get; set; } = "ready";
        public int Calls;
        public int FailuresRemaining;
        public bool Block;
        public double? FailStart;
        public System.Collections.Concurrent.ConcurrentQueue<(string Level, double Start, string Input)> Requests { get; } = new();
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task<HistorianResult> GenerateAsync(HistorianLevel level, string language, string input, CancellationToken token)
        {
            var firstLine = input.Split('\n')[0];
            using var data = JsonDocument.Parse(firstLine);
            var start = data.RootElement.GetProperty("period").GetProperty("start").GetDouble();
            Requests.Enqueue((level.Id, start, input));
            Interlocked.Increment(ref Calls);
            if (FailStart == start) throw new HistorianApiException("Fake period failure.");
            if (Block) await Release.Task.WaitAsync(token);
            if (FailuresRemaining-- > 0) throw new HistorianApiException("Fake API unavailable.");
            return new(Narrative, 120, 30, "fake-model");
        }
    }

    private sealed class FakeHttpHandler : HttpMessageHandler
    {
        public JsonElement Body { get; private set; }
        public bool Fail { get; set; }
        public bool Truncate { get; set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Check(request.RequestUri?.AbsoluteUri == "https://api.openai.com/v1/responses");
            Body = JsonSerializer.Deserialize<JsonElement>(await request.Content!.ReadAsStringAsync(cancellationToken));
            if (Truncate) return new(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    status = "incomplete",
                    incomplete_details = new { reason = "max_output_tokens" },
                    usage = new { input_tokens = 120, output_tokens = Body.GetProperty("max_output_tokens").GetInt32() }
                }))
            };
            if (Fail) return new(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("{\"error\":{\"message\":\"sensitive-server-body\"}}")
            };
            var content = new
            {
                status = "completed", model = "fake-model", usage = new { input_tokens = 120, output_tokens = 30 },
                output = new[] { new { type = "message", content = new[] { new { type = "output_text",
                    text = JsonSerializer.Serialize(Narrative, HistorianJson.Options) } } } }
            };
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(content), Encoding.UTF8, "application/json")
            };
        }
    }
}
