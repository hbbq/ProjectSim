using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed class HistorianArchive
{
    private sealed record Entry(string Path, HistorianReportSummary Summary);

    private static readonly Regex FileNamePattern = new(
        @"\A(?<id>[a-f0-9]{64})(?:\.r(?<revision>[1-9][0-9]*))?\.json\z",
        RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions JsonOptions = new(HistorianJson.Options)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true
    };

    private readonly string reportDirectory;
    private readonly HistorianWorld world;
    private readonly Dictionary<string, SortedDictionary<int, Entry>> revisions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HistorianReportSummary> latest = new(StringComparer.Ordinal);

    public HistorianArchive(string reportDirectory, HistorianWorld world)
    {
        this.reportDirectory = reportDirectory;
        this.world = world;
    }

    public IReadOnlyDictionary<string, HistorianReportSummary> Latest => latest;

    public void Initialize(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(reportDirectory);
        var loaded = new Dictionary<string, SortedDictionary<int, Entry>>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(reportDirectory, "*.json"))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var match = FileNamePattern.Match(Path.GetFileName(path));
            if (!match.Success) throw new InvalidDataException("A chronicle report filename is invalid.");
            var id = match.Groups["id"].Value;
            var revision = 1;
            if (match.Groups["revision"].Success &&
                (!int.TryParse(match.Groups["revision"].Value, NumberStyles.None, CultureInfo.InvariantCulture,
                    out revision) || revision < 2))
                throw new InvalidDataException("A chronicle revision filename is invalid.");
            var report = ReadFile(path);
            Validate(report, id, revision);
            if (!loaded.TryGetValue(id, out var reportRevisions))
            {
                reportRevisions = [];
                loaded.Add(id, reportRevisions);
            }
            if (!reportRevisions.TryAdd(revision, new(path, HistorianReportSummary.From(report))))
                throw new InvalidDataException("A chronicle report revision is duplicated.");
        }

        foreach (var reportRevisions in loaded.Values)
        {
            var expected = 1;
            foreach (var revision in reportRevisions.Keys)
                if (revision != expected++)
                    throw new InvalidDataException("A chronicle report revision is missing.");
        }

        revisions.Clear();
        latest.Clear();
        foreach (var entry in loaded)
        {
            revisions.Add(entry.Key, entry.Value);
            latest.Add(entry.Key, entry.Value.Last().Value.Summary);
        }
    }

    // Export reads an immutable, previously indexed revision outside the scheduler lock.
    internal HistorianReport ReadPublished(string id, int revision)
    {
        var name = revision == 1 ? id + ".json" : $"{id}.r{revision.ToString(CultureInfo.InvariantCulture)}.json";
        var path = Path.Combine(reportDirectory, name);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Expected a regular report file.");
        var report = ReadFile(path);
        Validate(report, id, revision);
        return report;
    }

    public HistorianReport? Read(string id, int? revision = null)
    {
        if (!revisions.TryGetValue(id, out var reportRevisions)) return null;
        var selected = revision ?? reportRevisions.Last().Key;
        if (!reportRevisions.TryGetValue(selected, out var entry)) return null;
        var report = ReadFile(entry.Path);
        Validate(report, id, selected);
        return report;
    }

    public HistorianReportSummary[] Revisions(string id) =>
        revisions.TryGetValue(id, out var reportRevisions)
            ? reportRevisions.Reverse().Select(entry => entry.Value.Summary).ToArray()
            : [];

    public void Write(HistorianReport report)
    {
        var next = latest.TryGetValue(report.Id, out var previous) ? checked(previous.Revision + 1) : 1;
        Validate(report, report.Id, next);
        var name = next == 1 ? report.Id + ".json" : $"{report.Id}.r{next.ToString(CultureInfo.InvariantCulture)}.json";
        var destination = Path.Combine(reportDirectory, name);
        var stage = Path.Combine(reportDirectory, name + "." + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var file = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, report, JsonOptions);
                file.Flush(flushToDisk: true);
            }
            // Publishing a revision must never replace a previously published file.
            File.Move(stage, destination, overwrite: false);
        }
        finally
        {
            if (File.Exists(stage)) File.Delete(stage);
        }

        var summary = HistorianReportSummary.From(report);
        if (!revisions.TryGetValue(report.Id, out var reportRevisions))
        {
            reportRevisions = [];
            revisions.Add(report.Id, reportRevisions);
        }
        reportRevisions.Add(next, new(destination, summary));
        latest[report.Id] = summary;
    }

    private void Validate(HistorianReport report, string id, int revision)
    {
        if (report.WorldId != world.WorldId || report.TimelineId != world.TimelineId ||
            report.Id != id || report.Revision != revision || revision < 1 ||
            report.Level is not ("period" or "daily" or "weekly" or "monthly") ||
            !double.IsFinite(report.Start) || !double.IsFinite(report.End) ||
            report.Start < 0 || report.End <= report.Start ||
            report.Narrative is null || report.Evidence is null || report.Sources is null || report.Coverage is null)
            throw new InvalidDataException("A chronicle report identity, period or revision is invalid.");

        var key = FormattableString.Invariant(
            $"{world.WorldId:N}/{world.TimelineId:N}/{report.Level}/{report.Start:R}/{report.End:R}");
        var expectedId = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        if (!string.Equals(id, expectedId, StringComparison.Ordinal))
            throw new InvalidDataException("A chronicle report identity does not match its period.");

        foreach (var source in report.Sources)
            if (source.Revision < 1 || source.Id.Length != 64 || source.Id.Any(character =>
                    character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')) ||
                !double.IsFinite(source.Start) || !double.IsFinite(source.End) ||
                source.Start < report.Start && !HistorianPeriod.SameBoundary(source.Start, report.Start) ||
                source.End > report.End && !HistorianPeriod.SameBoundary(source.End, report.End) ||
                source.Start >= source.End)
                throw new InvalidDataException("A chronicle source report reference is invalid.");
        if (report.PreviousReport is { } previous)
        {
            var previousKey = FormattableString.Invariant(
                $"{world.WorldId:N}/{world.TimelineId:N}/{previous.Level}/{previous.Start:R}/{previous.End:R}");
            if (previous.Revision < 1 || previous.Level != report.Level ||
                !double.IsFinite(previous.Start) || previous.Start < 0 || !double.IsFinite(previous.End) ||
                previous.Start >= previous.End || !HistorianPeriod.SameBoundary(previous.End, report.Start) ||
                !HistorianPeriod.SameBoundary(previous.End - previous.Start, report.End - report.Start) ||
                previous.Id != Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(previousKey))))
                throw new InvalidDataException("A chronicle preceding report reference is invalid.");
        }
    }

    private static HistorianReport ReadFile(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Chronicle reports must be regular files.");
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return JsonSerializer.Deserialize<HistorianReport>(file, JsonOptions) ??
            throw new InvalidDataException("A chronicle report file is empty.");
    }
}
