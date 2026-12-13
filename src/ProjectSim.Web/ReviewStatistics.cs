using System.Text;

internal static class ReviewStatistics
{
    internal static void Write(StringBuilder b, HistorianEvidence e, HistorianEvidence? previous, bool detailed)
    {
        var s = e.Sampling;
        b.AppendLine("## Uppmätt utveckling").AppendLine()
            .AppendLine($"Journal · {s.MetricSamples} mätpunkter från {s.FirstSampleSeconds} till {s.LastSampleSeconds} s, största mellanrum {s.MaximumGapSeconds} s. Händelser: {s.EventCount}.")
            .AppendLine($"Observerad UTC-täckning {e.AtUtcStart:O} – {e.AtUtcEnd:O}. Saknade värden visas med —.").AppendLine();
        if (e.PopulationBalances is { Length: > 0 })
        {
            b.AppendLine("### Population mellan mätpunkter").AppendLine()
                .AppendLine("|Art|Sekunder|Första → sista|Födda|Spawn|Döda|Största omsättning mellan prov (s)|")
                .AppendLine("|---|---|---|---|---|---|---|");
            foreach (var p in e.PopulationBalances)
                b.AppendLine($"|{p.Species}|{p.FromSeconds}–{p.ToSeconds}|{N(p.InitialPopulation)} → {N(p.FinalPopulation)}|{N(p.NaturalBirths)}|{N(p.ArtificialSpawns)}|{N(p.Deaths)}|{N(p.LargestTurnover)} ({p.TurnoverFromSeconds}–{p.TurnoverToSeconds})|");
            b.AppendLine();
        }
        b.AppendLine("### Livshändelser i journalen").AppendLine()
            .AppendLine("Registrerade händelser inom urvalet. Individjournalen kan ha börjat senare än populationsmätningarna.").AppendLine();
        foreach (var group in (e.LifecycleCounts ?? []).GroupBy(x => x.Species))
            b.AppendLine($"- {group.Key} · {string.Join(", ", group.Select(x => $"{x.Type} {x.Cause} {x.Count}"))}");
        foreach (var d in e.IndividualDeathAggregates ?? [])
            b.AppendLine($"- {d.Species} · {d.Cause} · ålder i s min/medel/max {d.MinimumAgeSeconds:0.#}/{d.AverageAgeSeconds:0.#}/{d.MaximumAgeSeconds:0.#} · hela/delvis uppmätta liv {d.FullLifetimeRecords}/{d.PartialLifetimeRecords}");
        b.AppendLine().AppendLine("### Journalens mätserier").AppendLine()
            .AppendLine("Räknare visar förändring (Δ) mellan angivna gränser, inklusive eventuellt slutprov. Baslinjen kan ligga före urvalet. Sekundräknare summerar simulerad tid över individer. Övriga värden är stickprov med aritmetiskt medel. Beteendeantal mäter inte varaktighet.")
            .AppendLine("Dimensionerna kan överlappa totaler. Lägg inte ihop dem. Fas avser när värdet registrerades.").AppendLine();
        if (previous != null)
            b.AppendLine($"Föregående lika långa period har prov {previous.Sampling.FirstSampleSeconds}–{previous.Sampling.LastSampleSeconds} s. Jämför samma mått (Δ eller medel) med hänsyn till mätluckor och versionsbyten.").AppendLine();
        var prior = previous?.Statistics.ToDictionary(Key);
        var series = detailed ? e.Statistics.Concat(e.DaylightStatistics ?? []) : e.Statistics;
        if (!detailed) b.AppendLine("Extra fasindelade stickprov finns i detaljerad export.").AppendLine();
        var omitted = 0;
        foreach (var counters in new[] { true, false })
        {
            b.AppendLine(counters
                ? "|Räknare|Dimensioner|Uppmätt intervall (s)|Δ|Föreg.|Saknade prov|Nollställningar|"
                : "|Stickprov|Dimensioner|Min–max|Medel|Föreg.|Saknade prov|Sista|");
            b.AppendLine("|---|---|---|---|---|---|---|");
            foreach (var m in series.Where(m => (m.Kind == "counter") == counters))
            {
                var old = prior?.GetValueOrDefault(Key(m));
                var comparison = counters ? old?.Delta : old?.Average;
                if (!detailed && (comparison is null or 0) && m.CounterResets == 0 &&
                    (counters ? m.Delta == 0 : m.Maximum == 0) && m.Dimensions.Count > 0)
                {
                    omitted++;
                    continue;
                }
                var dims = string.Join(", ", m.Dimensions.Select(d => $"{d.Key}={d.Value}"));
                var values = counters ? $"{m.ObservedFromSeconds}–{m.ObservedToSeconds}|{N(m.Delta)}" :
                    $"{N(m.Minimum)}–{N(m.Maximum)}|{N(m.Average)}";
                b.AppendLine($"|{m.Metric}|{dims}|{values}|{N(comparison)}|{m.MissingSamples}|{(counters ? m.CounterResets.ToString() : N(m.Final))}|");
            }
            b.AppendLine();
        }
        if (omitted > 0) b.AppendLine($"Standard utelämnar {omitted} delserier med nollförändring eller enbart nollvärden.").AppendLine();
        foreach (var limitation in e.Limitations) b.AppendLine($"- {limitation}");
        b.AppendLine();

        static string Key(HistorianMetricSummary m) => m.Metric + System.Text.Json.JsonSerializer.Serialize(m.Dimensions);
        static string N(decimal? value) => value?.ToString("0.###") ?? "—";
    }
}
