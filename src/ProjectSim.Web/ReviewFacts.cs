using System.Globalization;
using System.Text;
using System.Text.Json;

internal static class ReviewFacts
{
    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");
    public static void Write(StringBuilder b, HistorianEvidence evidence,
        TimelineHistory history, JsonElement snapshot, double from, double to, bool changes, bool people, bool detailed)
    {
        if (!changes && !people) return;

        var milestones = new List<HistoryRecord>();
        var upgrades = new Queue<(double Time, string Label)>();
        var changeLimit = detailed ? int.MaxValue : 60;
        var changeCount = 0;
        var gaps = 0;
        HistoryCursor? cursor = null;
        while (true)
        {
            var page = history.Query("event", from, to, cursor, 1000);
            foreach (var record in page.Records)
            {
                if (record.SimulatedSeconds >= to) break;
                if (people && MilestoneLabel(record.Type) is not null) milestones.Add(record);
                if (record.Type == "HistoryGap") gaps++;
                if (!changes || ChangeLabel(record) is not { } label) continue;
                changeCount++;
                if (upgrades.Count == changeLimit) upgrades.Dequeue();
                upgrades.Enqueue((record.SimulatedSeconds, label));
            }
            if (page.Records.Count < 1000 || page.Records[^1].SimulatedSeconds >= to) break;
            cursor = page.NextCursor;
        }

        if (changes) WriteChanges(b, evidence, upgrades, changeCount, gaps, from, detailed);
        if (people) WriteIndividuals(b, evidence, snapshot, milestones, from, to, detailed);
    }

    private static void WriteChanges(StringBuilder b, HistorianEvidence evidence, Queue<(double Time, string Label)> upgrades,
        int changeCount, int gaps, double from, bool detailed)
    {
        b.AppendLine("## Uppgraderingar och begränsningar").AppendLine();
        if (evidence.StartApplicationVersion is { } version)
            b.AppendLine($"- Programversion vid periodens början — {version}.");
        if (changeCount == 0)
            b.AppendLine("- Inga uppgraderingar eller konfigurationsändringar registrerades under perioden.");
        foreach (var (time, label) in upgrades)
            b.AppendLine($"- {Seconds(time)} — {label}.");
        if (changeCount > upgrades.Count)
            b.AppendLine($"- {changeCount - upgrades.Count} tidigare ändringsposter har utelämnats.");
        if (gaps > 0)
            b.AppendLine($"- Journalen har {gaps} registrerade luckor.");
        var sampling = evidence.Sampling;
        if (sampling.MetricSamples == 0)
            b.AppendLine("- Det finns inga mätpunkter inom perioden.");
        else
        {
            b.Append($"- {sampling.MetricSamples} mätpunkter");
            if (sampling.MaximumGapSeconds is double gap) b.Append($", med högst {Seconds(gap)} mellan mätpunkter eller periodgränser");
            b.AppendLine(". Saknade mätvärden är okända.");
        }
        if (detailed)
        {
            if (evidence.Statistics.Any(row => row.CounterResets > 0))
                b.AppendLine("- Efter en återställning av en räknare är förändringen en nedre gräns.");
            if (evidence.Statistics.Any(row => row.Kind == "counter" && row.BaselineSeconds is null))
                b.AppendLine("- Vissa räknare saknar ett startvärde. Deras förändring räknas från den första observationen.");
            b.AppendLine("- Stickprovsmedelvärden väger varje mätpunkt lika. Räknarnas förändringar gäller deras observerade intervall.");
            b.AppendLine("- Mätdefinitioner kan ha ändrats vid en uppgradering. Jämför perioder med samma mätdefinitioner.");
        }
        b.AppendLine();
        var definitions = evidence.DefinitionChanges ?? [];
        var recovery = definitions.Where(change => change.Type == "EcologicalRecoveryConfigured").ToArray();
        foreach (var boundary in definitions.Where(change => change.Type == "SurvivalConfigurationChanged" &&
            !recovery.Any(next => next.SimulatedSeconds >= change.SimulatedSeconds && next.SimulatedSeconds <= from)))
            WriteSurvivalSettings(b, boundary, from);
        foreach (var boundary in recovery)
            ReviewState.RecoverySettings(b, boundary.Payload, boundary.SimulatedSeconds, from);
    }

