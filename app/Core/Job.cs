using System.Globalization;
using System.Text;
using System.Text.Json;

namespace ProjectTracker.Core;

public enum JobStatus { NeedsYou, Stuck, Quiet, Working, Held, Done, Stopped }
public enum JobSource { GitHub, ByHand, Frames, Pc }

public sealed record JobStep(string Name, DateTimeOffset? Finished);
public sealed record Wait(DateTimeOffset From, DateTimeOffset? To);

/// <summary>One job as its file describes it. All times are UTC.</summary>
public sealed class Job
{
    public required string Key { get; init; }
    public JobSource Source { get; init; } = JobSource.GitHub;
    public string Project { get; init; } = "";
    public string Name { get; init; } = "";
    public string Chat { get; init; } = "";
    /// <summary>Work in a folder that has no repo of its own, such as tools or test output for some other job.</summary>
    public bool Helper { get; init; }
    /// <summary>For a changing folder: when its newest file was saved.</summary>
    public DateTimeOffset? Changed { get; init; }
    public string Kind { get; init; } = "";
    public string State { get; init; } = "working";
    public IReadOnlyList<JobStep> Steps { get; init; } = [];
    public int CurrentStep { get; init; } = 1;
    public string Note { get; init; } = "";
    public DateTimeOffset Started { get; init; }
    public DateTimeOffset Updated { get; init; }
    public DateTimeOffset? Finished { get; init; }
    public IReadOnlyList<Wait> Waits { get; init; } = [];
    public string? Repo { get; init; }
    public string? Branch { get; init; }
    public double? LeftLow { get; init; }
    public double? LeftHigh { get; init; }
    /// <summary>For work found on this PC: where it happens, and what to say when it has no steps.</summary>
    public string? Folder { get; init; }
    public string Doing { get; init; } = "";

    public bool Ended => State is "done" or "stopped";

    /// <summary>Minutes between two times, leaving out time spent waiting for the person or stuck.</summary>
    public double ActiveMinutes(DateTimeOffset from, DateTimeOffset to)
    {
        if (to <= from) return 0;
        var total = (to - from).TotalMinutes;
        var cursor = from;
        foreach (var w in Waits.OrderBy(w => w.From))
        {
            var a = w.From > cursor ? w.From : cursor;
            var b = w.To is { } end && end < to ? end : to;
            if (b <= a) continue;
            total -= (b - a).TotalMinutes;
            cursor = b;
        }
        return Math.Max(0, total);
    }

    /// <summary>The same job counted from a later start, for work picked up again after it was finished.</summary>
    public Job From(DateTimeOffset start) => Copy(start, Updated);

    /// <summary>A chat sometimes writes an old time in the file it is saving. The save itself shows it is still there.</summary>
    public Job SavedAt(DateTimeOffset? saved) => saved is { } s && !Ended && s > Updated ? Copy(Started, s) : this;

    Job Copy(DateTimeOffset start, DateTimeOffset updated) => new()
    {
        Key = Key, Source = Source, Project = Project, Name = Name, Chat = Chat, Kind = Kind, State = State, Steps = Steps, CurrentStep = CurrentStep, Note = Note, Started = start, Updated = updated < start ? start : updated,
        Finished = Finished, Waits = Waits.Where(w => (w.To ?? DateTimeOffset.MaxValue) > start).ToList(), Repo = Repo, Branch = Branch, LeftLow = LeftLow, LeftHigh = LeftHigh, Folder = Folder, Doing = Doing, Helper = Helper, Changed = Changed,
    };

    public double ActiveTotal(DateTimeOffset now) => ActiveMinutes(Started, Finished ?? now);
}

/// <summary>Reads job files. They come from outside the app, so nothing in them is trusted.</summary>
public static class JobParser
{
    public const int MaxBytes = 256 * 1024;

