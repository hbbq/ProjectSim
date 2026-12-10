using System.Buffers;
using System.Text.Json;
using System.Text.Json.Serialization;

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

    private readonly string directory;
    private readonly Guid worldId;
    private readonly Segment[] ancestors;
    private View view;

    private TimelineHistory(string directory, Guid worldId, Segment[] ancestors, Segment active, HistoryRecord[] recent)
    {
        this.directory = directory;
        this.worldId = worldId;
        this.ancestors = ancestors;
        view = new(active, recent);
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
        var segments = new List<Segment>();
        var lastPosition = new Location(0, 0, 0, 0);
        var suffix = false;
        while (lineage.TryPop(out var branch))
        {
            var start = lastPosition with { Offset = 0 };
            var scanned = ScanSegment(historyDirectory, branch.Descriptor, start, branch.LastSequence, recent);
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
        return new(historyDirectory, worldId, segments.ToArray(), latest, recent.ToArray());
    }

    public HistoryRecord Record(long sequence, long tick, double simulatedSeconds, string category, string type,
        object payload, string? description = null) =>
        new(SchemaVersion, worldId, TimelineId, sequence, tick, simulatedSeconds, DateTimeOffset.UtcNow, category, type,
            JsonSerializer.SerializeToElement(payload, JsonOptions), description);

    // The host serializes writers. Readers see only the prefix published after the complete batch has flushed.
    public async Task AppendAsync(HistoryRecord[] records)
    {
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
        Volatile.Write(ref view, new(active with { End = end, Index = indices }, recent.ToArray()));
    }

    public IReadOnlyList<HistoryRecord> RecentEvents(int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        return Volatile.Read(ref view).Recent.TakeLast(limit).ToArray();
    }

    public HistoryPage Query(string? category, double? from, double? to, HistoryCursor? after, int limit)
    {
        if (category is not (null or "event" or "metric"))
            throw new ArgumentException("History category must be event or metric.", nameof(category));
        if (from is double start && (!double.IsFinite(start) || start < 0) ||
            to is double finish && (!double.IsFinite(finish) || finish < 0) || from > to)
            throw new ArgumentException("Invalid simulated time range.");
        if (limit is < 1 or > 1000) throw new ArgumentOutOfRangeException(nameof(limit), "History page limit must be between 1 and 1000.");

        var active = Volatile.Read(ref view).Active;
        var visible = ancestors.Append(active).ToArray();
        var lastSequence = after?.Sequence ?? 0;
        if (after is not null && !visible.Any(segment => segment.Descriptor.TimelineId == after.TimelineId &&
            segment.Descriptor.BaseSequence <= lastSequence && lastSequence <= segment.End.PreviousSequence))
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
        return Page();

        HistoryPage Page()
        {
            var last = matches.Count == 0 ? null : matches[^1];
            return new(active.Descriptor.TimelineId, matches, last is null ? null : new(last.TimelineId, last.Sequence));
        }
    }

    public HistoryRecord? LatestAtOrBefore(string? category, double seconds, string? type = null)
    {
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
        Location start, long lastSequence, Queue<HistoryRecord> recent)
    {
        using var stream = OpenRead(LogPath(directory, descriptor.TimelineId));
        var reader = new LineReader(stream, start.Offset);
        var index = new List<Location> { start };
        var location = start;
        while (location.PreviousSequence < lastSequence)
        {
            var record = ReadRecord(descriptor, reader, location);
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
            record.AtUtc == default || record.AtUtc.Offset != TimeSpan.Zero || record.Category is not ("event" or "metric") ||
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