    private static void WriteSurvivalSettings(StringBuilder b, HistorianDefinitionChange change, double from)
    {
        var settings = change.Payload;
        var moment = change.SimulatedSeconds <= from ? "Gällde vid urvalets början" : "Infördes under urvalet";
        b.AppendLine("### Konfiguration för överlevnad och resurser").AppendLine()
            .AppendLine($"{moment} · registrerad vid {Seconds(change.SimulatedSeconds)}.").AppendLine();
        var spawners = Items(settings, "spawners").Select(spawner =>
            $"{String(spawner, "species")} {Number(Double(spawner, "cooldownSeconds"))}/{Number(Double(spawner, "decisionIntervalSeconds"))}/{Number(Double(spawner, "minimumPopulation"))}").ToArray();
        if (spawners.Length > 0)
            b.AppendLine($"- Spawners (väntetid och beslutsintervall i s, därefter minimipopulation) · {string.Join(", ", spawners)}");
        var threats = Items(settings, "threats").Where(threat => Double(threat, "awareness") > 0).Select(threat =>
            $"{String(threat, "species")} {Number(Double(threat, "awareness"))}/{Number(Double(threat, "avoidance"))}/{Number(Double(threat, "escape"))}").ToArray();
        if (threats.Length > 0)
            b.AppendLine($"- Hotavstånd (upptäckt/undvikande/flykt i m) · {string.Join(", ", threats)}");
        if (Double(settings, "cropGrowthSeconds") is double growth)
            b.AppendLine($"- Tid från sådd till mognad · {Seconds(growth)}");
        if (Double(settings, "seedReserveMultiplier") is double reserve)
            b.AppendLine($"- Mål för fröreserv · {Number(reserve)} gånger såddbehovet");
        if (Double(settings, "seedAdmissionLimit") is double limit)
            b.AppendLine($"- Inlämningsgräns för frön · {Number(limit)} frön i lagret. Tidigare frön kan hämtas ut.");
        b.AppendLine();
    }

