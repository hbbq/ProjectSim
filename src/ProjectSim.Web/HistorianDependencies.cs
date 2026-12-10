internal sealed record HistorianDependencyAssessment(
    HistorianReportSummary[] Sources, HistorianCoverage[] Coverage, HistorianBlocker[] Blockers, bool Affected);

internal sealed class HistorianDependencies(
    HistorianWorld world, HistorianLevel[] levels, IReadOnlyDictionary<string, HistorianReportSummary> reports,
    Func<HistorianPeriod, bool> hasHistory, Func<HistorianPeriod, HistorianBlocker> describeMissing,
    double? firstJournalSeconds)
{
    private readonly Dictionary<string, HistorianDependencyAssessment> assessed = [];

    public HistorianDependencyAssessment Assess(HistorianPeriod period)
    {
        if (assessed.TryGetValue(period.Id, out var cached)) return cached;
        var level = levels.Single(candidate => candidate.Id == period.Level);
        var required = HistorianSources.Plan(period, levels, level, world.DaySeconds, world.WorldId, world.TimelineId);
        var existing = reports.GetValueOrDefault(period.Id);
        var recordedSources = existing?.Sources ?? [];
        var sources = new List<HistorianReportSummary>();
        var coverage = new List<HistorianCoverage>();
        var blockers = new List<HistorianBlocker>();
        var affected = false;

        if (firstJournalSeconds is double first && first > period.Start)
            coverage.Add(new(null, period.Start, Math.Min(first, period.End), "history_unavailable"));

        foreach (var child in required)
        {
            if (!hasHistory(child))
            {
                coverage.Add(new(null, child.Start, child.End, "history_unavailable"));
                continue;
            }

            var source = reports.GetValueOrDefault(child.Id);
            var prior = recordedSources.FirstOrDefault(reference => reference.Id == child.Id);
            if (source is null)
            {
                var blocker = describeMissing(child);
                var childBlockers = Assess(child).Blockers;
                if (childBlockers.Length > 0 && blocker.State != "disabled")
                    blocker = blocker with { State = "dependency_blocked", Blockers = childBlockers };
                blockers.Add(blocker);
                affected = true;
                continue;
            }

            var childAssessment = Assess(child);
            if (childAssessment.Affected)
            {
                var blocker = describeMissing(child);
                blockers.Add(blocker with { State = "needs_regeneration", Blockers = childAssessment.Blockers });
                affected = true;
                continue;
            }

            sources.Add(source);
            coverage.Add(new(child.Level, child.Start, child.End, "reported"));
            coverage.AddRange((source.Coverage ?? []).Concat(childAssessment.Coverage)
                .Where(item => item.State == "history_unavailable" && item.Start < child.End && item.End > child.Start)
                .Select(item => new HistorianCoverage(null, Math.Max(item.Start, Math.Max(child.Start, period.Start)),
                    Math.Min(item.End, Math.Min(child.End, period.End)), item.State)));
            if (prior is null || prior.Revision != source.Revision) affected = true;
        }

        // Reported windows describe direct inputs. Gaps can lie inside those windows
        // when a source itself had unavailable journal coverage.
        var gaps = new List<HistorianCoverage>();
        foreach (var gap in coverage.Where(item => item.State == "history_unavailable").OrderBy(item => item.Start))
        {
            if (gaps.Count > 0 && (gap.Start <= gaps[^1].End || HistorianPeriod.SameBoundary(gap.Start, gaps[^1].End)))
                gaps[^1] = gaps[^1] with { End = Math.Max(gaps[^1].End, gap.End) };
            else gaps.Add(gap);
        }

        var result = new HistorianDependencyAssessment(sources.ToArray(),
            coverage.Where(item => item.State != "history_unavailable").Concat(gaps).OrderBy(item => item.Start).ToArray(),
            blockers.ToArray(), existing is not null && affected);
        assessed.Add(period.Id, result);
        return result;
    }
}