    public static Job? Parse(string fileName, string text, out string error, JobSource source = JobSource.GitHub)
    {
        error = "";
        try
        {
            if (Encoding.UTF8.GetByteCount(text) > MaxBytes) { error = "The file is too big"; return null; }
            using var doc = JsonDocument.Parse(text.TrimStart('\uFEFF'), new JsonDocumentOptions
            { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 16 });
            var r = doc.RootElement;
            if (r.ValueKind != JsonValueKind.Object) { error = "It is not a job file"; return null; }

            var state = Str(r, "state", 20).ToLowerInvariant().Replace(' ', '_');
            if (state is not ("working" or "needs_me" or "stuck" or "done" or "stopped"))
            { error = state.Length == 0 ? "It has no state" : $"Unknown state \"{state}\""; return null; }

            var started = Time(r, "started") ?? Time(r, "updated");
            if (started is null) { error = "It has no start time"; return null; }
            var updated = Time(r, "updated") ?? started;

            var steps = new List<JobStep>();
            if (r.TryGetProperty("steps", out var st) && st.ValueKind == JsonValueKind.Array)
                foreach (var s in st.EnumerateArray().Take(100))
                {
                    if (s.ValueKind == JsonValueKind.String) steps.Add(new(Clean(s.GetString(), 120), null));
                    else if (s.ValueKind == JsonValueKind.Object) steps.Add(new(Str(s, "name", 120), Time(s, "finished")));
                }

            var current = Num(r, "current_step") is { } c ? (int)Math.Clamp(c, 1, 1000) : steps.Count(s => s.Finished != null) + 1;
            current = Math.Clamp(current, 1, Math.Max(1, steps.Count));

            var waits = new List<Wait>();
            if (r.TryGetProperty("waits", out var wa) && wa.ValueKind == JsonValueKind.Array)
                foreach (var w in wa.EnumerateArray().Take(500))
                    if (w.ValueKind == JsonValueKind.Object && Time(w, "from") is { } from)
                        waits.Add(new(from, Time(w, "to")));
            // An open wait only makes sense while the job is waiting. Otherwise it ended at the last report.
            if (state is not ("needs_me" or "stuck"))
                waits = waits.Select(w => w.To is null ? w with { To = updated } : w).ToList();
            else if (waits.All(w => w.To != null))
                waits.Add(new(updated.Value, null));

            double? low = null, high = null;
            if (r.TryGetProperty("minutes_left", out var ml))
            {
                if (ml.ValueKind == JsonValueKind.Object) { low = Num(ml, "low"); high = Num(ml, "high"); }
                else if (ml.ValueKind == JsonValueKind.Number) low = high = ml.GetDouble();
                if (low > high) (low, high) = (high, low);
                if (low is null || high is null || low < 0 || high <= 0 || high > 60 * 24 * 60) low = high = null;
            }

            var name = fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? fileName[..^5] : fileName;
            var project = Str(r, "project", 80);
            var job = Str(r, "job", 80);
            return new Job
            {
                Key = (source == JobSource.GitHub ? "gh:" : "file:") + name,
                Source = source,
                Project = project.Length > 0 ? project : name,
                Name = job,
                Chat = Str(r, "chat", 100),
                Kind = Str(r, "kind", 20).ToLowerInvariant(),
                State = state,
                Steps = steps,
                CurrentStep = current,
                Note = Str(r, "note", 300),
                Started = started.Value,
                Updated = updated.Value < started.Value ? started.Value : updated.Value,
                Finished = state is "done" or "stopped" ? Time(r, "finished") ?? updated : null,
                Waits = waits,
                Repo = Opt(r, "repo", 140),
                Branch = Opt(r, "branch", 200),
                LeftLow = low,
                LeftHigh = high,
            };
        }
        catch (JsonException) { error = "It is damaged or half written"; return null; }
        catch (Exception e) when (e is InvalidOperationException or FormatException or ArgumentException or OverflowException)
        { error = "It has values that make no sense"; return null; }
    }

    static string Str(JsonElement o, string name, int max) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? Clean(v.GetString(), max) : "";
    static string? Opt(JsonElement o, string name, int max) { var s = Str(o, name, max); return s.Length == 0 ? null : s; }
    static double? Num(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) && double.IsFinite(d) ? d : null;
    static DateTimeOffset? Time(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String &&
        DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
        && t.Year is > 2000 and < 2200 ? t : null;

    /// <summary>Plain text on one line: control and text-direction characters are dropped.</summary>
    public static string Clean(string? s, int max)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var b = new StringBuilder();
        foreach (var ch in s)
        {
            if (ch is '\n' or '\r' or '\t') { b.Append(' '); continue; }
            if (char.IsControl(ch) || ch is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069' or '\u200E' or '\u200F') continue;
            b.Append(ch);
            if (b.Length > max) break;
        }
        var t = b.ToString().Trim();
        return t.Length > max ? t[..(max - 1)].TrimEnd() + "…" : t;
    }
}