    private static void WriteIndividuals(StringBuilder b, HistorianEvidence evidence, JsonElement snapshot,
        List<HistoryRecord> milestones, double from, double to, bool detailed)
    {
        b.AppendLine("## Individuella höjdpunkter").AppendLine();
        var rows = 0;
        foreach (var record in milestones)
        {
            var id = Id(record.Payload, "individualId") ?? Id(record.Payload, "animalId");
            if (id is null) continue;
            var name = String(record.Payload, "displayName");
            b.Append($"- {Seconds(record.SimulatedSeconds)} — {Person(id.Value, name)} — {MilestoneLabel(record.Type)}");
            if (Id(record.Payload, "plotId") is int plot) b.Append($" (odlingslott #{plot})");
            else if (Id(record.Payload, "buildingId") is int building) b.Append($" (byggnad #{building})");
            else if (Id(record.Payload, "projectId") is int project) b.Append($" (projekt #{project})");
            b.AppendLine();
            rows++;
        }

        var examples = (evidence.SelectedIndividuals ?? [])
            .Where(item => item.SimulatedSeconds >= from && item.SimulatedSeconds < to && Id(item.Payload, "id") is not null)
            .OrderByDescending(item => String(item.Payload, "displayName") is not null)
            .ThenByDescending(item => item.SimulatedSeconds)
            .ToArray();
        var exampleLimit = detailed ? 12 : 4;
        foreach (var item in examples.Take(exampleLimit))
        {
            var payload = item.Payload;
            var name = String(payload, "displayName") ?? String(payload, "species");
            var death = Field(payload, "death");
            var cause = String(death, "cause") ?? String(payload, "cause");
            var lifecycle = item.Type switch
            {
                "NaturalBirth" => "föddes",
                "ArtificialSpawn" => "tillfördes via en spawner",
                "InitialPopulation" => "ingick i startpopulationen",
                "Death" => cause is null ? "dog" : $"dog ({DeathCause(cause)})",
                _ => item.Type
            };
            b.Append($"- {Seconds(item.SimulatedSeconds)} — {Person(Id(payload, "id")!.Value, name)} — {lifecycle}");
            if (Double(death, "ageSeconds") is double age) b.Append($" vid åldern {Seconds(age)}");
            var distances = new[] { ("threatDistance", "hot"), ("foodDistance", "föda"), ("waterDistance", "vatten"),
                    ("rememberedFoodDistance", "ihågkommen föda"), ("rememberedWaterDistance", "ihågkommet vatten") }
                .Where(field => Double(death, field.Item1).HasValue).Select(field => $"{field.Item2} {Number(Double(death, field.Item1))} m")
                .ToArray();
            if (distances.Length > 0) b.Append($" · avstånd vid döden {string.Join(", ", distances)}");
            WriteLifeDetails(b, payload, detailed);
            b.AppendLine();
            rows++;
        }
        if (examples.Length > 0)
            b.AppendLine("- Livshändelserna är exempel ur journalen.");

        if (Double(snapshot, "simulatedSeconds") is double time)
        {
            var biographies = Items(snapshot, "biographies")
                .Where(profile => Field(profile, "isAlive").ValueKind == JsonValueKind.True && Id(profile, "id") is not null)
                .OrderByDescending(profile => String(profile, "displayName") is not null)
                .ThenByDescending(Stress)
                .ThenBy(profile => Id(profile, "id"))
                .Take(Math.Max(detailed ? 12 : 5, Items(snapshot, "biographies").Count(p => String(p, "displayName") != null)))
                .ToArray();
            if (biographies.Length > 0)
            {
                b.AppendLine().AppendLine($"Urval vid {Seconds(time)} · namngivna först, därefter högst andel uppmätt tid med hunger eller törst. Livstid kan sträcka sig utanför urvalet.").AppendLine();
                foreach (var profile in biographies)
                {
                    var name = String(profile, "displayName") ?? String(profile, "species");
                    b.Append($"- {Person(Id(profile, "id")!.Value, name)}");
                    if (Double(profile, "ageSeconds") is double age) b.Append($" — ålder {Seconds(age)}");
                    WriteLifeDetails(b, profile, detailed);
                    b.AppendLine();
                    rows++;
                }
            }
        }
        if (rows == 0) b.AppendLine("- Det finns inga registrerade individuella höjdpunkter för perioden.");
        b.AppendLine();
    }

    private static double Stress(JsonElement profile)
    {
        var life = Field(profile, "lifetime");
        return Double(life, "observedSeconds") is double observed && observed > 0
            ? Math.Max(Double(life, "hungrySeconds") ?? 0, Double(life, "thirstySeconds") ?? 0) / observed
            : 0;
    }

