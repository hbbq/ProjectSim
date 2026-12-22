using System.Globalization;
using System.Text;
using System.Text.Json;
using ProjectSim.Ecosystem;

internal static class ReviewState
{
    private static readonly CultureInfo Swedish = CultureInfo.GetCultureInfo("sv-SE");

    public static void State(StringBuilder b, JsonElement snapshot, bool detailed)
    {
        b.AppendLine("## Nuläge").AppendLine();
        var execution = Name(snapshot, "executionState") switch
        {
            "Running" => "Pågår",
            "Paused" => "Pausad",
            "Stepping" => "Stegar",
            "WaitingForDecisions" => "Väntar på beslut",
            var status => status
        };
        var time = Property(snapshot, "worldTime");
        var phase = Name(time, "phase") switch
        {
            "Dawn" => "gryning",
            "Day" => "dag",
            "Dusk" => "skymning",
            "Night" => "natt",
            var name => name
        };
        var clock = Property(time, "timeOfDaySeconds");
        var day = clock.ValueKind == JsonValueKind.Number
            ? $"Dag {Number(time, "dayNumber")} kl. {TimeSpan.FromSeconds(Math.Floor(clock.GetDouble())):hh\\:mm} ({phase}) · "
            : "";
        b.AppendLine($"- {execution} · {Number(snapshot, "speed")}× · {day}{Number(snapshot, "simulatedSeconds")} simulerade s · tick {Number(snapshot, "tick")}");
        b.AppendLine($"- Population · {Number(snapshot, "livingAnimals")} levande, {Number(snapshot, "births")} födda, {Number(snapshot, "spawned")} tillförda via spawner, {Number(snapshot, "deadAnimals")} döda totalt");

        foreach (var species in Items(snapshot, "species"))
        {
            var line = $"  - {Name(species, "name")} · {Number(species, "living")} levande";
            if (detailed)
            {
                line += $", {Number(species, "births")} födda, {Number(species, "spawned")} tillförda via spawner, {Number(species, "deaths")} döda totalt";
                if (Int(species, "living") > 0)
                    line += $" · mättnad {Number(species, "averageSatiety", "0.#")} och vätskenivå {Number(species, "averageHydration", "0.#")} i snitt, {Number(species, "thirsty")} törstiga";
            }
            b.AppendLine(line);
        }

        var livingAnimals = Items(snapshot, "animals").Where(animal => IsTrue(animal, "isAlive")).OrderBy(animal => Int(animal, "id"));
        foreach (var group in livingAnimals.GroupBy(animal => Name(animal, "species")))
        {
            var intentions = group.GroupBy(animal => Intention(animal))
                .OrderByDescending(animals => animals.Count())
                .Select(animals => $"{animals.Key} {animals.Count()}");
            b.AppendLine($"- Avsikter för {group.Key} · {string.Join(", ", intentions)}");
            foreach (var animal in group.Where(animal => detailed || Property(animal, "displayName").ValueKind == JsonValueKind.String))
            {
                var activity = Property(animal, "currentActivity");
                var action = Name(activity, "status") == "Running"
                    ? $" · aktivitet {Name(activity, "name")}" : "";
                var targetId = Property(animal, "behaviorTargetId");
                if (targetId.ValueKind != JsonValueKind.Number && Name(activity, "status") == "Running")
                    targetId = Property(activity, "targetId");
                var target = targetId.ValueKind == JsonValueKind.Number ? $" · mål #{FormatNumber(targetId)}" : "";
                var name = Property(animal, "displayName").ValueKind == JsonValueKind.String
                    ? Name(animal, "displayName") : group.Key;
                var reserve = Property(animal, "endurance").ValueKind == JsonValueKind.Number
                    ? $" · uthållighet {Number(animal, "endurance", "0.#")}{(IsTrue(animal, "exhausted") ? " (utmattad)" : "")}" : "";
                var refuge = Property(animal, "burrowId").ValueKind == JsonValueKind.Number
                    ? $" · i gryt #{Number(animal, "burrowId")}" : "";
                b.AppendLine($"  - {name} (#{Number(animal, "id")}) · {Intention(animal)}{target}{action}{reserve}{refuge}");
            }
        }

        var food = Items(snapshot, "food").Select(item => $"{Resource(Name(item, "foodType"))} {Number(item, "available")}");
        b.AppendLine($"- Tillgänglig föda · {string.Join(", ", food)}");
        b.AppendLine($"- Aktuella enheter · födokällor {Count(snapshot, "sources")}, vattenkällor {Count(snapshot, "waterSources")}, behållare {Count(snapshot, "containers")}, spawners {Count(snapshot, "spawners")}");
        var burrows = Items(snapshot, "burrows").ToArray();
        if (burrows.Length > 0)
        {
            b.AppendLine($"- Gryt · {burrows.Length} gryt, {burrows.Sum(burrow => Count(burrow, "occupantIds"))} individer i skydd");
            if (detailed)
                foreach (var burrow in burrows)
                    b.AppendLine($"  - Gryt #{Number(burrow, "id")} · {Count(burrow, "occupantIds")}/{Number(burrow, "capacity")} platser används · individer {Value(Property(burrow, "occupantIds"))}");
        }
        var wells = Items(snapshot, "waterSources").Where(source => Property(source, "settlementId").ValueKind == JsonValueKind.Number).ToArray();
        if (wells.Length > 0)
            b.AppendLine($"- Brunnar · {string.Join(", ", wells.Select(well => $"#{Number(well, "id")} (bosättning #{Number(well, "settlementId")})"))}");
        foreach (var settlement in Items(snapshot, "settlements"))
            b.AppendLine($"- {Name(settlement, "name")} (#{Number(settlement, "id")}) · {Count(settlement, "inhabitantIds")} invånare, {Count(settlement, "inhabitantsAtHomeIds")} hemma");
        if (IsTrue(snapshot, "populationLimitReached"))
            b.AppendLine($"- Populationstaket på {Number(Property(snapshot, "config"), "populationLimit")} är nått.");

        if (detailed)
        {
            b.AppendLine($"- Dödsorsaker · svält {Number(snapshot, "starvationDeaths")}, ålder {Number(snapshot, "oldAgeDeaths")}, predation {Number(snapshot, "predationDeaths")}, uttorkning {Number(snapshot, "dehydrationDeaths")}");
            b.AppendLine($"- Vatten · {Count(snapshot, "waterSources")} källor, {Number(snapshot, "completedDrinks")} slutförda dryckestillfällen totalt");
            if (Property(Property(snapshot, "config"), "carcass").ValueKind == JsonValueKind.Object)
                b.AppendLine($"- Predation · {Number(snapshot, "successfulAttacks")} lyckade och {Number(snapshot, "failedAttacks")} misslyckade angrepp totalt, {Number(snapshot, "carcassCount")} kadaver");

            foreach (var spawner in Items(snapshot, "spawners"))
                Line(b, $"Spawner #{Number(spawner, "id")} för {Name(spawner, "species")}", spawner,
                    ("enabled", "aktiv"), ("livingPopulation", "levande i arten"), ("totalSpawned", "tillskott totalt"),
                    ("decisionPending", "väntar på beslut"), ("nextSpawnAt", "tidigaste nästa tillskott (sim-s)"),
                    ("cooldownRestrictions", "uppskjutna beslut på grund av väntetid"));

        }

        foreach (var group in Items(snapshot, "sources").GroupBy(source => Name(source, "kind")))
            b.AppendLine($"- {group.Key} · {group.Count()} källor, {group.Sum(source => Int(source, "food"))}/{group.Sum(source => Int(source, "capacity"))} enheter");
        foreach (var group in Items(Property(snapshot, "builders"), "sources").GroupBy(source => Name(source, "resource")))
            b.AppendLine($"- {group.Key} · {group.Count()} källor, {group.Sum(source => Int(source, "available"))}/{group.Sum(source => Int(source, "capacity"))} enheter");
        foreach (var storage in Items(snapshot, "containers").Where(item => Name(item, "kind") == "Storage"))
        {
            var inventory = Property(storage, "inventory");
            var contents = string.Join(", ", Property(inventory, "quantities").EnumerateObject().Select(pair => $"{pair.Name} {pair.Value}"));
            b.AppendLine($"- Lager #{Number(storage, "id")} · {Number(inventory, "occupied")}/{Number(inventory, "capacity")} enheter · {(contents.Length == 0 ? "tomt" : contents)}");
        }

        var agriculture = Property(snapshot, "agriculture");
        if (agriculture.ValueKind == JsonValueKind.Object)
        {
            var plots = Items(agriculture, "plots").ToArray();
            b.AppendLine($"- Odling · {plots.Length} lotter");
            foreach (var plot in plots)
                b.AppendLine($"  - #{Number(plot, "id")} · {Name(plot, "cropType")} · {Name(plot, "state")} · tid till mognad {Number(plot, "secondsUntilMaturity", "0.#")} s · kvar {Number(plot, "remainingFood")} mat, {Number(plot, "remainingSeeds")} frön");
        }
        var builders = Property(snapshot, "builders");
        var projects = Items(builders, "projects").Where(project => !IsTrue(project, "completed")).ToArray();
        var shelters = Count(builders, "shelters");
        foreach (var shelter in Items(builders, "shelters"))
            b.AppendLine($"- Skydd #{Number(shelter, "id")} · bosättning #{Number(shelter, "settlementId")} · {Count(shelter, "occupantIds")}/{Number(shelter, "capacity")} platser används");
        b.AppendLine($"- Byggande · {projects.Length} pågående projekt, {shelters} skydd");
        foreach (var project in projects)
        {
            var building = Name(project, "result") switch
            {
                "FarmPlot" => "Odlingslott",
                "Well" => "Brunn",
                _ => "Skydd"
            };
            b.AppendLine($"  - {building} #{Number(project, "id")} · bosättning #{Number(project, "settlementId")} · arbete {Number(project, "completedWorkSeconds", "0.#")}/{Number(project, "requiredWorkSeconds")} sim-s");
        }

        b.AppendLine($"- Blockerade tillskott vid populationstaket · {Number(snapshot, "populationLimitBlocks")} totalt");

        b.AppendLine();
    }

    public static void Config(StringBuilder b, JsonElement snapshot, bool detailed)
    {
        b.AppendLine("## Konfiguration").AppendLine();
        var config = Property(snapshot, "config");
        var experiment = Name(config, "experiment") switch
        {
            "AppleWorld" => "Äppelvärlden",
            "PopulationDynamics" => "Populationsdynamik",
            var name => name
        };
        var policy = Name(config, "decisionPolicy");
        var decision = policy switch
        {
            "Asynchronous" => "asynkrona",
            "Synchronous" => "synkrona",
            "Scheduled" => $"schemalagda med {Number(config, "decisionLatencySeconds")} simulerade s latens",
            _ => policy
        };
        var day = Property(config, "dayNight");
        b.AppendLine($"- {experiment} · {Number(config, "width")} × {Number(config, "height")} m · slumpfrö {Number(config, "seed")} · populationstak {Number(config, "populationLimit")}");
        b.AppendLine($"- {Number(config, "tickSeconds")} simulerade s per tick · {Number(day, "dayLengthSeconds")} simulerade s per dygn · {decision} beslut");
        b.AppendLine($"- Dygnets faser (timme) · gryning {Number(day, "dawnHour")}, dag {Number(day, "dayHour")}, skymning {Number(day, "duskHour")}, natt {Number(day, "nightHour")}");
        Line(b, "Simulering", config, ("individualVariation", "individvariation"), ("waitDurationSeconds", "väntetid (sim-s)"),
            ("decisionTimeoutWallSeconds", "beräkningsgräns (realtids-s)"), ("requireAsynchronousDecisions", "krav på asynkrona beslut"));
        if (detailed)
        {
            Line(b, "Historik", config, ("historyIntervalSeconds", "samplingsintervall (sim-s)"), ("historyCapacity", "antal prov"),
                ("demoDecisionDelaySeconds", "fördröjning i demo (realtids-s)"));
            Line(b, "Individdiagnostik", Property(config, "diagnostics"), ("windowSeconds", "fönster (sim-s)"),
                ("sampleIntervalSeconds", "samplingsintervall (sim-s)"), ("capacity", "kapacitet"), ("criticalReserveFraction", "reservandel"));
        }

        b.AppendLine().AppendLine("### Arter och prioriteringar").AppendLine();
        b.AppendLine("- Beslutsordning · flykt vid omedelbar fara, fortsätt pågående måltid eller dryck, prioritera vatten när törsten väger tyngre, därefter resurshantering eller födosök, sedan fritid eller hemgång. Riskbedömningen påverkar val av mål. Vid kritiska behov kan individer tolerera närliggande hot utanför flyktgränsen.");
        foreach (var threat in Items(snapshot, "threats").Where(threat => Number(threat, "awareness") != "0"))
            Line(b, $"Hotavstånd för {Name(threat, "name")} (m)", threat,
                ("awareness", "upptäckt"), ("avoidance", "undvikande"), ("escape", "flykt"));
        foreach (var species in Items(config, "species"))
            Species(b, species);

        b.AppendLine().AppendLine("### Källor, lager och bosättningar").AppendLine();
        Entries(b, config, "sources", detailed, source => Resource(Name(source, "foodType")),
            ("kind", "typ"), ("initialFood", "startmängd"), ("capacity", "kapacitet"), ("productionIntervalSeconds", "produktion (sim-s)"),
            ("productionVariationSeconds", "variation (sim-s)"), ("energyPerUnit", "energi/enhet"), ("hydrationPerUnit", "vätska/enhet"),
            ("consumptionDurationSeconds", "måltid (sim-s)"), ("interactionRange", "räckvidd (m)"));
        Entries(b, config, "waterSources", detailed, _ => "vattenkälla",
            ("drinkingDurationSeconds", "dryckestid (sim-s)"), ("hydrationPerDrink", "vätska/dryck"), ("interactionRange", "räckvidd (m)"));
        Entries(b, config, "materialSources", detailed, source => Resource(Name(source, "resource")),
            ("capacity", "kapacitet"), ("gatherDurationSeconds", "insamling (sim-s)"),
            ("replenishmentSeconds", "återväxt (sim-s)"), ("interactionRange", "räckvidd (m)"));
        Entries(b, config, "storages", detailed, _ => "lager",
            ("capacity", "kapacitet"), ("acceptedTypes", "tar emot"), ("acceptanceLimits", "inlämningsgränser"),
            ("interactionRange", "räckvidd (m)"));
        Entries(b, config, "settlements", true, home => Name(home, "name"),
            ("radius", "radie (m)"), ("associatedStorageIndexes", "lagerindex (från 0)"));
        Entries(b, config, "spawners", true, spawner => $"Spawner för {Name(spawner, "species")}",
            ("enabled", "aktiv"), ("minimumPopulation", "minimipopulation"), ("decisionIntervalSeconds", "beslutsintervall (sim-s)"),
            ("cooldownSeconds", "minsta tid mellan tillskott (sim-s)"), ("spawnRadius", "radie (m)"),
            ("homeSettlementIndex", "bosättningsindex (från 0)"), ("predatorClearance", "minsta rovdjursavstånd (m)"));
        Entries(b, config, "burrows", detailed, _ => "gryt för Species B",
            ("capacity", "platser"), ("detectionRange", "upptäckt (m)"), ("interactionRange", "inträde (m)"));

        var carcass = Property(config, "carcass");
        if (carcass.ValueKind == JsonValueKind.Object)
            Line(b, "Kadaver", carcass, ("meatUnits", "kött (basantal)"), ("decaySeconds", "nedbrytning (sim-s)"),
                ("predationMeatMultiplier", "utbyte vid predation"), ("oldAgeMeatMultiplier", "utbyte vid ålder"),
                ("dehydrationMeatMultiplier", "utbyte vid uttorkning"), ("starvationMeatMultiplier", "utbyte vid svält"),
                ("energyPerUnit", "energi/enhet"), ("hydrationPerUnit", "vätska/enhet"),
                ("consumptionDurationSeconds", "måltid (sim-s)"), ("interactionRange", "räckvidd (m)"));

        if (Items(config, "species").Any(species => Property(species, "human").ValueKind == JsonValueKind.Object))
        {
            b.AppendLine().AppendLine("### Hantverk och byggande").AppendLine();
            var recipe = Recipes.StoneAxe;
            var inputs = string.Join(", ", recipe.Inputs.Select(pair => $"{pair.Value} {Resource(pair.Key.ToString())}"));
            b.AppendLine($"- Recept · {inputs} ger {recipe.OutputQuantity} {Resource(recipe.Output.ToString())} efter {Format(recipe.WorkSeconds)} sim-s arbete{(recipe.RequiresShelter ? " i skydd" : "")}.");
            // These fixed shelter rules are defined in EcosystemSimulation.TryStartConstruction and Shelter.
            b.AppendLine("- Skydd · 12 trä och 4 sten, 600 sim-s arbete, 2 platser. Vila i skydd halverar ämnesomsättningen. Ett nytt projekt kan startas i bosättningen om planerad kapacitet understiger antalet invånare.");
            Line(b, "Brunn", Property(config, "wells"), ("stone", "sten"), ("wood", "trä"),
                ("workSeconds", "arbete (sim-s)"), ("interactionRange", "räckvidd (m)"), ("preferredWaterDistance", "önskat vattenavstånd (m)"));
        }

        var agriculture = Property(config, "agriculture");
        if (agriculture.ValueKind == JsonValueKind.Object)
        {
            b.AppendLine().AppendLine("### Jordbruk").AppendLine();
            Line(b, "Odlingslotter", agriculture, ("humansPerPlot", "invånare/lott"), ("minimumPlots", "lägsta måltal"), ("preference", "odlingspreferens"),
                ("establishmentSeconds", "anläggning (sim-s, utan materialkrav)"), ("seedReserveMultiplier", "mål för fröreserv (multipel av såddbehovet)"));
            Line(b, "Gröda", Property(agriculture, "crop"), ("foodResource", "föda"), ("seedResource", "utsäde"),
                ("requiredSeeds", "frön för sådd"), ("sowingSeconds", "sådd (sim-s)"), ("growthDurationSeconds", "till mognad (sim-s)"),
                ("foodYield", "föda/skörd"), ("seedYield", "frön/skörd"), ("harvestSecondsPerUnit", "skördearbete (sim-s/enhet)"));
        }

        b.AppendLine();
    }

    internal static void RecoverySettings(StringBuilder b, JsonElement settings, double seconds, double from)
    {
        b.AppendLine("### Konfiguration för ekologisk återhämtning").AppendLine()
            .AppendLine($"Registrerad vid {Format(seconds)} simulerade s · {(seconds <= from ? "gällde vid urvalets början" : "infördes under urvalet")}.").AppendLine();
        if (Property(settings, "previous") is { ValueKind: JsonValueKind.Object } prior)
        {
            b.AppendLine("**Omedelbart före uppgraderingen**").AppendLine();
            WriteRecoverySettings(b, prior);
            b.AppendLine().AppendLine("**Från och med uppgraderingen**").AppendLine();
        }
        WriteRecoverySettings(b, settings);
        b.AppendLine();

        static void WriteRecoverySettings(StringBuilder b, JsonElement values)
        {
            foreach (var species in Items(values, "species"))
            {
                var prey = Property(Property(species, "predator"), "preySpecies");
                var preyText = prey.ValueKind == JsonValueKind.Array ? $" · jagar {Value(prey)}" : "";
                var flee = Property(Property(Property(species, "movementModes"), "flee"), "speedMultiplier");
                var speed = Property(species, "movementSpeed");
                var fleeText = flee.ValueKind == JsonValueKind.Number && speed.ValueKind == JsonValueKind.Number
                    ? $" · nominell flyktfart {Format(speed.GetDouble() * flee.GetDouble())} m/s" : "";
                b.AppendLine($"- {Name(species, "name")} · äter {Value(Property(species, "compatibleFoodTypes"))}{preyText}{fleeText}");
                WriteEndurance(b, species);
            }
            Entries(b, values, "spawners", false, spawner => $"Spawner för {Name(spawner, "species")}",
                ("cooldownSeconds", "minsta tid mellan tillskott (sim-s)"), ("minimumPopulation", "minimipopulation"),
                ("predatorClearance", "minsta rovdjursavstånd (m)"));
            Line(b, "Odlingsmål", Property(values, "agriculture"), ("humansPerPlot", "invånare/lott"), ("minimumPlots", "lägsta måltal"));
            Line(b, "Gröda", Property(Property(values, "agriculture"), "crop"),
                ("growthDurationSeconds", "till mognad (sim-s)"), ("foodYield", "föda/skörd"), ("seedYield", "frön/skörd"));
            Entries(b, values, "burrows", false, _ => $"gryt för {Name(values, "burrowSpecies")}",
                ("capacity", "platser"), ("detectionRange", "upptäckt (m)"), ("interactionRange", "inträde (m)"));
            Line(b, "Brunn", Property(values, "well"), ("stone", "sten"), ("wood", "trä"),
                ("workSeconds", "arbete (sim-s)"), ("interactionRange", "räckvidd (m)"), ("preferredWaterDistance", "önskat vattenavstånd (m)"));
        }
    }

    private static void WriteEndurance(StringBuilder b, JsonElement species) =>
        Line(b, "Uthållighet", Property(species, "endurance"), ("maximum", "maxreserv"),
            ("sprintCostPerSecond", "sprintkostnad/s"), ("restRecoveryPerSecond", "återhämtning/s i vila"),
            ("resumeSprintFraction", "reservandel för ny sprint efter utmattning"));

    private static void Species(StringBuilder b, JsonElement species)
    {
        b.AppendLine().AppendLine($"#### {Name(species, "name")}").AppendLine();
        Line(b, "Grundvärden", species, ("initialPopulation", "vid start"), ("decisionIntervalSeconds", "beslutsintervall (sim-s)"),
            ("maximumLifespanSeconds", "maxlivslängd (sim-s)"), ("compatibleFoodTypes", "föda"), ("threatSpecies", "angivna hot"),
            ("carcassMeatUnits", "eget köttutbyte"));
        Line(b, "Energi och rörelse", species, ("initialSatiety", "startmättnad"), ("maxSatiety", "maxmättnad"),
            ("hungerThreshold", "hungertröskel"), ("basalEnergyPerSecond", "basenergi/s"), ("movementEnergyPerMeter", "rörelseenergi/m"),
            ("movementSpeed", "grundfart (m/s)"));
        Line(b, "Vätska", Property(species, "hydration"), ("initialHydration", "vid start"), ("maxHydration", "maxnivå"),
            ("offspringInitialHydration", "avkommans nivå"), ("thirstThreshold", "törsttröskel"), ("basalWaterPerSecond", "basförlust/s"),
            ("waterPerMeter", "rörelseförlust/m"), ("detectionRange", "upptäckt vatten (m)"));
        Line(b, "Fortplantning", species, ("reproductionEnabled", "aktiv"), ("minimumReproductiveAgeSeconds", "minimiålder (sim-s)"),
            ("reproductionCooldownSeconds", "återhämtning (sim-s)"), ("reproductionSatietyThreshold", "mättnadströskel"),
            ("reproductionEnergyCost", "energikostnad"), ("offspringInitialSatiety", "avkommans mättnad"));
        Line(b, "Perception (m)", Property(species, "perception"), ("plantFood", "växtföda"), ("sameSpecies", "artfränder"),
            ("predators", "rovdjur"), ("prey", "byte"), ("carcasses", "kadaver"));

        WriteEndurance(b, species);

        var movement = Property(species, "movementModes");
        if (movement.ValueKind == JsonValueKind.Object)
        {
            var modes = movement.EnumerateObject().Select(mode =>
                $"{Movement(mode.Name)} {Number(mode.Value, "speedMultiplier")}/{Number(mode.Value, "energyCostPerMeterMultiplier")}/{Number(mode.Value, "waterCostPerMeterMultiplier")}");
            b.AppendLine($"- Rörelselägen (fart/energi per m/vätska per m, multiplikatorer) · {string.Join(", ", modes)}");
        }

        var behavior = Property(species, "behavior");
        Line(b, "Beteendevikter", behavior, ("restWeight", "vila"), ("wanderWeight", "vandra"), ("socializeWeight", "umgås"));
        Line(b, "Beteendegränser", behavior, ("minRestSeconds", "kortast vila (sim-s)"), ("maxRestSeconds", "längst vila (sim-s)"),
            ("minWanderDistance", "min. vandring (m)"), ("maxWanderDistance", "max. vandring (m)"), ("fleeDistance", "flyktsträcka (m)"),
            ("minFleeSeconds", "min. flykt (sim-s)"), ("fleeAngleVariationDegrees", "flyktvinkelvariation (°)"),
            ("minSearchLegDistance", "min. söketapp (m)"), ("maxSearchLegDistance", "max. söketapp (m)"),
            ("searchAngleVariationDegrees", "sökvinkelvariation (°)"), ("minSocializeSeconds", "min. umgänge (sim-s)"),
            ("maxSocializeSeconds", "max. umgänge (sim-s)"), ("maxSocialNeighbors", "max. artfränder"),
            ("maxSocialDistance", "max. socialt avstånd (m)"), ("desiredSocialProximity", "önskat socialt avstånd (m)"));
        Line(b, "Vandringsetapper", Property(behavior, "wanderExcursion"), ("minLegDistance", "min. sträcka (m)"),
            ("maxLegDistance", "max. sträcka (m)"), ("minLegs", "min. antal"), ("maxLegs", "max. antal"));
        Line(b, "Rovdjur", Property(species, "predator"), ("preySpecies", "bytesarter"), ("attackRange", "angreppsavstånd (m)"),
            ("attackRecoverySeconds", "återhämtning (sim-s)"), ("attackSuccessProbability", "chans för lyckat angrepp"),
            ("increasedWanderingThreshold", "mättnadströskel för mer vandring"), ("opportunisticScavengingThreshold", "mättnadströskel för asätande"));

        var human = Property(species, "human");
        Line(b, "Mänskliga resurser", human, ("inventoryCapacity", "bärkapacitet"), ("desiredFoodReserve", "egen matreserv"),
            ("sharedStorageTarget", "mål för gemensamt lager"), ("designatedStorageIndex", "lagerindex (från 0)"), ("gatherDurationSeconds", "insamling (sim-s)"),
            ("builderPreference", "byggpreferens"), ("craftAxePreference", "yxpreferens"));
        var daily = Property(human, "dailyBehavior");
        Line(b, "Hemgång och arbete", daily, ("homeSeekingWeight", "hemgångsvikt"), ("homeDistanceScaleMeters", "avståndsskala (m)"),
            ("homeAwayTimeScaleSeconds", "bortatidsskala (sim-s)"), ("constructionWorkChunkSeconds", "byggetapp (sim-s)"),
            ("nightResourceActivityProbability", "chans för resursärende på natten"));
        foreach (var (phase, label) in new[] { ("day", "gryning och dag"), ("dusk", "skymning"), ("night", "natt") })
            Line(b, $"Vikter vid {label}", Property(daily, phase), ("rest", "vila"), ("wander", "vandra"),
                ("socialize", "umgås"), ("returnHome", "gå hem"));
    }

    private static void Entries(StringBuilder b, JsonElement config, string key, bool positions, Func<JsonElement, string> label,
        params (string Key, string Label)[] fields)
    {
        var groups = Items(config, key).GroupBy(item => $"{label(item)} · {Describe(item, fields)}");
        foreach (var group in groups)
        {
            var count = group.Count() > 1 ? $"{group.Count()} × " : "";
            var locations = positions ? $" · läge (x/y i m) {string.Join(", ", group.Select(item =>
            {
                var position = Property(item, "position");
                return $"{Number(position, "x")}/{Number(position, "y")}";
            }))}" : "";
            b.AppendLine($"- {count}{group.Key}{locations}");
        }
    }

