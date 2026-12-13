using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

internal sealed record DeceasedIndividual(int Id, string Species, double SimulatedSeconds, string Cause, double AgeSeconds, string? DisplayName = null);
internal sealed record IndividualRegistryPage(IReadOnlyList<DeceasedIndividual> Individuals, long? NextBefore);

internal sealed record HistoryCursor(Guid TimelineId, long Sequence);

internal sealed record HistoryRecord(
    int SchemaVersion, Guid WorldId, Guid TimelineId, long Sequence, long Tick, double SimulatedSeconds,
    DateTimeOffset AtUtc, string Category, string Type, JsonElement Payload, string? Description);

internal sealed record HistoryPage(Guid TimelineId, IReadOnlyList<HistoryRecord> Records, HistoryCursor? NextCursor);

internal sealed class HistoryDivergedException(HistoryCursor cursor, Guid activeTimelineId) :
    InvalidOperationException($"History cursor {cursor.TimelineId}:{cursor.Sequence} is outside the visible lineage of {activeTimelineId}.");

internal sealed class TimelineHistory
{
    private const int SchemaVersion = 1;
    private const int RecentCapacity = 200;
    private const int IndexStride = 256;
    private const int MaxRecordBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };
    private static readonly byte[] Newline = [(byte)'\n'];

    private sealed record Descriptor(int SchemaVersion, Guid WorldId, Guid TimelineId, HistoryCursor? Parent)
    {
        [JsonIgnore] public long BaseSequence => Parent?.Sequence ?? 0;
    }

    private sealed record Location(long Offset, long PreviousSequence, long PreviousTick, double PreviousSeconds);
    private sealed record Segment(Descriptor Descriptor, Location End, Location[] Index);
    private sealed record View(Segment Active, HistoryRecord[] Recent);
    private sealed record DeathLocation(DeceasedIndividual Summary, Descriptor Descriptor, Location Previous, long Sequence);

    private readonly string directory;
    private readonly Guid worldId;
    private readonly Segment[] ancestors;
    private readonly object registryGate = new();
    private readonly Dictionary<int, DeathLocation> deathsById = [];
    private readonly List<DeathLocation> deaths = [];
    private View view;
    private HistoryRecord[]? capturedTail;

    // Pin the published byte boundary. A save may already have published part of
    // the host's queue while it waits to reacquire the simulation lock.
    public TimelineHistory CaptureForAggregation(IEnumerable<HistoryRecord> pending)
    {
        var current = Volatile.Read(ref view);
        return new(directory, worldId, ancestors, current.Active, current.Recent)
        {
            capturedTail = pending.Where(r => r.Sequence > current.Active.End.PreviousSequence).ToArray()
        };
    }

    private TimelineHistory(string directory, Guid worldId, Segment[] ancestors, Segment active, HistoryRecord[] recent,
        IEnumerable<DeathLocation>? indexedDeaths = null)
    {
        this.directory = directory;
        this.worldId = worldId;
        this.ancestors = ancestors;
        view = new(active, recent);
        if (indexedDeaths is not null) IndexDeaths(indexedDeaths);
    }

    public Guid TimelineId => Volatile.Read(ref view).Active.Descriptor.TimelineId;
    public long PublishedTick => Volatile.Read(ref view).Active.End.PreviousTick;
    public double PublishedSimulatedSeconds => Volatile.Read(ref view).Active.End.PreviousSeconds;
    public HistoryCursor PublishedCursor
    {
        get
        {
            var active = Volatile.Read(ref view).Active;
            return new(active.Descriptor.TimelineId, active.End.PreviousSequence);
        }
    }

    public static TimelineHistory Create(string historyDirectory, Guid worldId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(historyDirectory);
        if (worldId == Guid.Empty) throw new ArgumentException("World identity is required.", nameof(worldId));
        Directory.CreateDirectory(historyDirectory);
        var active = CreateSegment(historyDirectory, worldId, null, new(0, 0, 0, 0));
        return new(historyDirectory, worldId, [], active, []);
    }

    public static TimelineHistory Restore(string historyDirectory, Guid worldId, HistoryCursor savedCursor,
        bool allowFork = true, long? maxTick = null, double? maxSimulatedSeconds = null)
    {
        if (worldId == Guid.Empty || savedCursor is null || savedCursor.TimelineId == Guid.Empty || savedCursor.Sequence < 0)
            throw new InvalidDataException("Invalid saved history cursor or world identity.");

        var lineage = new Stack<(Descriptor Descriptor, long LastSequence)>();
        var visited = new HashSet<Guid>();
        for (HistoryCursor? cursor = savedCursor; cursor is not null;)
        {
            if (!visited.Add(cursor.TimelineId)) throw new InvalidDataException("Cycle in history timeline ancestry.");
            var descriptor = ReadDescriptor(historyDirectory, worldId, cursor);
            lineage.Push((descriptor, cursor.Sequence));
            cursor = descriptor.Parent;
        }

        var recent = new Queue<HistoryRecord>(RecentCapacity);
        var deaths = new List<DeathLocation>();
        var segments = new List<Segment>();
        var lastPosition = new Location(0, 0, 0, 0);
        var suffix = false;
        while (lineage.TryPop(out var branch))
        {
            var start = lastPosition with { Offset = 0 };
            var scanned = ScanSegment(historyDirectory, branch.Descriptor, start, branch.LastSequence, recent, deaths);
            segments.Add(scanned.Segment);
            lastPosition = scanned.Segment.End;
            suffix = scanned.HasSuffix;
        }

        if (lastPosition.PreviousTick > maxTick || lastPosition.PreviousSeconds > maxSimulatedSeconds)
            throw new InvalidDataException("The saved history cursor is newer than the world checkpoint boundary.");

        var latest = segments[^1];
        if (allowFork && suffix)
            latest = CreateSegment(historyDirectory, worldId, savedCursor, lastPosition);
        else
            segments.RemoveAt(segments.Count - 1);
        return new(historyDirectory, worldId, segments.ToArray(), latest, recent.ToArray(), deaths);
    }

    public HistoryRecord Record(long sequence, long tick, double simulatedSeconds, string category, string type,
        object payload, string? description = null, JsonSerializerOptions? payloadOptions = null) =>
        new(SchemaVersion, worldId, TimelineId, sequence, tick, simulatedSeconds, DateTimeOffset.UtcNow, category, type,
            JsonSerializer.SerializeToElement(payload, payloadOptions ?? JsonOptions), description);

    // The host serializes writers. Readers see only the prefix published after the complete batch has flushed.
    public async Task AppendAsync(HistoryRecord[] records)
    {
        if (capturedTail is not null) throw new InvalidOperationException("Read-only journal capture.");
        if (records.Length == 0) return;
        var current = Volatile.Read(ref view);
        var active = current.Active;
        var publishedSequence = active.End.PreviousSequence;
        if (records[0].Sequence <= active.Descriptor.BaseSequence)
            throw new InvalidDataException("History append overlaps the inherited prefix.");
        for (var index = 1; index < records.Length; index++)
            if (records[index].Sequence != records[index - 1].Sequence + 1)
                throw new InvalidDataException("History append sequence must be contiguous.");

        // After a snapshot write failure the same records may be sent again.
        var existingCount = Array.FindIndex(records, record => record.Sequence > publishedSequence);
        if (existingCount < 0) existingCount = records.Length;
        if (existingCount > 0) VerifyRepeatedRecords(active, records, existingCount);
        if (existingCount == records.Length) return;
        for (var index = existingCount; index < records.Length; index++)
        {
            var previous = index == existingCount ? active.End : PositionAfter(records[index - 1], 0);
            ValidateRecord(active.Descriptor, previous, records[index]);
        }

        var newIndex = new List<Location>();
        var newDeaths = new List<DeathLocation>();
        var recent = new Queue<HistoryRecord>(current.Recent);
        var end = active.End;
        await using (var stream = new FileStream(LogPath(directory, TimelineId), FileMode.Open, FileAccess.Write,
            FileShare.Read, bufferSize: 1, FileOptions.Asynchronous))
        {
            if (stream.Length != active.End.Offset)
                throw new IOException("The history timeline has an unpublished suffix. Restore the last world checkpoint to continue on a new timeline.");
            stream.Position = active.End.Offset;
            try
            {
                for (var index = existingCount; index < records.Length; index++)
                {
                    var record = records[index];
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(record, JsonOptions);
                    if (bytes.Length > MaxRecordBytes) throw new InvalidDataException("History record exceeds the maximum record size.");
                    AddDeathLocation(newDeaths, active.Descriptor, end, record);
                    await stream.WriteAsync(bytes);
                    await stream.WriteAsync(Newline);
                    end = PositionAfter(record, stream.Position);
                    if ((end.PreviousSequence - active.Descriptor.BaseSequence) % IndexStride == 0) newIndex.Add(end);
                    RememberEvent(recent, record);
                }
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);
            }
            catch (Exception appendError) when (appendError is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                try
                {
                    // This writer opened the published prefix at its exact length and holds exclusive write access.
                    stream.SetLength(active.End.Offset);
                    stream.Flush(flushToDisk: true);
                }
                catch (Exception rollbackError) when (rollbackError is IOException or UnauthorizedAccessException)
                {
                    throw new IOException("The history append failed and its unpublished bytes could not be rolled back. Restore the last world checkpoint to continue on a new timeline.",
                        new AggregateException(appendError, rollbackError));
                }
                throw;
            }
        }
        var indices = newIndex.Count == 0 ? active.Index : active.Index.Concat(newIndex).ToArray();
        lock (registryGate)
        {
            IndexDeaths(newDeaths);
            Volatile.Write(ref view, new(active with { End = end, Index = indices }, recent.ToArray()));
        }
    }

    public JsonElement? ReadDeath(int id)
    {
        DeathLocation? location;
        lock (registryGate) deathsById.TryGetValue(id, out location);
        if (location is null) return null;
        using var stream = OpenRead(LogPath(directory, location.Descriptor.TimelineId));
        stream.Position = location.Previous.Offset;
        return ReadRecord(location.Descriptor, new LineReader(stream, stream.Position), location.Previous).Payload;
    }

    public (long Sequence, DeceasedIndividual Summary)[] SearchDeaths(string? search, long before, int limit)
    {
        lock (registryGate)
        {
            if (int.TryParse(search, out var id))
                return deathsById.TryGetValue(id, out var match) && match.Sequence < before
                    ? [(match.Sequence, match.Summary)] : [];
            var matches = new List<(long, DeceasedIndividual)>(limit);
            var index = deaths.BinarySearch(new(default!, default!, default!, before), DeathSequenceComparer.Instance);
            index = (index < 0 ? ~index : index) - 1;
            for (; index >= 0 && matches.Count < limit; index--)
            {
                var location = deaths[index];
                if (MatchesDeath(location.Summary, search)) matches.Add((location.Sequence, location.Summary));
            }
            return matches.ToArray();
        }
    }

    public static bool MatchesDeath(DeceasedIndividual individual, string? search) =>
        string.IsNullOrEmpty(search) || (int.TryParse(search, out var id) ? individual.Id == id :
            (individual.DisplayName?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
            individual.Species.Contains(search, StringComparison.OrdinalIgnoreCase) ||
            individual.Cause.Contains(search, StringComparison.OrdinalIgnoreCase));

    private sealed class DeathSequenceComparer : IComparer<DeathLocation>
    {
        public static readonly DeathSequenceComparer Instance = new();
        public int Compare(DeathLocation? x, DeathLocation? y) => x!.Sequence.CompareTo(y!.Sequence);
    }

    private void IndexDeaths(IEnumerable<DeathLocation> locations)
    {
        foreach (var location in locations)
        {
            deaths.Add(location);
            deathsById[location.Summary.Id] = location;
        }
    }

    private static void AddDeathLocation(List<DeathLocation> locations, Descriptor descriptor, Location previous, HistoryRecord record)
    {
        if (record is not { Category: "lifecycle", Type: "Death" }) return;
        var payload = record.Payload;
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty("id", out var id) ||
            id.ValueKind != JsonValueKind.Number || !id.TryGetInt32(out var individualId) || individualId <= 0 ||
            !payload.TryGetProperty("species", out var species) || species.ValueKind != JsonValueKind.String ||
            !payload.TryGetProperty("death", out var death) || death.ValueKind != JsonValueKind.Object ||
            !death.TryGetProperty("cause", out var cause) || cause.ValueKind != JsonValueKind.String ||
            !death.TryGetProperty("ageSeconds", out var age) || age.ValueKind != JsonValueKind.Number ||
            !age.TryGetDouble(out var ageSeconds) || !double.IsFinite(ageSeconds) || ageSeconds < 0)
            throw new InvalidDataException($"Invalid individual death at history sequence {record.Sequence}.");
        locations.Add(new(new(individualId, species.GetString()!, record.SimulatedSeconds, cause.GetString()!, ageSeconds,
            payload.TryGetProperty("displayName", out var name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null),
            descriptor, previous, record.Sequence));
    }

    public IReadOnlyList<HistoryRecord> RecentEvents(int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        return Volatile.Read(ref view).Recent.TakeLast(limit).ToArray();
    }

    public HistoryPage Query(string? category, double? from, double? to, HistoryCursor? after, int limit)
    {
        if (category is not (null or "event" or "metric" or "lifecycle"))
            throw new ArgumentException("History category must be event, metric or lifecycle.", nameof(category));
        if (from is double start && (!double.IsFinite(start) || start < 0) ||
            to is double finish && (!double.IsFinite(finish) || finish < 0) || from > to)
            throw new ArgumentException("Invalid simulated time range.");
        if (limit is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(limit), "History page limit must be between 1 and 1000.");

        var active = Volatile.Read(ref view).Active;
        var visible = ancestors.Append(active).ToArray();
        var lastSequence = after?.Sequence ?? 0;
        if (after is not null && !visible.Any(segment => segment.Descriptor.TimelineId == after.TimelineId &&
            segment.Descriptor.BaseSequence <= lastSequence && lastSequence <= segment.End.PreviousSequence) &&
            !(after.TimelineId == TimelineId && capturedTail is { Length: > 0 } &&
              lastSequence > PublishedCursor.Sequence && lastSequence <= capturedTail[^1].Sequence))
            throw new HistoryDivergedException(after, active.Descriptor.TimelineId);

        var matches = new List<HistoryRecord>(limit);
        foreach (var segment in visible)
        {
            if (segment.End.PreviousSequence <= lastSequence || segment.End.PreviousSeconds < from) continue;
            var anchor = FindAnchor(segment, lastSequence, from);
            foreach (var record in ReadSegment(segment, anchor))
            {
                if (record.SimulatedSeconds > to) return Page();
                if (record.Sequence <= lastSequence || record.SimulatedSeconds < from ||
                    category is not null && record.Category != category) continue;
                matches.Add(record);
                if (matches.Count == limit) return Page();
            }
        }
        foreach (var record in capturedTail ?? [])
        {
            if (record.Sequence <= lastSequence || record.SimulatedSeconds < from || record.SimulatedSeconds > to ||
                category is not null && record.Category != category) continue;
            matches.Add(record);
            if (matches.Count == limit) break;
        }
        return Page();

        HistoryPage Page()
        {
            var last = matches.Count == 0 ? null : matches[^1];
            return new(active.Descriptor.TimelineId, matches, last is null ? null : new(last.TimelineId, last.Sequence));
        }
    }

    public HistoryRecord? LatestAtOrBefore(string? category, double seconds, string? type = null)
    {
        if (capturedTail?.LastOrDefault(r => r.SimulatedSeconds <= seconds &&
            (category is null || r.Category == category) && (type is null || r.Type == type)) is { } pending)
            return pending;
        foreach (var segment in ancestors.Append(Volatile.Read(ref view).Active).Reverse())
        {
            if (segment.End.PreviousSequence <= segment.Descriptor.BaseSequence) continue;
            var anchor = FindAnchor(segment, segment.Descriptor.BaseSequence, seconds);
            var position = Array.IndexOf(segment.Index, anchor);
            var upper = segment.End.PreviousSequence;
            for (; position >= 0; position--)
            {
                HistoryRecord? result = null;
                foreach (var record in ReadSegment(segment, segment.Index[position]))
                {
                    if (record.Sequence > upper || record.SimulatedSeconds > seconds) break;
                    if ((category is null || record.Category == category) && (type is null || record.Type == type))
                        result = record;
                }
                if (result is not null) return result;
                upper = segment.Index[position].PreviousSequence;
            }
        }
        return null;
    }

    private static Segment CreateSegment(string directory, Guid worldId, HistoryCursor? parent, Location inherited)
    {
        var descriptor = new Descriptor(SchemaVersion, worldId, Guid.NewGuid(), parent);
        using (var log = new FileStream(LogPath(directory, descriptor.TimelineId), FileMode.CreateNew, FileAccess.Write))
            log.Flush(flushToDisk: true);
        using (var file = new FileStream(DescriptorPath(directory, descriptor.TimelineId), FileMode.CreateNew, FileAccess.Write))
        {
            JsonSerializer.Serialize(file, descriptor, JsonOptions);
            file.Flush(flushToDisk: true);
        }
        var start = inherited with { Offset = 0 };
        return new(descriptor, start, [start]);
    }

    private static Descriptor ReadDescriptor(string directory, Guid worldId, HistoryCursor cursor)
    {
        using var stream = OpenRead(DescriptorPath(directory, cursor.TimelineId));
        var descriptor = JsonSerializer.Deserialize<Descriptor>(stream, JsonOptions);
        if (descriptor is null || descriptor.SchemaVersion != SchemaVersion || descriptor.WorldId != worldId ||
            descriptor.TimelineId != cursor.TimelineId || descriptor.BaseSequence > cursor.Sequence ||
            descriptor.Parent is { } parent && (parent.TimelineId == Guid.Empty || parent.Sequence < 0))
            throw new InvalidDataException($"Invalid metadata for history timeline {cursor.TimelineId}.");
        return descriptor;
    }

    private static (Segment Segment, bool HasSuffix) ScanSegment(string directory, Descriptor descriptor,
        Location start, long lastSequence, Queue<HistoryRecord> recent, List<DeathLocation> deaths)
    {
        using var stream = OpenRead(LogPath(directory, descriptor.TimelineId));
        var reader = new LineReader(stream, start.Offset);
        var index = new List<Location> { start };
        var location = start;
        while (location.PreviousSequence < lastSequence)
        {
            var record = ReadRecord(descriptor, reader, location);
            AddDeathLocation(deaths, descriptor, location, record);
            location = PositionAfter(record, reader.Offset);
            if ((record.Sequence - descriptor.BaseSequence) % IndexStride == 0) index.Add(location);
            RememberEvent(recent, record);
        }
        return (new(descriptor, location, index.ToArray()), stream.Length > location.Offset);
    }

    private IEnumerable<HistoryRecord> ReadSegment(Segment segment, Location start)
    {
        using var stream = OpenRead(LogPath(directory, segment.Descriptor.TimelineId));
        if (stream.Length < segment.End.Offset)
            throw new InvalidDataException($"History timeline {segment.Descriptor.TimelineId} is shorter than its published cursor.");
        stream.Position = start.Offset;
        var reader = new LineReader(stream, start.Offset);
        while (start.PreviousSequence < segment.End.PreviousSequence)
        {
            var record = ReadRecord(segment.Descriptor, reader, start);
            start = PositionAfter(record, reader.Offset);
            yield return record;
        }
    }

    private void VerifyRepeatedRecords(Segment active, HistoryRecord[] records, int count)
    {
        var firstSequence = records[0].Sequence;
        var anchor = FindAnchor(active, firstSequence - 1, null);
        using var published = ReadSegment(active, anchor).Where(record => record.Sequence >= firstSequence).GetEnumerator();
        for (var index = 0; index < count; index++)
        {
            var retry = records[index];
            if (!published.MoveNext() || (published.Current with { Payload = default }) != (retry with { Payload = default }) ||
                !JsonElement.DeepEquals(published.Current.Payload, retry.Payload))
                throw new InvalidDataException($"History retry differs at sequence {retry.Sequence}.");
        }
    }

    private static Location FindAnchor(Segment segment, long after, double? from)
    {
        var low = 0;
        var high = segment.Index.Length;
        while (low + 1 < high)
        {
            var next = low + (high - low) / 2;
            var location = segment.Index[next];
            if (location.PreviousSequence <= after || location.PreviousSeconds < from) low = next;
            else high = next;
        }
        return segment.Index[low];
    }

    private static HistoryRecord ReadRecord(Descriptor descriptor, LineReader reader, Location previous)
    {
        var line = reader.ReadLine();
        if (line.IsEmpty)
            throw new InvalidDataException($"History timeline {descriptor.TimelineId} is missing a complete record at sequence {previous.PreviousSequence + 1}.");
        var record = JsonSerializer.Deserialize<HistoryRecord>(line.Span, JsonOptions) ??
            throw new InvalidDataException($"Empty record in history timeline {descriptor.TimelineId}.");
        ValidateRecord(descriptor, previous, record);
        return record;
    }

    private static void ValidateRecord(Descriptor descriptor, Location previous, HistoryRecord record)
    {
        if (record.SchemaVersion != SchemaVersion || record.WorldId != descriptor.WorldId ||
            record.TimelineId != descriptor.TimelineId || previous.PreviousSequence == long.MaxValue ||
            record.Sequence != previous.PreviousSequence + 1 || record.Tick < previous.PreviousTick ||
            !double.IsFinite(record.SimulatedSeconds) || record.SimulatedSeconds < previous.PreviousSeconds ||
            record.AtUtc == default || record.AtUtc.Offset != TimeSpan.Zero || record.Category is not ("event" or "metric" or "lifecycle") ||
            string.IsNullOrWhiteSpace(record.Type) || record.Payload.ValueKind == JsonValueKind.Undefined)
            throw new InvalidDataException($"Invalid record at sequence {record.Sequence} in history timeline {descriptor.TimelineId}.");
    }

    private static Location PositionAfter(HistoryRecord record, long offset) =>
        new(offset, record.Sequence, record.Tick, record.SimulatedSeconds);

    private static void RememberEvent(Queue<HistoryRecord> recent, HistoryRecord record)
    {
        if (record.Category != "event") return;
        if (recent.Count == RecentCapacity) recent.Dequeue();
        recent.Enqueue(record);
    }

    private static FileStream OpenRead(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize: 65536, FileOptions.SequentialScan);

    private static string LogPath(string directory, Guid timelineId) => Path.Combine(directory, $"{timelineId:N}.jsonl");
    private static string DescriptorPath(string directory, Guid timelineId) => Path.Combine(directory, $"{timelineId:N}.json");

    // A JSON object followed by EOF is still unpublished unless its newline was written.
    private sealed class LineReader(Stream stream, long offset)
    {
        private readonly byte[] buffer = new byte[16384];
        private readonly ArrayBufferWriter<byte> line = new();
        private int index;
        private int length;

        public long Offset { get; private set; } = offset;

        public ReadOnlyMemory<byte> ReadLine()
        {
            line.Clear();
            while (true)
            {
                if (index == length)
                {
                    length = stream.Read(buffer);
                    index = 0;
                    if (length == 0) return ReadOnlyMemory<byte>.Empty;
                }
                var remainder = buffer.AsSpan(index, length - index);
                var newline = remainder.IndexOf((byte)'\n');
                var content = newline < 0 ? remainder : remainder[..newline];
                if (line.WrittenCount + content.Length > MaxRecordBytes)
                    throw new InvalidDataException("History record exceeds the maximum record size.");
                line.Write(content);
                var consumed = content.Length + (newline < 0 ? 0 : 1);
                index += consumed;
                Offset += consumed;
                if (newline >= 0) return line.WrittenMemory;
            }
        }
    }
}