    private static void WriteLifeDetails(StringBuilder b, JsonElement profile, bool detailed)
    {
        var life = Field(profile, "lifetime");
        if (Double(life, "observedSeconds") is > 0 and double observed)
        {
            var coverage = Field(life, "fullLifetime").ValueKind == JsonValueKind.True ? "hela livet" : "del av livet";
            b.Append($" · {Seconds(observed)} livstid uppmätt ({coverage})");
            if (Double(life, "hungrySeconds") is double hungry)
                b.Append($", hungrig {Share(hungry, observed)}");
            if (Double(life, "thirstySeconds") is double thirsty)
                b.Append($", törstig {Share(thirsty, observed)}");
            if (detailed && Double(life, "criticalSatietySeconds") is double satiety)
                b.Append($", kritisk mättnad {Share(satiety, observed)}");
            if (detailed && Double(life, "criticalHydrationSeconds") is double hydration)
                b.Append($", kritisk vätskenivå {Share(hydration, observed)}");
        }

        var endurance = Field(life, "endurance");
        if (Double(endurance, "observedSeconds") is > 0 and double enduranceObserved)
        {
            b.Append($" · uthållighet uppmätt under {Seconds(enduranceObserved)}");
            if (Double(endurance, "exhaustedSeconds") is double exhausted)
                b.Append($", utmattad {Share(exhausted, enduranceObserved)}");
            if (Double(endurance, "sprintSeconds") is double sprint)
                b.Append($", sprint {Seconds(sprint)}");
            if (Double(endurance, "recoverySeconds") is double recovery)
                b.Append($", återhämtning {Seconds(recovery)}");
        }
        var burrows = Field(life, "burrows");
        if (Double(burrows, "attempts") is > 0 and double attempts)
            b.Append($" · gryt {Number(attempts)} flyktförsök, {Number(Double(burrows, "entries"))} inträden, {Number(Double(burrows, "exits"))} utträden, {Seconds(Double(burrows, "occupiedSeconds") ?? 0)} i skydd");

        var intentions = Field(life, "intentionSeconds");
        if (intentions.ValueKind == JsonValueKind.Object)
        {
            var top = intentions.EnumerateObject().OrderByDescending(x => x.Value.GetDouble()).Take(detailed ? 8 : 3);
            b.Append($" · längsta avsikter under uppmätt livstid (s) {string.Join(", ", top.Select(x => $"{x.Name} {Number(x.Value.GetDouble())}"))}");
        }
        if (Field(life, "offspringIds").ValueKind == JsonValueKind.Array)
            b.Append($" · registrerade avkommor {Items(life, "offspringIds").Count()}");
        if (Double(life, "constructionWorkSeconds") is > 0 and double work)
            b.Append($" · byggarbete {Seconds(work)}");
        var diagnostics = Items(profile, "diagnostics")
            .Where(item => Double(item, "simulatedSeconds") is not null)
            .OrderByDescending(item => Double(item, "simulatedSeconds"))
            .Take(detailed ? 2 : 1)
            .ToArray();
        foreach (var item in diagnostics)
        {
            var readings = new List<string>();
            if (Double(item, "satiety") is double satiety)
                readings.Add($"mättnad {Number(satiety)}");
            if (Double(item, "hydration") is double hydration)
                readings.Add($"vätskenivå {Number(hydration)}");
            if (Double(item, "endurance") is double reserve)
                readings.Add($"uthållighet {Number(reserve)}{(Field(item, "exhausted").ValueKind == JsonValueKind.True ? " (utmattad)" : "")}");
            if (Field(item, "criticalSatiety").ValueKind == JsonValueKind.True)
                readings.Add("kritisk mättnad");
            else if (Field(item, "hungry").ValueKind == JsonValueKind.True)
                readings.Add("hungrig");
            if (Field(item, "criticalHydration").ValueKind == JsonValueKind.True)
                readings.Add("kritisk vätskenivå");
            else if (Field(item, "thirsty").ValueKind == JsonValueKind.True)
                readings.Add("törstig");
            if (readings.Count > 0)
                b.Append($" · diagnostik vid {Seconds(Double(item, "simulatedSeconds")!.Value)} ({string.Join(", ", readings)})");
        }
    }

    private static string Share(double seconds, double observed) => $"{Number(100 * seconds / observed)} % av uppmätt tid";

