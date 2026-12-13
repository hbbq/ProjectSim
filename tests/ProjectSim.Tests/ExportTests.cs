internal static class ExportTests
{
    public static async Task Boundaries()
    {
        ExportQuery defaults = new(null, null, null, null, null, null, null, null);
        Check(MarkdownExport.Interval(defaults, true, 95, 10) == (25, 95));
        Check(MarkdownExport.Interval(defaults with { Range = "30" }, true, 95, 10) == (0, 95));
        Check(MarkdownExport.Interval(defaults with { Range = "custom", From = 2, To = 5 }, true, 95, 10) == (2, 5));
        Check(MarkdownExport.Interval(defaults with { From = 100.25, To = 604900.25 }, true, 610000, 86400) == (100.25, 604900.25));
        Check(MarkdownExport.ComparisonInterval(defaults, 24.5, 37.75) == (11.25, 24.5));
        Check(MarkdownExport.ComparisonInterval(defaults with { CompareFrom = 2, CompareTo = 12.5 }, 24.5, 37.75) == (2, 12.5));
        try
        {
            MarkdownExport.Interval(defaults with { Range = "custom", From = double.NaN }, true, 95, 10);
            throw new Exception("Invalid interval accepted.");
        }
        catch (ArgumentException) { }
        try
        {
            MarkdownExport.ComparisonInterval(defaults with { CompareFrom = 2, CompareTo = 25 }, 24.5, 37.75);
            throw new Exception("Overlapping historical comparison accepted.");
        }
        catch (ArgumentException) { }
        Check(MarkdownExport.Redact("sk-proj-0123456789 Bearer abc api_key=foo") == "[maskerat] [maskerat] [maskerat]");

        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var journal = TimelineHistory.Create(directory.FullName, Guid.NewGuid());
            HistoryRecord Birth(int sequence) => journal.Record(sequence, sequence, sequence,
                "lifecycle", "Birth", new { id = sequence, species = "Human" });
            var first = Birth(1);
            var second = Birth(2);
            await journal.AppendAsync([first]);
            var captured = journal.CaptureForAggregation([first, second]);
            await journal.AppendAsync([second, Birth(3)]);
            var facts = HistorianFacts.Build(captured, 0, 4, true, true);
            var b = new System.Text.StringBuilder();
            var snapshot = System.Text.Json.JsonSerializer.SerializeToElement(new
            {
                simulatedSeconds = 4,
                biographies = new[] {
                    new { id = 42, isAlive = true, displayName = "Freja",
                        lifetime = new { observedSeconds = 4, hungrySeconds = 3, fullLifetime = false } }
                }
            });
            ReviewFacts.Write(b, facts, captured, snapshot, 0, 4, false, true, false);
            Check(b.ToString().Contains("Freja (#42)") && b.ToString().Contains("75 %") && b.ToString().Contains("del av livet"));
            Check(facts.LifecycleCounts!.Single().Count == 2 && facts.Limitations.Length > 0);
            Check(captured.LatestAtOrBefore("lifecycle", 4)?.Sequence == 2);
            var page = captured.Query(null, 0, 4, null, 2);
            Check(captured.Query(null, 0, 4, page.NextCursor, 2).Records.Count == 0);
            Check(HistorianFacts.Build(captured, 1, 2, false, true).LifecycleCounts!.Single().Count == 1);
            await VerifySurvivalReview();
        }
        finally { directory.Delete(true); }

        static void Check(bool condition)
        {
            if (!condition) throw new Exception("Markdown export check failed.");
        }

        async Task VerifySurvivalReview()
        {
            var journal = TimelineHistory.Create(directory.FullName, Guid.NewGuid());
            HistoryRecord Metric(long sequence, int time, int flee, int recoveries) => journal.Record(sequence, time, time,
                "metric", "WorldMetrics", new[]
                {
                    new { metric = "animal.intention_seconds", dimensions = new Dictionary<string, string>
                        { ["species"] = "Human", ["intention"] = "Flee" }, value = flee },
                    new { metric = "dropped_resources.recovered", dimensions = new Dictionary<string, string>
                        { ["resourceType"] = "StoneAxe" }, value = recoveries }
                });
            HistoryRecord Death(long sequence, int time, double? threatDistance, double fleeing) => journal.Record(sequence, time, time,
                "lifecycle", "Death", new
                {
                    id = sequence,
                    species = "Human",
                    death = new { cause = "Dehydration", ageSeconds = 50, intention = "Flee", threatDistance },
                    lifetime = new
                    {
                        fullLifetime = true,
                        observedSeconds = 50,
                        criticalHydrationSeconds = 2,
                        intentionSeconds = new Dictionary<string, double> { ["Flee"] = fleeing }
                    }
                });
            var settings = new { cropGrowthSeconds = 172800 };
            await journal.AppendAsync([
                journal.Record(1, 9, 9, "event", "SurvivalConfigurationChanged", settings),
                Metric(2, 10, 0, 1),
                Death(3, 11, 2.5, 15),
                Death(4, 12, null, 0),
                Metric(5, 13, 30, 2),
                Death(6, 15, 5, 25),
                Metric(7, 15, 50, 3),
                journal.Record(8, 15, 15, "event", "SurvivalConfigurationChanged", new { cropGrowthSeconds = 345600 }),
                Metric(9, 16, 55, 4)
            ]);
            var review = HistorianFacts.Build(journal, 10, 15, true, true);
            Check(review.DefinitionChanges!.Single().Payload.GetProperty("cropGrowthSeconds").GetInt32() == 172800);
            Check(review.Statistics.Single(row => row.Metric == "animal.intention_seconds").Delta == 50);
            Check(review.Statistics.Single(row => row.Metric == "dropped_resources.recovered").Delta == 2);
            var deaths = review.IndividualDeathAggregates!.Single();
            Check(deaths.Count == 2 && deaths.RecordedLifetimeFleeingSeconds == 15 && deaths.RecordedLifetimeCriticalHydrationSeconds == 4);
            Check(deaths.IntentionsAtDeath!["Flee"] == 2);
            Check(deaths.RecordedDistances!.Single() is { Category: "threatDistance", Count: 1, AverageMeters: 2.5 });
            var markdown = new System.Text.StringBuilder();
            ReviewStatistics.Write(markdown, review, null, false);
            ReviewFacts.Write(markdown, review, journal, default, 10, 15, true, false, false);
            Check(markdown.ToString().Contains("Flee 50") && markdown.ToString().Contains("172800") &&
                markdown.ToString().Contains("Avsikternas varaktighet per art") &&
                markdown.ToString().Contains("Grupper av avlidna per art och dödsorsak"));
        }
    }
}
