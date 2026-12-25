using ProjectTracker.Core;
namespace ProjectTracker.Tests;

/// <summary>Checks the estimates against made-up jobs whose real length is known.</summary>
static class Accuracy
{
    static readonly Random Dice = new(20270115);
    static double Bell() => Math.Sqrt(-2 * Math.Log(1 - Dice.NextDouble())) * Math.Cos(2 * Math.PI * Dice.NextDouble());

    public static void Run(Action<string, bool, object?> check)
    {
        Console.WriteLine("\nEstimates against 400 made-up jobs with known times");
        string[] kinds = ["build", "fix", "design", "research"];
        var past = new List<PastJob>(); var rows = new List<(double At, double Off, bool In, double Width)>(); var shown = new List<string>();
        for (var i = 0; i < 460; i++)
        {
            var project = "Project " + i % 8; var kind = kinds[i % 4]; var steps = Dice.Next(3, 11);
            var pace = 14 * Math.Exp(.35 * Math.Sin(i % 8) + .45 * Bell());
            var real = Enumerable.Range(0, steps).Select(_ => Math.Max(1, pace * Math.Exp(.5 * Bell()))).ToArray(); var total = real.Sum();
            // Chats guess before each step: off by a random amount, and usually too hopeful.
            var hope = Math.Exp(.35 * Bell()) * .8; var tells = Dice.NextDouble() < .75;
            if (i >= 60)
                foreach (var at in new[] { .1, .25, .5, .75 })
                {
                    var used = at * total; var done = 0; var sum = 0.0; while (done < steps - 1 && sum + real[done] <= used) sum += real[done++];
                    var now = Samples.Now; var start = now.AddMinutes(-used); var t = start; var list = new List<JobStep>();
                    for (var k = 0; k < steps; k++) { DateTimeOffset? f = null; if (k < done) { t = t.AddMinutes(real[k]); f = t; } list.Add(new("Step", f)); }
                    var guess = (total - sum) * hope;
                    var job = new Job { Key = "x", Project = project, Name = "Job " + i, Kind = kind, Steps = list, CurrentStep = done + 1, Started = start, Updated = t, LeftLow = tells ? guess * .7 : null, LeftHigh = tells ? guess * 1.4 : null };
                    var e = Estimator.For(job, past, 1, now); if (e == null) continue;
                    var left = total - used; rows.Add((at, Math.Abs(e.Mid - left) / left, left >= e.Low && left <= e.High, e.High / e.Low));
                    if (i % 80 == 61 && at is .25 or .75 && i % 80 == 61) shown.Add($"  {steps,2} steps, {Say.Span(total),-11} {at * 100,3:0}% in   said {Say.Range(e.Low, e.High),-17} real {Say.Span(left)}");
                }
            past.Add(new("p" + i, project, "Job " + i, kind, total, steps)); if (past.Count > 60) past.RemoveAt(0);
        }
        Console.WriteLine("  A few of them, time left:"); shown.ForEach(Console.WriteLine);
        Console.WriteLine("  How far in     Typical miss     Real time inside the range     High is this many times low");
        foreach (var g in rows.GroupBy(r => r.At)) Console.WriteLine($"  {g.Key * 100,3:0}%           {Estimator.Median(g.Select(x => x.Off)) * 100,3:0}%              {g.Average(x => x.In ? 100 : 0),3:0}%                            {Estimator.Median(g.Select(x => x.Width)):0.0}");
        check("the real time lands inside the range at least 7 times in 10", rows.Average(r => r.In ? 1 : 0) >= .7, rows.Average(r => r.In ? 1 : 0));
        check("the range is no wider than about 4 to 1", Estimator.Median(rows.Select(r => r.Width)) <= 4, Estimator.Median(rows.Select(r => r.Width)));
        check("the typical miss halfway through is under 35%", Estimator.Median(rows.Where(r => r.At == .5).Select(r => r.Off)) < .35, Estimator.Median(rows.Where(r => r.At == .5).Select(r => r.Off)));
    }
}
