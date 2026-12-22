using System.Text;

internal static class ReviewStatistics
{
    internal static void Write(StringBuilder b, HistorianEvidence e, HistorianEvidence? previous, bool detailed,
        (double From, double To)? comparisonInterval = null)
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
        var lifecycle = (e.LifecycleCounts ?? []).ToDictionary(row => (row.Species, row.Type, row.Cause), row => row.Count);
        var priorLifecycle = (previous?.LifecycleCounts ?? []).ToDictionary(row => (row.Species, row.Type, row.Cause), row => row.Count);
        b.AppendLine("|Art|Händelse|Dödsorsak|Antal|Jämförelse|")
            .AppendLine("|---|---|---|---|---|");
        foreach (var key in lifecycle.Keys.Union(priorLifecycle.Keys).OrderBy(key => key.Species, StringComparer.Ordinal)
            .ThenBy(key => key.Type, StringComparer.Ordinal).ThenBy(key => key.Cause, StringComparer.Ordinal))
            b.AppendLine($"|{key.Species}|{key.Type}|{key.Cause}|{lifecycle.GetValueOrDefault(key)}|{D(previous is null ? null : priorLifecycle.GetValueOrDefault(key))}|");
        b.AppendLine();
        WriteSpawnCohorts(b, e.SpawnCohorts ?? [], previous?.SpawnCohorts ?? []);
        WriteDeathCohorts(b, e.IndividualDeathAggregates ?? [], previous?.IndividualDeathAggregates ?? []);
        WriteIntentionDurations(b, e.Statistics, previous?.Statistics);

        b.AppendLine("### Journalens mätserier").AppendLine()
            .AppendLine("Räknare visar förändring (Δ) mellan angivna gränser, inklusive eventuellt slutprov. Baslinjen kan ligga före urvalet. Sekundräknare summerar simulerad tid över individer. Övriga värden är stickprov med aritmetiskt medel. Beteendeantal mäter inte varaktighet.")
            .AppendLine("Dimensionerna kan överlappa totaler. Lägg inte ihop dem. Fas avser när värdet registrerades.").AppendLine();
        if (previous != null)
        {
            var selection = comparisonInterval is { } bounds ? $" [{bounds.From:R}, {bounds.To:R}) s" : "";
            b.AppendLine($"Jämförelseperiod{selection} har prov {previous.Sampling.FirstSampleSeconds}–{previous.Sampling.LastSampleSeconds} s. Ta hänsyn till periodlängd, mätluckor och versionsbyten när samma mått (Δ eller medel) jämförs.").AppendLine();
        }
        var prior = previous?.Statistics.ToDictionary(Key);
        var series = detailed ? e.Statistics.Concat(e.DaylightStatistics ?? []) : e.Statistics;
        if (!detailed) b.AppendLine("Extra fasindelade stickprov finns i detaljerad export.").AppendLine();
        var omitted = 0;
        foreach (var counters in new[] { true, false })
        {
            b.AppendLine(counters
                ? "|Räknare|Dimensioner|Uppmätt intervall (s)|Δ|Jämförelse|Saknade prov|Nollställningar|"
                : "|Stickprov|Dimensioner|Min–max|Medel|Jämförelse|Saknade prov|Sista|");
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
    }

    private static void WriteSpawnCohorts(StringBuilder b, HistorianSpawnCohort[] cohorts, HistorianSpawnCohort[] previous)
    {
        if (cohorts.Length == 0 && previous.Length == 0) return;
        b.AppendLine("### Individer tillförda via spawner under respektive period").AppendLine()
            .AppendLine("Endast matchade dödsfall före respektive slutgräns ingår i åldersvärdena. Individer utan registrerad död kan fortfarande leva vid slutgränsen. Jämförelsevärden står inom parentes.").AppendLine()
            .AppendLine("|Art|Tillförda|Döda inom perioden|Döda med uppmätt ålder|Ålder vid död i s min/medel/max|")
            .AppendLine("|---|---|---|---|---|");
        var current = cohorts.ToDictionary(row => row.Species);
        var prior = previous.ToDictionary(row => row.Species);
        foreach (var species in current.Keys.Union(prior.Keys).Order(StringComparer.Ordinal))
        {
            var a = current.GetValueOrDefault(species);
            var p = prior.GetValueOrDefault(species);
            b.AppendLine($"|{species}|{D(a?.RecordedSpawns)} ({D(p?.RecordedSpawns)})|{D(a?.DeathsWithinPeriod)} ({D(p?.DeathsWithinPeriod)})|{D(a?.DeathsWithAge)} ({D(p?.DeathsWithAge)})|{Age(a)} ({Age(p)})|");
        }
        b.AppendLine();

        static string Age(HistorianSpawnCohort? row) => $"{D(row?.MinimumAgeAtDeathSeconds)}/{D(row?.AverageAgeAtDeathSeconds)}/{D(row?.MaximumAgeAtDeathSeconds)}";
    }

