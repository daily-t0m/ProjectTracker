using System.Text.Json;
namespace ProjectTracker.Tests;

/// <summary>Builds made-up job files.</summary>
static class Samples
{
    public static readonly DateTimeOffset Now = new(2027, 1, 15, 6, 45, 0, TimeSpan.Zero);
    public static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");

    /// <param name="took">Minutes each finished step took.</param>
    public static string File(string project, string job, string state, string[] steps, double[] took, double here, double quiet = 1,
        (double, double)? left = null, double wait = 0, string note = "Going well", string kind = "build", DateTimeOffset? now = null)
    {
        var n = now ?? Now; var start = n.AddMinutes(-(took.Sum() + here + wait)); var t = start;
        var list = new List<object>();
        for (var i = 0; i < steps.Length; i++)
        {
            string? f = null; if (i < took.Length) { t = t.AddMinutes(took[i]); f = Iso(t); }
            list.Add(new { name = steps[i], finished = f });
        }
        var ended = state is "done" or "stopped"; var open = state is "needs_me" or "stuck";
        return JsonSerializer.Serialize(new
        {
            format = 1, project, job, chat = $"{project} {job}", kind, state, steps = list, current_step = Math.Min(took.Length + 1, steps.Length), note,
            started = Iso(start), updated = Iso(open ? n.AddMinutes(-wait) : n.AddMinutes(-quiet)), finished = ended ? Iso(n.AddMinutes(-quiet)) : null,
            waits = open ? new object[] { new { from = Iso(n.AddMinutes(-wait)), to = (string?)null } } : [],
            repo = "your-name/example", branch = "work/" + job.ToLowerInvariant().Replace(' ', '-'),
            minutes_left = left is { } l ? new { low = l.Item1, high = l.Item2 } : null,
        });
    }
}
