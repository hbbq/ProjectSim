using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

internal static class ReviewReportsTests
{
    public static async Task GapsAndRevisions()
    {
        var directory = Directory.CreateTempSubdirectory("ProjectSim-review-");
        try
        {
            var worldId = Guid.NewGuid();
            var history = TimelineHistory.Create(Path.Combine(directory.FullName, "history"), worldId);
            var world = new HistorianWorld(worldId, history.TimelineId, "Testvärld", DateTimeOffset.UtcNow, 24);
            var archive = new HistorianArchive(Path.Combine(directory.FullName, "chronicle",
                worldId.ToString("N"), history.TimelineId.ToString("N")), world);
            archive.Initialize(CancellationToken.None);
            var daily = Report("daily", 24, 0, "Ursprunglig dygnsrapport");
            var child = Report("period", 6, 0, "Överlappande period");
            archive.Write(child);
            archive.Write(daily with
            {
                Sources = [new(child.Id, child.Level, child.Start, child.End)],
                Coverage = [new(null, 12, 18, "history_unavailable")]
            });
            archive.Write(daily with { Revision = 2, Narrative = daily.Narrative with { Title = "Reviderad dygnsrapport" } });
            archive.Write(Report("period", 6, 5, "Period efter luckan"));
            archive.Write(Report("daily", 24, 2, "Utanför slutgränsen"));

            var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Enabled"] = "false"
            }).Build();
            using var worker = new HistorianWorker(world, history, directory.FullName,
                () => new HistorianBoundary(72, DateTimeOffset.UtcNow), config, new DisabledApi(),
                NullLogger<HistorianWorker>.Instance);
            await worker.StartAsync(CancellationToken.None);
            try
            {
                using var ready = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                while (worker.ReviewArchive() is null)
                    await Task.Delay(20, ready.Token);

                var review = Render(review: true);
                Check(review.Contains("Reviderad dygnsrapport"), "The review should use the current revision.");
                Check(!review.Contains("Överlappande period"), "A daily report should suppress overlapping period reports.");
                Check(review.Contains("Period efter luckan"), "The review should use periods where a longer report is unavailable.");
                Check(review.Contains("Lucka [24, 30) s") && review.Contains("Lucka [36, 48) s"), "The review should name each archive gap.");
                Check(!review.Contains("Utanför slutgränsen"), "A report beginning at the exclusive end should be excluded.");

                var pinned = Render(review: false, id: daily.Id, revision: 1);
                Check(pinned.Contains("Ursprunglig dygnsrapport") && !pinned.Contains("Reviderad dygnsrapport"),
                    "An explicitly selected revision should retain its original narrative.");
                Check(pinned.Contains("Journalhistorik saknas") && pinned.Contains($"{child.Id}?revision=1"),
                    "The original revision should disclose its historical gap and exact source revision.");
                Check(Render(review: false, id: daily.Id).Contains("Reviderad dygnsrapport"),
                    "Selecting an ID alone should use its latest published revision.");
                try
                {
                    Render(review: false, id: daily.Id, revision: 3);
                    throw new InvalidOperationException("The export accepted an unpublished revision.");
                }
                catch (ArgumentException) { }
            }
            finally
            {
                await worker.StopAsync(CancellationToken.None);
            }

            HistorianReport Report(string level, double interval, long index, string title)
            {
                var period = HistorianPeriod.At(worldId, history.TimelineId, level, interval, index);
                return new(period.Id, worldId, history.TimelineId, level, period.Start, period.End, null, null,
                    DateTimeOffset.UtcNow, "test-model", "Swedish", null, 1024, "", true, true, [], null, null,
                    new(title, "Sammanfattning", [], [], [], [], [], []),
                    HistorianFacts.Build(history, period.Start, period.End, true, true), [], []);
            }

            string Render(bool review, string? id = null, int? revision = null)
            {
                var markdown = new StringBuilder();
                ReviewReports.Write(markdown, worker, 0, 48, review, false, null, id, revision);
                return markdown.ToString();
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private sealed class DisabledApi : IHistorianApi
    {
        public string CredentialStatus => "disabled";

        public Task<HistorianResult> GenerateAsync(HistorianLevel level, string language, string input, CancellationToken token) =>
            throw new InvalidOperationException("A read-only export must not generate reports.");
    }
}
