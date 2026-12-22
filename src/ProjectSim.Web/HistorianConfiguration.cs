using System.Text.Json;

internal static class HistorianConfiguration
{
    // Keep the biological and access rules needed for interpretation. The journal
    // retains the full upgrade record, including positions and unchanged settings.
    public static JsonElement Recovery(JsonElement payload, bool includePrevious)
    {
        var settings = Project(payload);
        if (includePrevious && Field(payload, "previous").ValueKind == JsonValueKind.Object)
            settings["previous"] = Project(Field(payload, "previous"));
        return JsonSerializer.SerializeToElement(settings);
    }

    private static Dictionary<string, object> Project(JsonElement payload)
    {
        var settings = Select(payload, "agriculture", "well", "cooldownMigration", "waterSources", "burrowSpecies", "enduranceEnabled");
        if (Field(payload, "burrows").ValueKind == JsonValueKind.Array)
            settings["burrows"] = Items(payload, "burrows").Select(burrow =>
                Select(burrow, "capacity", "detectionRange", "interactionRange")).ToArray();
        settings["species"] = Items(payload, "species").Select(species =>
        {
            var definition = Select(species, "name", "movementSpeed", "compatibleFoodTypes", "threatSpecies",
                "basalEnergyPerSecond", "movementEnergyPerMeter", "hungerThreshold", "hydration", "perception", "endurance");
            definition["threatBehavior"] = Select(Field(species, "behavior"), "threatAvoidanceDistance",
                "immediateEscapeDistance", "criticalThreatNeedFraction");
            definition["predator"] = Select(Field(species, "predator"), "preySpecies", "attackRange", "attackSuccessProbability");
            definition["movementModes"] = Select(Field(species, "movementModes"), "forage", "run", "flee");
            return definition;
        }).ToArray();
        settings["spawners"] = Items(payload, "spawners").Select(spawner =>
            Select(spawner, "species", "minimumPopulation", "decisionIntervalSeconds", "cooldownSeconds",
                "predatorClearance", "predatorClearanceMeters", "homeSettlementIndex", "regions")).ToArray();
        return settings;
    }

    private static Dictionary<string, object> Select(JsonElement parent, params string[] names)
    {
        var selected = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var name in names)
            if (Field(parent, name) is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } value)
                selected.Add(name, value);
        return selected;
    }

    private static IEnumerable<JsonElement> Items(JsonElement element, string name) =>
        Field(element, name) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];

    private static JsonElement Field(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? value : default;
}
