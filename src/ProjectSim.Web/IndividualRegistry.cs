using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectSim.Domain;
using ProjectSim.Ecosystem;

internal static class IndividualPayload
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    public static object Biography(IndividualHistory individual, Position position, double ageSeconds, int? homeSettlementId) => new
    {
        individual.Id,
        individual.DisplayName,
        individual.Species,
        isAlive = individual.Death is null,
        individual.BirthSimulatedSeconds,
        individual.BirthPosition,
        individual.Origin,
        individual.SpawnerId,
        parentIds = individual.ParentageKnown ? individual.ParentIds : null,
        ageSeconds,
        position,
        homeSettlementId,
        simulatedSeconds = individual.Death?.SimulatedSeconds,
        cause = individual.Death?.Cause,
        individual.Lifetime,
        individual.Diagnostics,
        individual.Death
    };

    public static object Lifecycle(IndividualLifecycleRecord record)
    {
        var individual = record.Individual;
        if (individual.Death is { } death)
            return Biography(individual, death.Position, death.AgeSeconds, death.HomeSettlementId);
        return new
        {
            individual.Id, individual.DisplayName, individual.Species, record.SimulatedSeconds, position = individual.BirthPosition,
            individual.BirthPosition, individual.Origin, individual.SpawnerId,
            parentIds = individual.ParentageKnown ? individual.ParentIds : null
        };
    }
}

internal sealed partial class ExperimentHost
{
    // Forever keeps the full profile in its journal. This list holds only the unpublished suffix.
    // Lab has no journal and keeps the profiles for its current disposable session.
    private readonly Dictionary<int, (long Sequence, IndividualHistory Profile, DeceasedIndividual Summary)> pendingDeaths = [];
    private long labLifeSequence;

    public JsonElement? ReadIndividual(int id)
    {
        lock (gate)
        {
            var world = session.Simulation;
            if (world.InspectIndividual(id) is { } living && world.Animals.FirstOrDefault(animal => animal.Id == id) is { } animal)
                return JsonSerializer.SerializeToElement(
                    IndividualPayload.Biography(living, animal.Position, animal.AgeSeconds, animal.HomeSettlementId),
                    IndividualPayload.JsonOptions);
            if (pendingDeaths.TryGetValue(id, out var pending) && pending.Profile.Death is { } death)
                return JsonSerializer.SerializeToElement(
                    IndividualPayload.Biography(pending.Profile, death.Position, death.AgeSeconds, death.HomeSettlementId),
                    IndividualPayload.JsonOptions);
        }
        return timeline?.ReadDeath(id);
    }

    public IndividualRegistryPage SearchIndividuals(string? search, long? before, int limit)
    {
        lock (gate)
        {
            search = search?.Trim();
            var upper = before ?? long.MaxValue;
            var published = timeline?.PublishedCursor.Sequence ?? 0;
            var matches = pendingDeaths.Values
                .Where(entry => entry.Sequence > published && entry.Sequence < upper && TimelineHistory.MatchesDeath(entry.Summary, search))
                .OrderByDescending(entry => entry.Sequence).Take(limit + 1).Select(entry => (entry.Sequence, entry.Summary)).ToList();
            if (matches.Count <= limit && timeline is not null)
                matches.AddRange(timeline.SearchDeaths(search, Math.Min(upper, published + 1), limit + 1 - matches.Count));
            return new(matches.Take(limit).Select(entry => entry.Summary).ToArray(),
                matches.Count > limit ? matches[limit - 1].Sequence : null);
        }
    }

    private void RecordLifecycle(EcosystemSimulation world)
    {
        foreach (var milestone in world.DrainRecoveryEvents())
            if (timeline is not null)
                pendingHistory.Add(timeline.Record(++historySequence, milestone.Tick, milestone.SimulatedSeconds, "event",
                    milestone.Type, milestone, payloadOptions: IndividualPayload.JsonOptions));
        foreach (var milestone in world.DrainAgricultureEvents())
            if (timeline is not null)
                pendingHistory.Add(timeline.Record(++historySequence, milestone.Tick, milestone.SimulatedSeconds, "event",
                    milestone.Type, milestone, payloadOptions: IndividualPayload.JsonOptions));
        foreach (var milestone in world.DrainBuilderEvents())
            if (timeline is not null)
                pendingHistory.Add(timeline.Record(++historySequence, milestone.Tick, milestone.SimulatedSeconds, "event",
                    milestone.Type, milestone, payloadOptions: IndividualPayload.JsonOptions));
        foreach (var record in world.DrainLifecycleRecords())
        {
            var sequence = timeline is null ? ++labLifeSequence : ++historySequence;
            if (timeline is not null)
                pendingHistory.Add(timeline.Record(sequence, record.Tick, record.SimulatedSeconds, "lifecycle",
                    record.Type, IndividualPayload.Lifecycle(record), payloadOptions: IndividualPayload.JsonOptions));
            if (record.Individual is { Death: { } death } profile)
                pendingDeaths.Add(profile.Id, (sequence, profile,
                    new(profile.Id, profile.Species, record.SimulatedSeconds, death.Cause.ToString(), death.AgeSeconds, profile.DisplayName)));
        }
    }
}
