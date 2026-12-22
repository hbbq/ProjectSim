using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal sealed class HistorianSettings
{
    public bool Enabled { get; set; } = true;
    public string Language { get; set; } = "Swedish";
    public int PollSeconds { get; set; } = 15;
    public int TimeoutSeconds { get; set; } = 90;
    public int RequestSpacingSeconds { get; set; } = 60;
    public int RetrySeconds { get; set; } = 300;
    public int MaxAttempts { get; set; } = 3;
    public int MaxRequestsPerUtcDay { get; set; } = 80;
    public int BackfillLimit { get; set; } = 4;
    public int MaxInputCharacters { get; set; } = 1_000_000;
    public HistorianLevel Period { get; set; } = new("period", 6, 2400)
    {
        Instructions = "Keep the summary to two sentences. Use at most three observations in total, one question and three short limitations."
    };
    public HistorianLevel Daily { get; set; } = new("daily", 24, 4800);
    public HistorianLevel Weekly { get; set; } = new("weekly", 168, 6000);
    public HistorianLevel Monthly { get; set; } = new("monthly", 720, 7500);
    public Dictionary<string, HistorianPricing> Pricing { get; set; } = new(StringComparer.Ordinal);

    public HistorianLevel[] Levels => [Period, Daily, Weekly, Monthly];

    public void Validate(double daySeconds)
    {
        if (!double.IsFinite(daySeconds) || daySeconds <= 0 || string.IsNullOrWhiteSpace(Language) || PollSeconds is < 1 or > 3600 ||
            TimeoutSeconds is < 1 or > 600 || RequestSpacingSeconds is < 1 or > 86400 ||
            RetrySeconds is < 1 or > 86400 || MaxAttempts is < 1 or > 20 ||
            MaxRequestsPerUtcDay is < 1 or > 10000 || BackfillLimit is < 1 or > 20 ||
            MaxInputCharacters is < 10000 or > 2_000_000)
            throw new InvalidDataException("Invalid historian execution limits or language.");
        foreach (var level in Levels)
        {
            if (level is null || level.IntervalWorldHours is < 1 or > 87600 ||
                string.IsNullOrWhiteSpace(level.Model) || level.MaxOutputTokens is < 256 or > 32000)
                throw new InvalidDataException("Invalid historian level configuration.");
        }
        if (Daily.IntervalWorldHours <= Period.IntervalWorldHours ||
            Weekly.IntervalWorldHours <= Daily.IntervalWorldHours ||
            Monthly.IntervalWorldHours <= Weekly.IntervalWorldHours ||
            Daily.IntervalWorldHours % Period.IntervalWorldHours != 0 ||
            Weekly.IntervalWorldHours % Daily.IntervalWorldHours != 0 ||
            Monthly.IntervalWorldHours % Daily.IntervalWorldHours != 0)
            throw new InvalidDataException("Historian intervals must form complete aligned dependency periods.");
    }
}

internal sealed class HistorianLevel(string id, int intervalWorldHours, int maxOutputTokens)
{
    public string Id { get; } = id;
    public bool Enabled { get; set; } = true;
    public int IntervalWorldHours { get; set; } = intervalWorldHours;
    public string Model { get; set; } = "gpt-6-luna";
    public string? ReasoningEffort { get; set; } = "none";
    public string Instructions { get; set; } = "";
    public int MaxOutputTokens { get; set; } = maxOutputTokens;
    public bool IncludeMetrics { get; set; } = true;
    public bool IncludeEvents { get; set; } = true;
    public string[] SourceLevels => Id switch
    {
        "period" => [],
        "daily" => ["period"],
        "weekly" => ["daily"],
        "monthly" => ["weekly", "daily"],
        _ => throw new InvalidDataException("Unknown historian report level.")
    };

    public double Interval(double daySeconds) => IntervalWorldHours * (daySeconds / 24);
}

