using System.Globalization;
using System.Text;

internal static class ReviewReports
{
    private static readonly string[] Levels = ["monthly", "weekly", "daily", "period"];

    public static void Write(StringBuilder b, HistorianWorker worker, double from, double to, bool review,
        bool detailed, string? level, string? id, int? revision)
    {
        ArgumentNullException.ThrowIfNull(b);
        ArgumentNullException.ThrowIfNull(worker);
        if (!double.IsFinite(from) || !double.IsFinite(to) || from < 0 || from >= to)
            throw new ArgumentException("Välj ett positivt och ändligt intervall för krönikan.");
        if (level is not null && !Levels.Contains(level))
            throw new ArgumentException("Välj rapportnivån period, dygn, vecka eller månad.", nameof(level));
        if (id is not null && (id.Length != 64 || id.Any(character =>
            character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))))
            throw new ArgumentException("Välj ett giltigt rapport-ID.", nameof(id));
        if (revision is < 1 || (revision is not null && id is null))
            throw new ArgumentException("Ange ett rapport-ID för att välja en positiv revision.", nameof(revision));

        var archive = worker.ReviewArchive();
        var index = archive?.Reports;
        b.AppendLine("## Krönika · AI-genererade rapporter").AppendLine()
            .AppendLine("Rapporternas tolkningar och hypoteser är inte verifierade slutsatser. Även uppgifter märkta som fakta i berättelsen behöver kontrolleras mot journalen.").AppendLine();
        if (id is not null)
        {
            if (index is null || !index.TryGetValue(id, out var selected) || revision > selected.Revision ||
                (level is not null && level != selected.Level))
                throw new ArgumentException("Den valda rapporten eller revisionen är inte tillgänglig.", nameof(id));

            WriteReport(b, worker.ReadReviewReport(selected, revision ?? selected.Revision), detailed, includeEvidence: !review);
            return;
        }


        if (index is null)
        {
            b.AppendLine("Krönikans arkiv är inte tillgängligt.").AppendLine();
            return;
        }