    private static void Line(StringBuilder b, string label, JsonElement item, params (string Key, string Label)[] fields)
    {
        if (item.ValueKind == JsonValueKind.Object)
            b.AppendLine($"- {label} · {Describe(item, fields)}");
    }

    private static string Describe(JsonElement item, (string Key, string Label)[] fields) =>
        string.Join(", ", fields.Select(field => $"{field.Label} {Value(Property(item, field.Key))}"));

    private static string Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number => FormatNumber(value),
        JsonValueKind.True => "ja",
        JsonValueKind.False => "nej",
        JsonValueKind.String => Resource(value.GetString()!.ReplaceLineEndings(" ")),
        JsonValueKind.Array when value.GetArrayLength() > 0 => string.Join("/", value.EnumerateArray().Select(Value)),
        JsonValueKind.Object when value.EnumerateObject().Any() => string.Join(", ",
            value.EnumerateObject().Select(field => $"{Resource(field.Name)} {Value(field.Value)}")),
        _ => "—"
    };

    private static string Intention(JsonElement animal) => Name(animal, "behavior") switch
    {
        "None" => "ingen avsikt",
        "Forage" => "söker eller äter föda",
        "Rest" => "vilar",
        "Wander" => "vandrar",
        "Socialize" => "umgås",
        "SearchForFood" => "letar efter föda",
        "Scavenge" => "söker kadaverföda",
        "Hunt" => "jagar",
        "Flee" => "flyr",
        "SeekWater" => "söker upp vatten",
        "SearchForWater" => "letar efter vatten",
        "Gather" => "samlar föda",
        "GatherForStorage" => "samlar till lagret",
        "ConsumeInventory" => "äter ur förrådet",
        "Deposit" => "lämnar i lager",
        "Withdraw" => "hämtar från lager",
        "ReturnHome" => "går hem",
        "Builder" => "arbetar med bygge",
        "ShelterRest" => "vilar i skydd",
        "Farming" => "odlar",
        var behavior => behavior
    };

    private static string Movement(string mode) => mode switch
    {
        "socialize" => "umgås",
        "wander" => "vandra",
        "forage" => "födosök",
        "run" => "springa",
        "flee" => "flykt",
        _ => mode
    };

    private static JsonElement Property(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) ? property : default;

    private static IEnumerable<JsonElement> Items(JsonElement value, string name) =>
        Property(value, name) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static int Count(JsonElement value, string name) =>
        Property(value, name) is { ValueKind: JsonValueKind.Array } array ? array.GetArrayLength() : 0;

    private static bool IsTrue(JsonElement value, string name) => Property(value, name).ValueKind == JsonValueKind.True;

    private static string Name(JsonElement value, string name) =>
        Property(value, name) is { ValueKind: JsonValueKind.String } text ? text.GetString()!.ReplaceLineEndings(" ") : "—";

    private static string Number(JsonElement value, string name, string format = "0.######") =>
        Property(value, name) is { ValueKind: JsonValueKind.Number } number
            ? FormatNumber(number, format)
            : "—";

    private static int Int(JsonElement value, string name) =>
        Property(value, name) is { ValueKind: JsonValueKind.Number } number ? number.GetInt32() : 0;

    private static string FormatNumber(JsonElement value, string format = "0.######") =>
        value.TryGetInt64(out var integer) ? integer.ToString(Swedish) : Format(value.GetDouble(), format);

    private static string Format(double value, string format = "0.######") => value.ToString(format, Swedish);

    private static string Resource(string type) => type switch
    {
        "Apple" => "äpplen",
        "Berry" => "bär",
        "Meat" => "kött",
        "RootVegetable" => "rotfrukter",
        "RootVegetableSeed" => "rotfruktsfrön",
        "Wood" => "trä",
        "Stone" => "sten",
        "StoneAxe" => "stenyxa",
        "AppleTree" => "äppelträd",
        "BerryBush" => "bärbuske",
        _ => type
    };
}
