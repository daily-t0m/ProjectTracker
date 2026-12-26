namespace ProjectTracker.Core;

/// <summary>Working minutes left, always as a range.</summary>
public sealed record Estimate(double Low, double High, double Mid);

/// <summary>A finished job, used to judge new ones.</summary>
public sealed record PastJob(string Key, string Project, string Name, string Kind, double Minutes, int Steps);

/// <summary>
/// Works out the time left from up to three views: the pace of the finished steps, the chat's own
/// estimate, and how long similar past jobs took. Each view counts for as much as it can be trusted.
/// The range gets a little wider when they disagree, but stays narrow enough to be useful.
/// </summary>
public static class Estimator
{
    const double Reach = 1.15, Widest = .5;   // high is at most about 3 times low

    public static Estimate? For(Job job, IReadOnlyList<PastJob> past, double chatBias, DateTimeOffset now)
    {
        if (job.Ended) return null;
        var views = new List<(double Mid, double Spread)>();
        if (Pace(job, now) is { } p) views.Add(p);
        // The chat knows what is left to do, so a recent guess of its own leads and the other views only nudge it.
        var chat = Chat(job, chatBias, now); if (chat is { } c) views = [.. views.Select(v => (v.Mid, v.Spread * 1.6)), c];
        if (Past(job, past, now) is { } h) views.Add(chat == null ? h : (h.Mid, h.Spread * 1.6));
        if (views.Count == 0) return null;

        var weight = views.Sum(v => 1 / (v.Spread * v.Spread));
        var log = views.Sum(v => Math.Log(Math.Max(.5, v.Mid)) / (v.Spread * v.Spread)) / weight;
        var apart = views.Sum(v => Math.Pow(Math.Log(Math.Max(.5, v.Mid)) - log, 2) / (v.Spread * v.Spread)) / weight;
        var spread = Math.Clamp(Math.Sqrt(1 / weight + .5 * apart), .18, Widest);
        var mid = Math.Exp(log);
        return new(mid * Math.Exp(-Reach * spread), mid * Math.Exp(Reach * spread), mid);
    }

    /// <summary>How long each finished step took, in working minutes. A step without a time gives null.</summary>
    public static IReadOnlyList<double?> StepMinutes(Job job)
    {
        var result = new List<double?>();
        var from = job.Started;
        foreach (var s in job.Steps)
        {
            if (s.Finished is { } f && f >= from) { result.Add(job.ActiveMinutes(from, f)); from = f; }
            else result.Add(null);
        }
        return result;
    }

    public static DateTimeOffset CurrentStepStart(Job job)
    {
        var last = job.Steps.Where(s => s.Finished != null).Select(s => s.Finished!.Value).DefaultIfEmpty(job.Started).Max();
        return last < job.Started ? job.Started : last;
    }

    /// <summary>Steps saved at the same moment come out as one long step and some of zero minutes. Each gets an equal share.</summary>
    static List<double> Shared(IReadOnlyList<double?> took)
    {
        var d = took.Where(x => x != null).Select(x => x!.Value).ToList();
        for (var i = 0; i < d.Count;)
        {
            var end = i + 1; while (end < d.Count && d[end] < .05) end++;
            var each = d.GetRange(i, end - i).Sum() / (end - i); for (; i < end; i++) d[i] = each;
        }
        return d;
    }

    /// <summary>Expected minutes for one step and left in the current one, or null with nothing to go on.</summary>
    static (double Mid, double Spread)? Pace(Job job, DateTimeOffset now)
    {
        var d = Shared(StepMinutes(job));
        if (d.Count == 0 || d.Sum() < .5) return null;
        var left = Math.Max(1, job.Steps.Count - job.Steps.Count(s => s.Finished != null));
        var mean = d.Average();
        var each = Math.Max(.2, .5 * mean + .5 * Median(d));
        var sofar = job.ActiveMinutes(CurrentStepStart(job), now);
        var mid = LeftOf(each, sofar) + each * (left - 1);
        var vary = d.Count > 1 ? Math.Sqrt(d.Sum(x => (x - mean) * (x - mean)) / (d.Count - 1)) / mean : .7;
        vary = Math.Max(.3, d.Count > 2 ? vary : Math.Max(vary, .55));
        return (mid, Math.Clamp(Math.Sqrt(vary * vary / left + vary * vary / d.Count), .15, 1.1));
    }

    static (double Mid, double Spread)? Chat(Job job, double bias, DateTimeOffset now)
    {
        if (job.LeftLow is not { } lo || job.LeftHigh is not { } hi) return null;
        lo = Math.Max(1, lo); hi = Math.Max(lo, hi);
        var said = (lo + hi) / 2 * bias;
        var since = job.ActiveMinutes(job.Updated, now);
        var spread = Math.Max(.25, Math.Log(hi / lo) / (2 * Reach)) + .35 * Math.Min(1.5, since / said);
        return (LeftOf(said, since), Math.Min(1.1, spread));
    }

    static (double Mid, double Spread)? Past(Job job, IReadOnlyList<PastJob> past, DateTimeOffset now)
    {
        double w = 0, sum = 0; var seen = new List<(double W, double L)>();
        foreach (var p in past)
        {
            if (p.Minutes < 1 || p.Key == job.Key) continue;
            var same = Like(job, p);
            if (same <= 0) continue;
            var scale = job.Steps.Count > 0 && p.Steps > 0 ? Math.Clamp((double)job.Steps.Count / p.Steps, .5, 2) : 1;
            var l = Math.Log(p.Minutes * scale);
            seen.Add((same, l)); w += same; sum += same * l;
        }
        if (w < 1) return null;
        var log = sum / w;
        var vary = seen.Count > 1 ? seen.Sum(s => s.W * (s.L - log) * (s.L - log)) / w : .3;
        var spreadTotal = Math.Sqrt(.3 * .3 + vary + .25 / w);
        var total = Math.Exp(log);
        var used = job.ActiveTotal(now);
        var left = LeftOf(total, used);
        return (left, Math.Clamp(spreadTotal * Math.Min(2.5, total / Math.Max(left, .15 * total)), .3, 1.3));
    }

    static double Like(Job j, PastJob p)
    {
        bool project = Same(j.Project, p.Project), kind = j.Kind.Length > 0 && Same(j.Kind, p.Kind);
        if (project && Same(j.Name, p.Name)) return 2;
        if (project && kind) return 1;
        if (project) return .5;
        return kind ? .25 : 0;
    }

    /// <summary>What is left of something expected to take <paramref name="whole"/>. Once it runs late, more is added, never zero.</summary>
    static double LeftOf(double whole, double used) =>
        used < .85 * whole ? whole - used : .15 * whole + .45 * (used - .85 * whole);

    static bool Same(string a, string b) => string.Equals(a.Trim(), b.Trim(), StringComparison.OrdinalIgnoreCase);

    public static double Median(IEnumerable<double> values)
    {
        var a = values.OrderBy(x => x).ToArray();
        if (a.Length == 0) return 0;
        return a.Length % 2 == 1 ? a[a.Length / 2] : (a[a.Length / 2 - 1] + a[a.Length / 2]) / 2;
    }
}
