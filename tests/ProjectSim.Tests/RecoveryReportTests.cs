using System.Text;

internal static class RecoveryReportTests
{
    public static async Task BoundariesAndEvidence()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var journal = TimelineHistory.Create(directory.FullName, Guid.NewGuid());
            const int upgrade = 150;
            HistoryRecord Spawn(long seq, int time, int id) => journal.Record(seq, time, time, "lifecycle", "ArtificialSpawn",
                new { id, species = "Species B" });
            HistoryRecord Death(long seq, int time, int id, double age) => journal.Record(seq, time, time, "lifecycle", "Death",
                new { id, species = "Species B", death = new { cause = "Predation", ageSeconds = age } });
            HistoryRecord Metric(long seq, int time, int attempts, int production) => journal.Record(seq, time, time,
                "metric", "WorldMetrics", new[]
                {
                    new { metric = "burrow.attempts", value = attempts, dimensions = new Dictionary<string, string>() },
                    new { metric = "agriculture.food_produced", value = production, dimensions = new Dictionary<string, string>() }
                });
            await journal.AppendAsync([
                Spawn(1, 140, 1),
                journal.Record(2, upgrade, upgrade, "event", "EcologicalRecoveryConfigured", new
                {
                    species = new[] { new { name = "Species C", compatibleFoodTypes = new[] { "Meat" } } },
                    agriculture = new { crop = new { foodYield = 48 } },
                    previous = new { agriculture = new { crop = new { foodYield = 12 } } },
                    largeUnrelatedField = new string('x', 5000)
                }),
                Metric(3, upgrade, 0, 0),
                Spawn(4, 151, 2),
                Death(5, 152, 1, 12),
                Death(6, 153, 2, 2),
                Spawn(7, 154, 3),
                Metric(8, 160, 4, 48),
                Death(9, 160, 3, 6)
            ]);

            ExportQuery q = new("recovery", null, null, null, null, null, null, null);
            Check(MarkdownExport.RecoveryInterval(journal, q, 160, 10) == (150, 160, 290, 10));
            Check(MarkdownExport.RecoveryInterval(journal, q, 360, 10) == (150, 290, 290, 10));
            var evidence = HistorianFacts.Build(journal, 150, 160, true, true);
            Check(evidence.Statistics.Single(row => row.Metric == "burrow.attempts").Delta == 4);
            Check(evidence.Statistics.Single(row => row.Metric == "agriculture.food_produced").Delta == 48);
            Check(evidence.LifecycleCounts!.Single(row => row.Type == "Death").Count == 2);
            Check(evidence.SpawnCohorts!.Single() is
                { RecordedSpawns: 2, DeathsWithinPeriod: 1, DeathsWithAge: 1, AverageAgeAtDeathSeconds: 2 });
            var settings = evidence.DefinitionChanges!.Single().Payload;
            Check(settings.GetProperty("species")[0].GetProperty("compatibleFoodTypes")[0].GetString() == "Meat");
            Check(settings.GetProperty("previous").GetProperty("agriculture").GetProperty("crop").GetProperty("foodYield").GetInt32() == 12);
            Check(!settings.TryGetProperty("largeUnrelatedField", out _));
            var comparison = HistorianFacts.Build(journal, 10, 150, true, true);
            Check(comparison.DefinitionChanges!.Length == 0);
            Check(comparison.SpawnCohorts!.Single() is { RecordedSpawns: 1, DeathsWithinPeriod: 0 });
            var output = new StringBuilder();
            ReviewStatistics.Write(output, evidence, comparison, false, (10, 150));
            ReviewFacts.Write(output, evidence, journal, default, 150, 160, true, false, false);
            Check(output.ToString().Contains("48") && output.ToString().Contains("kött"));
        }
        finally { directory.Delete(true); }

        static void Check(bool success)
        {
            if (!success) throw new Exception("Recovery report check failed.");
        }
    }
}