    private static void WriteDeathCohorts(StringBuilder b, HistorianDeathAggregate[] cohorts, HistorianDeathAggregate[] previous)
    {
        if (cohorts.Length == 0 && previous.Length == 0) return;
        b.AppendLine("### Grupper av avlidna per art och dödsorsak").AppendLine()
            .AppendLine("Dödsfall räknas inom respektive urval. Livstidsexponeringen kan börja före urvalets början. Avstånd avser tillgängliga mätvärden vid döden.").AppendLine()
            .AppendLine("|Art|Dödsorsak|Antal (jämförelse)|Ålder i s min/medel/max (jämförelsens medel)|Hela/delvis uppmätta liv|Avsikter vid döden|")
            .AppendLine("|---|---|---|---|---|---|");
        var prior = previous.ToDictionary(item => (item.Species, item.Cause));
        var current = cohorts.ToDictionary(item => (item.Species, item.Cause));
        foreach (var key in current.Keys.Union(prior.Keys).OrderBy(key => key.Species, StringComparer.Ordinal).ThenBy(key => key.Cause, StringComparer.Ordinal))
        {
            var row = current.GetValueOrDefault(key);
            var old = prior.GetValueOrDefault(key);
            var ages = $"{D(row?.MinimumAgeSeconds)}/{D(row?.AverageAgeSeconds)}/{D(row?.MaximumAgeSeconds)}";
            var coverage = row is null ? "—" : $"{row.FullLifetimeRecords}/{row.PartialLifetimeRecords}";
            var intentions = row?.IntentionsAtDeath?.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => $"{entry.Key} {entry.Value}");
            b.AppendLine($"|{key.Species}|{key.Cause}|{D(row?.Count)} ({D(old?.Count)})|{ages} ({D(old?.AverageAgeSeconds)})|{coverage}|{(intentions is null ? "—" : string.Join(", ", intentions))}|");
        }
        b.AppendLine().AppendLine("|Art och dödsorsak|Uppmätt livstid (s)|Flykt (s)|Kritisk mättnad (s)|Kritisk vätskenivå (s)|Avstånd vid döden i m (medel, n)|")
            .AppendLine("|---|---|---|---|---|---|");
        foreach (var row in cohorts)
        {
            var old = prior.GetValueOrDefault((row.Species, row.Cause));
            var distances = row.RecordedDistances?.Select(distance =>
                $"{DistanceLabel(distance.Category)} {D(distance.AverageMeters)} (n={distance.Count})");
            b.AppendLine($"|{row.Species} · {row.Cause}|{Pair(row.RecordedLifetimeObservedSeconds, old?.RecordedLifetimeObservedSeconds)}|{Pair(row.RecordedLifetimeFleeingSeconds, old?.RecordedLifetimeFleeingSeconds)}|{Pair(row.RecordedLifetimeCriticalSatietySeconds, old?.RecordedLifetimeCriticalSatietySeconds)}|{Pair(row.RecordedLifetimeCriticalHydrationSeconds, old?.RecordedLifetimeCriticalHydrationSeconds)}|{(distances is null ? "—" : string.Join(", ", distances))}|");
        }
        b.AppendLine().AppendLine("Jämförelsens livstidsexponering visas inom parentes där mätningar finns.").AppendLine();

        static string Pair(double? value, double? previous) => previous is null ? D(value) : $"{D(value)} ({D(previous)})";
        static string DistanceLabel(string category) => category switch
        {
            "threatDistance" => "upptäckt hot",
            "foodDistance" => "upptäckt föda",
            "waterDistance" => "upptäckt vatten",
            "rememberedFoodDistance" => "ihågkommen föda",
            "rememberedWaterDistance" => "ihågkommet vatten",
            _ => category
        };
    }

    private static void WriteIntentionDurations(StringBuilder b, HistorianMetricSummary[] statistics, HistorianMetricSummary[]? previous)
    {
        var data = Series(statistics).ToArray();
        if (data.Length == 0) return;
        var prior = Series(previous ?? []).ToDictionary(row => (row.Dimensions["species"], row.Dimensions["intention"]));
        b.AppendLine("### Avsikternas varaktighet per art").AppendLine()
            .AppendLine("Simulerade individsekunder mellan angivna prov. De fem längsta avsikterna och flykt visas per art och mätintervall.").AppendLine();
        if (previous is not null && prior.Count == 0)
            b.AppendLine("Jämförelseperioden saknar mätningar av avsikternas varaktighet för populationen.").AppendLine();
        foreach (var group in data.GroupBy(row => (Species: row.Dimensions["species"], row.ObservedFromSeconds, row.ObservedToSeconds)))
        {
            var values = group.OrderByDescending(row => row.Delta).ThenBy(row => row.Dimensions["intention"], StringComparer.Ordinal).ToArray();
            var leading = values.Take(5).Concat(values.Skip(5).Where(row => row.Dimensions["intention"] == "Flee"));
            b.AppendLine($"- {group.Key.Species} · {group.Key.ObservedFromSeconds:R}–{group.Key.ObservedToSeconds:R} s · {string.Join(", ", leading.Select(Label))}");

            string Label(HistorianMetricSummary row)
            {
                var name = row.Dimensions["intention"];
                var old = prior.GetValueOrDefault((group.Key.Species, name));
                return old is null ? $"{name} {N(row.Delta)}" : $"{name} {N(row.Delta)} (jämförelse {N(old.Delta)})";
            }
        }
        b.AppendLine();

        static IEnumerable<HistorianMetricSummary> Series(HistorianMetricSummary[] rows) =>
            rows.Where(row => row.Metric == "animal.intention_seconds" && row.Delta is not null &&
                row.Dimensions.Count == 2 && row.Dimensions.ContainsKey("species") && row.Dimensions.ContainsKey("intention"));
    }

    private static string N(decimal? value) => value?.ToString("0.###") ?? "—";
    private static string D(double? value) => value?.ToString("0.#") ?? "—";
}
