using System.Text.RegularExpressions;

namespace ProjectTracker.Core;

public sealed record FrameScan(int Done, DateTimeOffset? First, DateTimeOffset? Last, double? SecondsEach, double Spread, string? Problem);

/// <summary>Counts finished frames in a folder. Only looks at names, sizes and times; it never opens a file.</summary>
public static partial class FrameReader
{
    static readonly HashSet<string> Kinds = new(StringComparer.OrdinalIgnoreCase)
    { ".png", ".jpg", ".jpeg", ".exr", ".tif", ".tiff", ".bmp", ".webp", ".dpx", ".hdr", ".tga", ".vdb", ".uni", ".bphys", ".gz", ".bgeo", ".sc", ".abc", ".obj", ".ply", ".npz" };

    [GeneratedRegex(@"^(.*?)(\d{1,9})(\D*)$")] private static partial Regex Numbered();

    public static FrameScan Scan(string folder, DateTimeOffset now, DateTimeOffset? onlyAfter = null)
    {
        try
        {
            var groups = new Dictionary<string, Dictionary<long, DateTimeOffset>>();
            foreach (var f in new DirectoryInfo(folder).EnumerateFiles("*", new EnumerationOptions { IgnoreInaccessible = true }))
            {
                if (!Kinds.Contains(f.Extension) || f.Length == 0) continue;
                var name = f.Name; var dot = name.IndexOf('.', Math.Max(0, name.Length - 12));
                var ext = f.Extension.Equals(".gz", StringComparison.OrdinalIgnoreCase) && dot > 0 ? name[dot..] : f.Extension;
                var m = Numbered().Match(name[..^ext.Length]);
                if (!m.Success || !long.TryParse(m.Groups[2].Value, out var number)) continue;
                DateTimeOffset at = f.LastWriteTimeUtc;
                if (onlyAfter is { } a && at < a || now - at < TimeSpan.FromSeconds(1)) continue;
                var group = (m.Groups[1].Value + "#" + m.Groups[3].Value + ext).ToLowerInvariant();
                if (!groups.TryGetValue(group, out var g)) groups[group] = g = [];
                g[number] = at;
            }
            if (groups.Count == 0) return new(0, null, null, null, 0, null);
            var frames = groups.Values.OrderByDescending(g => g.Count).ThenByDescending(g => g.Values.Max()).First();
            var times = frames.Values.Order().ToArray();
            var gaps = times.Skip(Math.Max(0, times.Length - 31)).ToArray();
            var each = gaps.Zip(gaps.Skip(1), (a, b) => (b - a).TotalSeconds).Where(s => s > .01).ToArray();
            double? speed = each.Length >= 3 ? Speed(each) : null;
            var spread = speed is { } s1 ? Math.Clamp(Estimator.Median(each.Select(x => Math.Abs(x - s1))) / s1, 0, 1) : 0;
            return new(frames.Count, times[0], times[^1], speed, spread, null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException)
        { return new(0, null, null, null, 0, Directory.Exists(folder) ? "Windows won't let the app read this folder" : "The folder isn't there"); }
    }

    /// <summary>Average gap, leaving out long pauses such as a stopped render.</summary>
    static double Speed(double[] gaps)
    {
        var mid = Estimator.Median(gaps);
        return gaps.Where(g => g <= mid * 6).Average();
    }

    public static Estimate? Left(FrameScan scan, int total, DateTimeOffset now)
    {
        if (scan.SecondsEach is not { } each || total <= scan.Done) return null;
        var mid = Math.Max(.2, (total - scan.Done) * each / 60 - Math.Min(each, scan.Last is { } l ? (now - l).TotalSeconds : 0) / 60);
        var spread = Math.Clamp(.12 + .5 * scan.Spread, .12, .5);
        return new(mid * (1 - spread), mid * (1 + spread), mid);
    }
}

public sealed record WorkProject(string Name, string NewestFile, DateTimeOffset? Changed, string? StatusFile, string? StatusText, bool Repo = false);
public sealed record WorkScan(IReadOnlyList<WorkProject> Projects, string? Problem);

/// <summary>Looks through C:\ProjectTracker. Opens status files for reading only and changes nothing.</summary>
public static partial class WorkReader
{
    static readonly HashSet<string> Skip = new(StringComparer.OrdinalIgnoreCase)
    { ".git", "node_modules", ".venv", "venv", "__pycache__", "bin", "obj", ".next", ".cache", "$RECYCLE.BIN", "System Volume Information" };

    [GeneratedRegex(@"^(.*[-_. ])?(status|progress)([-_. ].*)?\.(json|md|txt)$", RegexOptions.IgnoreCase)] private static partial Regex StatusName();

