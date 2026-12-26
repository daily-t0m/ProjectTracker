using System.Globalization;

namespace ProjectTracker.Core;

/// <summary>Turns times into the words on screen.</summary>
public static class Say
{
    /// <summary>The chat's name, or nothing when it only repeats the project and job above it.</summary>
    public static string ChatLine(string chat, string project, string job, bool github)
    {
        static IEnumerable<string> Words(string t) => t.ToLowerInvariant().Split([' ', '-', '_', ',', '.', ':', '/'], StringSplitOptions.RemoveEmptyEntries);
        var known = Words(project).Concat(Words(job)).Concat(["app", "chat", "project", "the", "claude"]).ToHashSet();
        return Words(chat).All(known.Contains) ? "" : github ? "Chat: " + chat : chat;
    }

    static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-US");
    public static TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Local;

    public static DateTime Local(DateTimeOffset t) => TimeZoneInfo.ConvertTime(t, Zone).DateTime;
    public static string Clock(DateTimeOffset t) => Local(t).ToString("h:mm tt", En);

    public static string Span(double minutes)
    {
        var m = (long)Math.Round(Math.Max(0, minutes));
        if (m < 1) return "under 1 min";
        if (m < 60) return $"{m} min";
        if (m < 48 * 60) return m % 60 == 0 ? $"{m / 60} h" : $"{m / 60} h {m % 60} min";
        return m / 60 % 24 == 0 ? $"{m / 1440} days" : $"{m / 1440} days {m / 60 % 24} h";
    }

    public static string Range(double low, double high)
    {
        if (high <= 5) return "Under 5 min";
        if (high <= 60)
        {
            var step = 5;
            var a = (int)(Math.Floor(low / step) * step);
            var b = (int)(Math.Ceiling(high / step) * step);
            if (a <= 0) return $"Under {b} min";
            if (b <= a) b = a + step;
            return $"{a} to {b} min";
        }
        if (high < 48 * 60)
        {
            double half(double x) => Math.Round(x / 60 * 2) / 2;
            double a = low < 55 ? .5 : half(low), b = high < 120 ? Math.Max(1, Math.Ceiling((high - 5) / 30) / 2) : half(high);
            if (b >= 5) { a = a >= 3 ? Math.Round(a, MidpointRounding.AwayFromZero) : a; b = Math.Round(b, MidpointRounding.AwayFromZero); }
            if (a < 1) return $"{Math.Max(5, (int)(Math.Round(low / 5) * 5))} min to {N(Math.Max(b, 1))} h";
            if (b <= a) b = a + (b >= 5 ? 1 : .5);
            return $"{N(a)} to {N(b)} h";
        }
        var d1 = Math.Max(.5, Math.Round(low / 720) / 2); var d2 = Math.Max(d1 + .5, Math.Round(high / 720) / 2);
        return $"{N(d1)} to {N(d2)} days";
    }

    static string N(double x) => x.ToString("0.#", CultureInfo.InvariantCulture);

    /// <summary>A rounded clock time, so it never looks more exact than it is.</summary>
    public static string Around(DateTimeOffset now, double minutes)
    {
        var step = minutes < 20 ? 5 : minutes < 240 ? 15 : 30;
        var t = Local(now.AddMinutes(minutes));
        t = new DateTime((long)Math.Round((double)t.Ticks / TimeSpan.FromMinutes(step).Ticks) * TimeSpan.FromMinutes(step).Ticks);
        if (t <= Local(now)) return "Any minute now";
        var days = (t.Date - Local(now).Date).Days;
        var clock = t.ToString("h:mm tt", En);
        return days <= 0 ? $"Around {clock}" : days == 1 && t.Hour < 6 ? $"Around {clock}"
            : days < 7 ? $"Around {clock} {t.ToString("ddd", En)}" : $"Around {t.ToString("MMM d", En)}";
    }

    public static string Ago(DateTimeOffset t, DateTimeOffset now)
    {
        var m = (now - t).TotalMinutes;
        return m < 1 ? "just now" : Span(m) + " ago";
    }

    public static string When(DateTimeOffset t, DateTimeOffset now)
    {
        var a = Local(t); var days = (Local(now).Date - a.Date).Days;
        return days <= 0 ? a.ToString("h:mm tt", En) : days == 1 ? "Yesterday " + a.ToString("h:mm tt", En)
            : days < 7 ? a.ToString("dddd h:mm tt", En) : a.ToString("MMM d, h:mm tt", En);
    }

    /// <summary>When something ended: "At 4:48 PM" today, otherwise with its day.</summary>
    public static string Ended(DateTimeOffset t, DateTimeOffset now) => Local(t).Date == Local(now).Date ? "At " + Clock(t) : When(t, now);

    public static string Upper(string s) => s.Length == 0 ? s : char.ToUpper(s[0], En) + s[1..];
    public static string Lower(string s) => s.Length == 0 ? s : char.ToLower(s[0], En) + s[1..];
}