        var eligible = index.Values.Where(report => (level is null || level == report.Level) &&
            (review ? !Before(report.Start, from) && !Before(to, report.End) :
                Before(report.Start, to) && Before(from, report.End)))
            .OrderBy(report => report.Start).ThenByDescending(report => report.End)
            .ThenBy(report => report.Id, StringComparer.Ordinal).ToArray();
        var reports = review ? SelectReview(eligible) : eligible;
        if (reports.Length == 0)
            b.AppendLine("Det finns inga arkiverade rapporter för urvalet.").AppendLine();
        if (review)
        {
            WriteGaps(b, reports, from, to);
            b.AppendLine("Endast hela rapporter inom urvalet visas. Underliggande mättabeller utelämnas i översikten. Standard utelämnar underliggande källförteckningar, enskilda mätreferenser och tekniska begränsningslistor.").AppendLine();
        }
        else
        {
            b.AppendLine("Alla överlappande rapporter visas i sin helhet. Luckor per aktiv nivå enligt dagens intervall, inklusive pågående perioder:").AppendLine();
            foreach (var (name, interval) in archive!.Intervals.Where(x => level == null || x.Key == level))
            {
                var cursor = from;
                foreach (var r in reports.Where(r => r.Level == name))
                {
                    if (Before(cursor, r.Start)) b.AppendLine($"- {LevelName(name)} · saknas {Range(cursor, r.Start)}");
                    cursor = Math.Max(cursor, r.End);
                }
                if (Before(cursor, to)) b.AppendLine($"- {LevelName(name)} · saknas {Range(cursor, to)} (periodlängd {interval} s)");
            }
            b.AppendLine();
        }
        foreach (var a in archive!.Attempts.Where(a => (level == null || a.Period.Level == level) &&
            a.Period.Start < to && a.Period.End > from).OrderBy(a => a.Period.Start))
        {
            var status = a.State switch { "failed" => "misslyckad", "no_evidence" => "underlag saknas", _ => a.State };
            b.AppendLine($"- {LevelName(a.Period.Level)} {Range(a.Period.Start, a.Period.End)} · revision {a.Revision} · {status}");
        }
        b.AppendLine();
        foreach (var report in reports)
            WriteReport(b, worker.ReadReviewReport(report, report.Revision), detailed, includeEvidence: !review);
    }

    private static HistorianReportSummary[] SelectReview(HistorianReportSummary[] eligible)
    {
        HistorianReportSummary[] chosen = [];
        foreach (var level in Levels)
        {
            var accepted = new List<HistorianReportSummary>();
            var next = 0;
            foreach (var report in eligible.Where(report => report.Level == level))
            {
                while (next < chosen.Length && !Before(report.Start, chosen[next].End))
                    next++;
                if (next < chosen.Length && Before(chosen[next].Start, report.End))
                    continue;
                if (accepted.Count == 0 || !Before(report.Start, accepted[^1].End))
                    accepted.Add(report);
            }
            chosen = chosen.Concat(accepted).OrderBy(report => report.Start).ToArray();
        }
        return chosen;
    }

    private static void WriteGaps(StringBuilder b, HistorianReportSummary[] reports, double from, double to)
    {
        b.AppendLine("### Rapporttäckning").AppendLine();
        var position = from;
        foreach (var report in reports)
        {
            if (Before(position, report.Start))
                b.AppendLine($"- Lucka {Range(position, report.Start)}. Ingen arkiverad rapport i urvalet.");
            b.AppendLine($"- {Range(report.Start, report.End)} · {LevelName(report.Level)} · {Link(report.Id, report.Revision)}");
            position = report.End;
        }
        if (Before(position, to))
            b.AppendLine($"- Lucka {Range(position, to)}. Ingen arkiverad rapport i urvalet.");
        b.AppendLine();
    }

    private static void WriteReport(StringBuilder b, HistorianReport report, bool detailed, bool includeEvidence)
    {
        var narrative = report.Narrative;
        b.AppendLine($"### {Plain(narrative.Title)}").AppendLine();
        b.AppendLine($"{LevelName(report.Level)} · {Range(report.Start, report.End)} · {Link(report.Id, report.Revision)}").AppendLine();
        b.AppendLine($"Observationer i UTC {Utc(report.AtUtcStart)} till {Utc(report.AtUtcEnd)} · Genererad {Utc(report.GeneratedAtUtc)} · {Plain(report.Model)}").AppendLine();
        b.AppendLine(Plain(narrative.Summary)).AppendLine();

        WriteObservations(b, "Viktiga förändringar", narrative.SignificantDevelopments, detailed);
        WriteObservations(b, "Anmärkningsvärda observationer", narrative.NotableObservations, detailed);
        WriteObservations(b, "Möjliga obalanser", narrative.PossibleImbalances, detailed);
        WriteObservations(b, "Hypoteser", narrative.Hypotheses, detailed);
        WriteList(b, "Frågor att undersöka", narrative.QuestionsWorthInvestigating);
        WriteList(b, "Databegränsningar", narrative.DataLimitations);
        if (!includeEvidence && detailed) WriteList(b, "Mätbegränsningar", report.Evidence.Limitations);

        if ((includeEvidence || detailed) && (report.Sources.Length > 0 || report.Coverage.Length > 0 || report.PreviousReport is not null))
        {
            b.AppendLine("#### Källor och täckning").AppendLine();
            foreach (var source in report.Sources)
                b.AppendLine($"- {LevelName(source.Level)} {Range(source.Start, source.End)} · {Link(source.Id, source.Revision)}");
            if (report.PreviousReport is { } previous)
                b.AppendLine($"- Föregående rapport {Range(previous.Start, previous.End)} · {Link(previous.Id, previous.Revision)}");
            foreach (var coverage in report.Coverage)
            {
                var state = coverage.State switch
                {
                    "history_unavailable" => "Journalhistorik saknas",
                    "reported" => "Täcks av källrapport",
                    _ => Plain(coverage.State)
                };
                b.AppendLine($"- {Range(coverage.Start, coverage.End)} · {state}" +
                    (coverage.Level is null ? "" : $" · {LevelName(coverage.Level)}"));
            }
            b.AppendLine();
        }

        if (detailed && includeEvidence)
        {
            WriteEvidence(b, report.Evidence);
            ReviewStatistics.Write(b, report.Evidence, null, true);
        }
    }

    private static void WriteObservations(StringBuilder b, string heading, HistorianObservation[] items, bool detailed)
    {
        if (items.Length == 0) return;
        b.AppendLine($"#### {heading}").AppendLine();
        foreach (var item in items)
        {
            var classification = item.Classification switch
            {
                "fact" => "Fakta",
                "interpretation" => "Tolkning",
                "speculation" => "Spekulation",
                _ => Plain(item.Classification)
            };
            var significance = item.Significance switch
            {
                "ordinary" => "",
                "notable" => " · Anmärkningsvärd",
                "major" => " · Betydande",
                _ => $" · {Plain(item.Significance)}"
            };
            b.AppendLine($"- **{classification}{significance}** · {Plain(item.Text)}");
            if (detailed)
            {
                WriteReferences("Mätvärden", item.MetricIds);
                WriteReferences("Händelser", item.EventIds);
                WriteReferences("Perioder", item.Periods);
            }
        }
        b.AppendLine();

        void WriteReferences(string label, string[] references)
        {
            if (references.Length > 0)
                b.AppendLine($"  - {label} · {string.Join(", ", references.Select(Plain))}");
        }
    }

    private static void WriteList(StringBuilder b, string heading, IEnumerable<string> items)
    {
        var values = items.Distinct(StringComparer.Ordinal).ToArray();
        if (values.Length == 0) return;
        b.AppendLine($"#### {heading}").AppendLine();
        foreach (var item in values)
            b.AppendLine($"- {Plain(item)}");
        b.AppendLine();
    }

    private static void WriteEvidence(StringBuilder b, HistorianEvidence evidence)
    {
        var sampling = evidence.Sampling;
        b.AppendLine("#### Underlag").AppendLine();
        b.AppendLine(FormattableString.Invariant(
            $"Mätpunkter {sampling.MetricSamples} · Händelser {sampling.EventCount} · Utelämnade händelser {sampling.OmittedEvents}")).AppendLine();
        b.AppendLine($"Första mätpunkten {Number(sampling.FirstSampleSeconds)} · Sista mätpunkten {Number(sampling.LastSampleSeconds)} · Största mätlucka {Number(sampling.MaximumGapSeconds)} (simulerade sekunder)").AppendLine();

        foreach (var item in evidence.Events.Concat(evidence.SelectedIndividuals ?? []).DistinctBy(item => item.Id))
        {
            b.AppendLine($"- {Number<double>(item.SimulatedSeconds)} s · {Plain(item.Type)} · `{Plain(item.Id)}`" +
                (item.Description is null ? "" : $" · {Plain(item.Description)}"));
        }
        b.AppendLine();
    }

    private static string LevelName(string level) => level switch
    {
        "monthly" => "Månad",
        "weekly" => "Vecka",
        "daily" => "Dygn",
        "period" => "Period",
        _ => Plain(level)
    };

    private static bool Before(double left, double right) => left < right && !HistorianPeriod.SameBoundary(left, right);
    private static string Range(double from, double to) => $"[{HistorianJson.Number(from)}, {HistorianJson.Number(to)}) s";
    private static string Utc(DateTimeOffset? time) => time?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? "saknas";
    private static string Number<T>(T? value) where T : struct, IFormattable =>
        value?.ToString(null, CultureInfo.InvariantCulture) ?? "saknas";
    private static string Link(string id, int revision) => FormattableString.Invariant(
        $"`{id}?revision={revision}`");

    private static string Plain(string value)
    {
        value = MarkdownExport.Redact(value);
        var text = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            switch (character)
            {
                case '\r' or '\n':
                    text.Append(' ');
                    break;
                case '&':
                    text.Append("&amp;");
                    break;
                case '<':
                    text.Append("&lt;");
                    break;
                case '>':
                    text.Append("&gt;");
                    break;
                default:
                    if (character is '\\' or '`' or '*' or '[' or ']' or '#' or '!' or '|' or '~')
                        text.Append('\\');
                    text.Append(character);
                    break;
            }
        }
        return text.ToString();
    }
}