internal sealed record HistorianPricing(decimal InputPerMillion, decimal OutputPerMillion);
internal sealed record HistorianPeriod(string Id, string Level, double Start, double End)
{
    public static HistorianPeriod At(Guid world, Guid timeline, string level, double interval, long index)
    {
        var start = index * interval;
        var end = (index + 1) * interval;
        var key = FormattableString.Invariant($"{world:N}/{timeline:N}/{level}/{start:R}/{end:R}");
        return new(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))), level, start, end);
    }

    public static bool SameBoundary(double left, double right) =>
        Math.Abs(left - right) <= Math.Max(1e-8, Math.Abs(Math.BitIncrement(left) - left) * 2);

    public static long Completed(double persistedSeconds, double interval)
    {
        var count = (long)Math.Floor(persistedSeconds / interval);
        // Use the same multiplication as At when the quotient rounds at a boundary.
        if (count * interval > persistedSeconds) return count - 1;
        return (count + 1) * interval <= persistedSeconds ? count + 1 : count;
    }
}

internal sealed record HistorianSource(string Id, string Level, double Start, double End, int Revision = 1);
internal sealed record HistorianCoverage(string? Level, double Start, double End, string State);
internal sealed record HistorianBlocker(string Id, string Level, double Start, double End, string State,
    DateTimeOffset? RetryAtUtc, string? Error, HistorianBlocker[]? Blockers = null);

internal sealed record HistorianReport(
    string Id, Guid WorldId, Guid TimelineId, string Level, double Start, double End,
    DateTimeOffset? AtUtcStart, DateTimeOffset? AtUtcEnd, DateTimeOffset GeneratedAtUtc, string Model,
    string Language, string? ReasoningEffort, int MaxOutputTokens, string Instructions, bool IncludeMetrics,
    bool IncludeEvents, string[] SourceLevels, int? InputTokens, int? OutputTokens, HistorianNarrative Narrative,
    HistorianEvidence Evidence, HistorianSource[] Sources, HistorianCoverage[] Coverage, int Revision = 1,
    HistorianSource? PreviousReport = null);

internal sealed record HistorianReportSummary(
    string Id, string Level, double Start, double End, DateTimeOffset? AtUtcStart, DateTimeOffset? AtUtcEnd,
    DateTimeOffset GeneratedAtUtc, string Title, string Summary, int Revision = 1,
    HistorianSource[]? Sources = null, HistorianCoverage[]? Coverage = null)
{
    public static HistorianReportSummary From(HistorianReport report) => new(report.Id, report.Level, report.Start,
        report.End, report.AtUtcStart, report.AtUtcEnd, report.GeneratedAtUtc, report.Narrative.Title, report.Narrative.Summary,
        report.Revision, report.Sources, report.Coverage);
}

internal static class HistorianSources
{
    public static HistorianPeriod[] Plan(HistorianPeriod parent, HistorianLevel[] levels, HistorianLevel level,
        double daySeconds, Guid world, Guid timeline)
    {
        if (level.SourceLevels.Length == 0) return [];
        var sourceLevels = level.SourceLevels.Select(id =>
            levels.Single(candidate => candidate.Id == id)).ToArray();
        // Compare world-clock hours as integers so rounded elapsed seconds cannot
        // create a phantom slice at a shared boundary.
        var parentIndex = (long)Math.Round(parent.Start / level.Interval(daySeconds));
        var startHour = checked(parentIndex * level.IntervalWorldHours);
        var endHour = checked(startHour + level.IntervalWorldHours);
        var periods = new List<HistorianPeriod>();
        for (var hour = startHour; hour < endHour;)
        {
            var source = sourceLevels.FirstOrDefault(candidate => hour % candidate.IntervalWorldHours == 0 &&
                candidate.IntervalWorldHours <= endHour - hour);
            if (source is null)
                throw new InvalidDataException("The report interval cannot be covered by aligned dependency periods.");
            periods.Add(HistorianPeriod.At(world, timeline, source.Id, source.Interval(daySeconds), hour / source.IntervalWorldHours));
            hour += source.IntervalWorldHours;
        }
        return periods.ToArray();
    }
}

internal static class HistorianJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static string Number(double number) => number.ToString("R", CultureInfo.InvariantCulture);
}
