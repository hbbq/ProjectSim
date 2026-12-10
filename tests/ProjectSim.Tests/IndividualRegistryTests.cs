internal static class IndividualRegistryTests
{
    public static async Task JournalIndex()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ProjectSim-registry-" + Guid.NewGuid().ToString("N"));
        try
        {
            var world = Guid.NewGuid();
            var timeline = TimelineHistory.Create(directory, world);
            await timeline.AppendAsync([
                timeline.Record(1, 1, 1, "event", "WorldCreated", new { }),
                Death(timeline, 2, 45, "Species A", "OldAge"),
                Death(timeline, 3, 10, "Species B", "Predation", "Alva")
            ]);
            Check(timeline.RecentEvents(10).Count == 1, "Routine deaths appeared as milestones.");
            Check(timeline.Query("lifecycle", null, null, null, 10).Records.Count == 2, "Lifecycle query lost a record.");
            Check(timeline.SearchDeaths(null, long.MaxValue, 1)[0].Summary.Id == 10, "Death order followed identity order.");
            Check(timeline.SearchDeaths("Species", 3, 1)[0].Summary.Id == 45, "Registry pagination was incorrect.");
            Check(timeline.SearchDeaths("45", long.MaxValue, 1)[0].Summary.Cause == "OldAge", "Stable ID lookup failed.");

            var restored = TimelineHistory.Restore(directory, world, timeline.PublishedCursor);
            var profile = restored.ReadDeath(10) ?? throw new InvalidOperationException("Death was lost on restore.");
            Check(restored.SearchDeaths("Alva", long.MaxValue, 10).Single().Summary.Id == 10, "Persistent human name lookup failed.");
            Check(restored.SearchDeaths("45", long.MaxValue, 1).Single().Summary.DisplayName is null, "An unnamed historic individual acquired a name.");
            Check(profile.GetProperty("displayName").GetString() == "Alva", "Biography lost its human name.");
            Check(profile.GetProperty("lifetime").GetProperty("observedSeconds").GetDouble() == 12, "Lifetime was lost on restore.");
            Check(profile.GetProperty("diagnostics").GetArrayLength() == 1, "Death diagnostics were lost on restore.");

            var fork = TimelineHistory.Restore(directory, world, new(timeline.TimelineId, 2));
            Check(fork.ReadDeath(10) is null && fork.ReadDeath(45) is not null, "Registry included an abandoned death or lost an inherited death.");
            await fork.AppendAsync([Death(fork, 3, 10, "Species C", "Dehydration")]);
            Check(fork.SearchDeaths("10", long.MaxValue, 1)[0].Summary.Cause == "Dehydration", "Registry did not use the active branch.");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static HistoryRecord Death(TimelineHistory timeline, long sequence, int id, string species, string cause, string? displayName = null) =>
        timeline.Record(sequence, sequence, sequence, "lifecycle", "Death", new
        {
            id, displayName, species, death = new { cause, ageSeconds = 12 },
            lifetime = new { observedSeconds = 12 },
            diagnostics = new[] { new { simulatedSeconds = sequence } }
        });

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
