internal static class ExportTests
{
    public static async Task Boundaries()
    {
        ExportQuery defaults = new(null, null, null, null, null, null, null, null);
        Check(MarkdownExport.Interval(defaults, true, 95, 10) == (25, 95));
        Check(MarkdownExport.Interval(defaults with { Range = "30" }, true, 95, 10) == (0, 95));
        Check(MarkdownExport.Interval(defaults with { Range = "custom", From = 2, To = 5 }, true, 95, 10) == (2, 5));
        try
        {
            MarkdownExport.Interval(defaults with { Range = "custom", From = double.NaN }, true, 95, 10);
            throw new Exception("Invalid interval accepted.");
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
        }
        finally { directory.Delete(true); }

        static void Check(bool condition)
        {
            if (!condition) throw new Exception("Markdown export check failed.");
        }
    }
}