    public static WorkScan Scan(string folder, CancellationToken ct = default, int most = 60_000)
    {
        try
        {
            if (!Directory.Exists(folder)) return new([], $"{folder} isn't on this PC");
            var list = new List<WorkProject>();
            foreach (var dir in new DirectoryInfo(folder).EnumerateDirectories("*", One))
                if (!Skip.Contains(dir.Name) && !dir.Name.StartsWith('.') && !dir.Name.StartsWith('_') && !dir.Name.Equals("jobs", StringComparison.OrdinalIgnoreCase) && !Linked(dir)) list.Add(Project(dir, ct, most));
            return new(list.OrderByDescending(p => p.Changed ?? DateTimeOffset.MinValue).ToList(), null);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
        { return new([], $"Windows won't let the app read {folder}"); }
    }

    /// <summary>Job files kept on this PC: everything in the jobs folder, and any project's own status.json.</summary>
    public static IReadOnlyList<(string Name, string Text, DateTimeOffset? Saved)> JobFiles(string folder)
    {
        var list = new List<(string, string, DateTimeOffset?)>();
        void Take(string name, FileInfo f)
        {
            if (f.Length is 0 or > JobParser.MaxBytes || list.Count >= 500) return;
            try { using var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var r = new StreamReader(s); list.Add((name, r.ReadToEnd(), new DateTimeOffset(f.LastWriteTimeUtc))); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        try
        {
            if (!Directory.Exists(folder)) return list; var jobs = new DirectoryInfo(Path.Combine(folder, "jobs"));
            if (jobs.Exists) foreach (var f in jobs.EnumerateFiles("*.json", One).OrderByDescending(f => f.LastWriteTimeUtc).Take(400)) Take(f.Name, f);
            foreach (var d in new DirectoryInfo(folder).EnumerateDirectories("*", One))
                if (!d.Name.StartsWith('.') && new FileInfo(Path.Combine(d.FullName, "status.json")) is { Exists: true } own) { var before = list.Count; Take(d.Name + "/status.json", own); if (list.Count > before && !(list[^1].Item2.Contains("\"steps\"") && list[^1].Item2.Contains("\"state\""))) list.RemoveAt(list.Count - 1); }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list;
    }

    static readonly EnumerationOptions One = new() { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
    static bool Linked(FileSystemInfo d) => (d.Attributes & FileAttributes.ReparsePoint) != 0;

    static WorkProject Project(DirectoryInfo top, CancellationToken ct, int most)
    {
        FileInfo? newest = null, status = null; var seen = 0;
        var todo = new Queue<(DirectoryInfo Dir, int Depth)>(); todo.Enqueue((top, 0));
        while (todo.Count > 0 && seen < most)
        {
            ct.ThrowIfCancellationRequested();
            var (dir, depth) = todo.Dequeue();
            try
            {
                foreach (var item in dir.EnumerateFileSystemInfos("*", One))
                {
                    if (++seen > most) break;
                    if (item is DirectoryInfo d) { if (depth < 12 && !Skip.Contains(d.Name) && !Linked(d)) todo.Enqueue((d, depth + 1)); continue; }
                    var f = (FileInfo)item;
                    if (newest == null || f.LastWriteTimeUtc > newest.LastWriteTimeUtc) newest = f;
                    if (depth <= 2 && f.Length is > 0 and < 200_000 && StatusName().IsMatch(f.Name) &&
                        (status == null || f.LastWriteTimeUtc > status.LastWriteTimeUtc)) status = f;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return new(top.Name, newest == null ? "" : Path.GetRelativePath(top.FullName, newest.FullName),
            newest == null ? null : new DateTimeOffset(newest.LastWriteTimeUtc), status == null ? null : Path.GetRelativePath(top.FullName, status.FullName), status == null ? null : First(status), Directory.Exists(Path.Combine(top.FullName, ".git")) || System.IO.File.Exists(Path.Combine(top.FullName, ".git")));
    }

    static string? First(FileInfo f)
    {
        try
        {
            using var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(s);
            var buffer = new char[4000]; var n = r.ReadBlock(buffer, 0, buffer.Length);
            var text = new string(buffer, 0, n);
            if (f.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase))
            {
                var pairs = Regex.Matches(text, "\"(state|status|step|current_step|progress|note|message)\"\\s*:\\s*(\"([^\"]{1,140})\"|[\\d.]+)", RegexOptions.IgnoreCase)
                    .Select(m => $"{m.Groups[1].Value.Replace('_', ' ')}: {(m.Groups[3].Success ? m.Groups[3].Value : m.Groups[2].Value)}").Take(3);
                return JobParser.Clean(string.Join(", ", pairs), 200);
            }
            var lines = text.Split('\n').Select(l => l.Trim().TrimStart('#', '-', '*', ' ')).Where(l => l.Length > 0).Take(2);
            return JobParser.Clean(string.Join(". ", lines), 200);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
