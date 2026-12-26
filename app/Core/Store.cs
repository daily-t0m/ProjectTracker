using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectTracker.Core;

/// <summary>
/// The only place in the app that writes files. Every write goes to a plain file name inside the
/// app's own settings folder, so nothing else on the PC can be changed.
/// </summary>
public sealed class Store
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    readonly object gate = new();
    public string Folder { get; }

    public Store(string folder) { Folder = Path.GetFullPath(folder); Directory.CreateDirectory(Folder); }

    string Inside(string name)
    {
        if (!name.EndsWith(".json", StringComparison.Ordinal) || name.Length > 40 || !name[..^5].All(char.IsAsciiLetterLower))
            throw new InvalidOperationException("Only files in the settings folder can be saved.");
        return Path.Combine(Folder, name);
    }

    /// <summary>True when an earlier version already saved settings here.</summary>
    public bool Used { get { try { return !File.ReadAllText(Path.Combine(Folder, "settings.json")).Contains("\"SetUp\""); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; } } }

    /// <summary>Keeps a checked installer in the settings folder, always under the same name.</summary>
    public string? SaveInstaller(byte[] bytes)
    {
        lock (gate) try { var path = Path.Combine(Folder, "update.exe"); File.WriteAllBytes(path, bytes); return path; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public T Load<T>(string name) where T : new()
    {
        lock (gate)
            try
            {
                var path = Inside(name);
                return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Json) ?? new T() : new T();
            }
            catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { return new T(); }
    }

    public bool Save<T>(string name, T value)
    {
        lock (gate)
            try
            {
                var path = Inside(name); var temp = path + ".new";
                File.WriteAllText(temp, JsonSerializer.Serialize(value, Json));
                File.Move(temp, path, true);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

public sealed class Settings
{
    public string Owner { get; set; } = "";
    public string Repo { get; set; } = "";
    public bool StayOnTop { get; set; }
    public bool Tray { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public bool Movement { get; set; } = true;
    public bool Sound { get; set; }
    public bool Notifications { get; set; } = true;
    public int QuietMinutes { get; set; } = 45;
    public string WorkFolder { get; set; } = @"C:\ProjectTracker";
    public bool SetUp { get; set; }
    public bool CheckUpdates { get; set; } = true;
    public bool WatchPc { get; set; } = true;
    public bool SaidTray { get; set; }
    /// <summary>Sends the list of running jobs to the person's own phone page. Off unless they turn it on.</summary>
    public bool Phone { get; set; }
    public string PhonePage { get; set; } = "";
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double Width { get; set; } = 1500;
    public double Height { get; set; } = 940;
    public bool Maximized { get; set; }
}

/// <summary>What this PC remembers about one job.</summary>
public sealed class JobRecord
{
    public double? FirstLow { get; set; }
    public double? FirstHigh { get; set; }
    public double? FirstChatMid { get; set; }
    public double? FirstChatAt { get; set; }
    public bool Hidden { get; set; }
    public DateTimeOffset? FinishedHere { get; set; }
    public int? QuietMinutes { get; set; }
    public string? Told { get; set; }
    public DateTimeOffset? Archived { get; set; }
    public EndedWork? LastRun { get; set; }
    public DateTimeOffset? RunStart { get; set; }
}

public sealed class Records { public Dictionary<string, JobRecord> Jobs { get; set; } = []; public bool Started { get; set; } }

public sealed class HandJob
{
    public string Id { get; set; } = "";
    public string Project { get; set; } = "";
    public string Name { get; set; } = "";
    public double Low { get; set; }
    public double High { get; set; }
    public DateTimeOffset Started { get; set; }
    public DateTimeOffset? Finished { get; set; }
}

public sealed class FrameWatch
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Folder { get; set; } = "";
    public int Total { get; set; }
    public DateTimeOffset Added { get; set; }
    public bool OnlyNew { get; set; }
    public DateTimeOffset? Finished { get; set; }
    public DateTimeOffset? FirstFrame { get; set; }
}

public sealed class Local { public List<HandJob> Hand { get; set; } = []; public List<FrameWatch> Frames { get; set; } = []; public List<EndedWork> Ended { get; set; } = []; }

/// <summary>The last known job files, kept so the app still has something to show offline.</summary>
public sealed class Cache
{
    public string ETag { get; set; } = "";
    public string Source { get; set; } = "";
    public DateTimeOffset? LastGood { get; set; }
    public Dictionary<string, CachedFile> Files { get; set; } = [];
}
public sealed class CachedFile { public string Sha { get; set; } = ""; public string Text { get; set; } = ""; public string? LastGoodText { get; set; } }
