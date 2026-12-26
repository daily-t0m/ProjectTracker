using System.Text.Json;
namespace ProjectTracker.Core;

/// <summary>One of Claude's usage limits: how much is used, and when it starts over.</summary>
public sealed record UsageWindow(double Used, DateTimeOffset Resets);

/// <summary>Claude's 5-hour and weekly usage. Claude Code's status line script saves it to a file, and the app only reads that file.</summary>
public sealed record Usage(UsageWindow? FiveHour, UsageWindow? Weekly, DateTimeOffset Saved)
{
    public const string FileName = "claude-usage.json";

    public static Usage? Read(string folder)
    {
        try
        {
            var f = new FileInfo(Path.Combine(folder, FileName)); if (!f.Exists || f.Length is 0 or > 20_000) return null;
            using var s = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); using var r = new StreamReader(s); return Parse(r.ReadToEnd());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    public static Usage? Parse(string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(text); var r = doc.RootElement; if (r.ValueKind != JsonValueKind.Object || Time(r, "saved") is not { } saved) return null;
            var u = new Usage(Window(r, "five_hour"), Window(r, "seven_day"), saved); return u.FiveHour == null && u.Weekly == null ? null : u;
        }
        catch (JsonException) { return null; }
    }
    static UsageWindow? Window(JsonElement r, string name) =>
        r.TryGetProperty(name, out var w) && w.ValueKind == JsonValueKind.Object && w.TryGetProperty("used", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetDouble(out var used) && double.IsFinite(used) && Time(w, "resets_at") is { } t ? new(Math.Clamp(used, 0, 100), t) : null;
    static DateTimeOffset? Time(JsonElement r, string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var s) && s is > 1_500_000_000 and < 10_000_000_000 ? DateTimeOffset.FromUnixTimeSeconds(s) : null;

    /// <summary>The words after the percentage. Once a limit has started over, the old number says nothing, so it isn't shown.</summary>
    public static (string Percent, string After) Say(UsageWindow w, DateTimeOffset now) => w.Resets <= now ? ("", "started over " + Lower(Core.Say.When(w.Resets, now))) : ($"{Math.Floor(w.Used):0}%", "used, resets " + Ahead(w.Resets, now));
    public string Age(DateTimeOffset now) => (now - Saved).TotalMinutes < 15 ? "" : "as of " + Lower(Core.Say.When(Saved, now));
    static string Lower(string s) => s.StartsWith("Yesterday") ? "y" + s[1..] : s;
    static string Ahead(DateTimeOffset t, DateTimeOffset now)
    {
        var a = Core.Say.Local(t); var days = (a.Date - Core.Say.Local(now).Date).Days; var clock = Core.Say.Clock(t);
        return days <= 0 ? clock : days == 1 ? "tomorrow " + clock : days < 7 ? a.ToString("dddd ", System.Globalization.CultureInfo.GetCultureInfo("en-US")) + clock : a.ToString("MMM d, ", System.Globalization.CultureInfo.GetCultureInfo("en-US")) + clock;
    }

    /// <summary>The command to paste into PowerShell once, with this person's own folder filled in.</summary>
    public static string SetupCommand(string folder)
    {
        static string Part(string name) { using var s = typeof(Usage).Assembly.GetManifestResourceStream(name)!; using var r = new StreamReader(s); return r.ReadToEnd().Replace("\r", ""); }
        static string Quoted(string s) => s.Replace("'", "''");
        var script = Part("usage-status.ps1").TrimEnd().Replace("__FILE__", Quoted(folder.TrimEnd('\\') + "\\" + FileName));
        return Part("usage-setup.ps1").Replace("__FOLDER__", Quoted(folder)).Replace("__SCRIPT__", script).Replace("\n", "\r\n");
    }
}