    private static IEnumerable<JsonElement> Items(JsonElement element, string name) =>
        Field(element, name) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static string? ChangeLabel(HistoryRecord record) => record.Type switch
    {
        "ApplicationUpgraded" => ApplicationLabel(record.Payload),
        "ConfigurationChanged" when String(record.Payload, "setting") == "metricsIntervalSeconds" &&
            Double(record.Payload, "value") is double interval => $"Mätintervallet ändrades till {Seconds(interval)}",
        "ConfigurationChanged" => "Konfigurationen ändrades",
        "WorldObservabilityIntroduced" => "Individhistorik och mätningar över simulerad tid infördes",
        "BuildersIntroduced" => "Materialinsamling, stenyxor och gemensamt byggande infördes",
        "AgricultureIntroduced" => "Vilda frökällor, odlingslotter och odling infördes",
        "SurvivalConfigurationChanged" => "Hotbedömning, spawners, fröreserver, resursåtervinning och platsminne fick nya regler",
        "EcologicalRecoveryConfigured" => "Regler för uthållighet, gryt, spawners, jordbruk och brunnar infördes",
        "FirstPredatorDeferral" => "Det första djuret fick vänta på en spawnplats med tillräckligt avstånd till rovdjur",
        "FirstExpandedCropMatured" => "Den första grödan med utökat skördeutbyte mognade",
        "SaveMigrated" when Id(record.Payload, "formatVersion") is int format => $"Sparfilen migrerades till format {format}",
        "SaveMigrated" => "Sparfilen migrerades",
        "WorldExpanded" => "Världen utökades",
        "FoodProductionChanged" => "Födoproduktionen ändrades",
        "ContentIntroduced" => "Nytt innehåll infördes",
        "BehaviorAdjusted" => "Djurens beteende justerades",
        "HydrationIntroduced" => "Vätskebehov och uttorkning infördes",
        "WaterSourcesIntroduced" => "Vattenkällor och dryckesaktiviteter infördes",
        "CarcassLifecycleUnified" => "Gemensamma regler för kadaver infördes",
        "HydrationAdjusted" => "Vätskeförbrukning och dryck justerades",
        "PredatorAttacksAdjusted" => "Rovdjurens angrepp justerades",
        "EscapeAndSearchAdjusted" => "Flykt och sökbeteenden justerades",
        "HumansIntroduced" => "Människor infördes",
        "InventoriesIntroduced" => "Inventarier och resursöverföringar infördes",
        "SharedStorageIntroduced" => "Gemensamt matförråd infördes",
        "SettlementEstablished" => "Den första bosättningen etablerades",
        "DayNightCycleIntroduced" => "Dygnscykeln infördes",
        "TimelineForked" => "Tidslinjen förgrenades från en tidigare sparpunkt",
        _ => null
    };

    private static string ApplicationLabel(JsonElement payload)
    {
        var current = String(payload, "currentVersion");
        var prior = String(payload, "previousVersion");
        return current is null ? "Programmet uppgraderades" : prior is null
            ? $"Programmet uppgraderades till {current}" : $"Programuppgradering {prior} → {current}";
    }

    private static string DeathCause(string cause) => cause switch
    {
        "Starvation" => "svält",
        "Dehydration" => "uttorkning",
        "Predation" => "predation",
        "OldAge" => "ålderdom",
        _ => cause
    };

    private static string? MilestoneLabel(string type) => type switch
    {
        "FirstHumanSpawned" => "tillfördes som världens första människa",
        "FirstToolCrafted" => "tillverkade det första verktyget",
        "FirstConstructionProjectInitiated" => "startade det första byggprojektet",
        "FirstBuildingCompleted" => "slutförde den första byggnaden",
        "FirstFarmPlotEstablished" => "anlade den första odlingslotten",
        "FirstCropSown" => "sådde den första grödan",
        "FirstCultivatedCropHarvested" => "gjorde den första skörden",
        "FirstBurrowEntry" => "gjorde det första inträdet i ett gryt",
        "FirstBurrowExit" => "gjorde det första utträdet ur ett gryt",
        "FirstBurrowEscapeAttempt" => "gjorde det första flyktförsöket till ett gryt",
        "FirstExhaustion" => "blev den första individen som tömde uthållighetsreserven",
        "FirstWellConstructionStarted" => "startade det första brunnsbygget",
        "FirstWellCompleted" => "slutförde den första brunnen",
        "FirstWellDrink" => "drack för första gången ur en brunn",
        "FirstExpandedCropHarvested" => "skördade för första gången en gröda med utökat utbyte",
        _ => null
    };

    private static JsonElement Field(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;

    private static string? String(JsonElement element, string name) =>
        Field(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    private static int? Id(JsonElement element, string name) =>
        Field(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt32(out var id) ? id : null;

    private static double? Double(JsonElement element, string name) =>
        Field(element, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetDouble(out var number) &&
        double.IsFinite(number) ? number : null;

    private static string Person(int id, string? name) =>
        string.IsNullOrWhiteSpace(name) ? $"Individ #{id}" : $"{name} (#{id})";

    private static string Number(double value) => value.ToString("0.##", Swedish);
    private static string Number(double? value) => value is double number ? Number(number) : "—";
    private static string Seconds(double value) => $"{Number(value)} simulerade s";
}
