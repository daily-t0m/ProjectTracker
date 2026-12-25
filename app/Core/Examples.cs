using System.Text.Json;
namespace ProjectTracker.Core;

/// <summary>Made-up jobs in every state, for the "Show example jobs" button and the tests. Nothing here is saved.</summary>
public static class Examples
{
    static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");

    public static Engine Make(DateTimeOffset now)
    {
        var e = new Engine(null);
        void Add(string file, string project, string job, string chat, string state, string[] steps, double[] took, double here, string note,
            (double, double)? left = null, double quiet = 1, double wait = 0, (double, double)? first = null, string kind = "build", double endedAgo = 0)
        {
            var end = now.AddMinutes(-endedAgo); var start = end.AddMinutes(-(took.Sum() + here + wait)); var t = start; var list = new List<object>();
            for (var i = 0; i < steps.Length; i++) { string? f = null; if (i < took.Length) { t = t.AddMinutes(took[i]); f = Iso(t); } list.Add(new { name = steps[i], finished = f }); }
            var open = state is "needs_me" or "stuck"; var ended = state is "done" or "stopped";
            var text = JsonSerializer.Serialize(new
            {
                format = 1, project, job, chat, kind, state, steps = list, current_step = Math.Min(took.Length + 1, steps.Length), note, started = Iso(start),
                updated = Iso(ended ? end : now.AddMinutes(-(open ? wait : quiet))), finished = ended ? Iso(end) : null,
                waits = open ? new object[] { new { from = Iso(now.AddMinutes(-wait)), to = (string?)null } } : [], repo = "your-name/racing-game", branch = "main",
                minutes_left = left is { } l ? new { low = l.Item1, high = l.Item2 } : null,
            });
            e.Cache.Files[file + ".json"] = new() { Sha = file, Text = text };
            if (first is { } fe) e.Records.Jobs["gh:" + file] = new() { FirstLow = fe.Item1, FirstHigh = fe.Item2 };
        }
        Add("dam", "Racing Game", "Dam break", "Racing Game dam break", "needs_me", ["Plan the shot", "Build the dam", "The flood", "Debris and spray", "Boat physics in the wave", "Sound", "Test and publish"], [12, 38], 57, "Should the wave be 6 or 9 meters high?", (120, 240), wait: 23, first: (240, 360));
        Add("export", "Sales Report", "Report export", "Sales Report export fix", "stuck", ["Read the export", "Clean the names", "Build the report", "Match the totals", "Check it"], [20, 16, 31], 14, "Two test files give different totals", (20, 45), wait: 14, first: (60, 130), kind: "fix");
        Add("queue", "Photo Sorter", "Queue screen", "Photo Sorter queue", "working", ["Draw the screen", "Restore queue", "Errors", "History", "Polish", "Test"], [30], 80, "Starting the restore queue", (90, 160), quiet: 72, first: (120, 200));
        Add("vendors", "Recipe Site", "Vendor import", "Recipe Site vendors", "working", ["Read the lists", "Match the parts", "Prices", "Duplicates", "Final checks"], [35, 30, 28, 32], 35, "Checking the last 3 vendor lists", (15, 45), quiet: 6, first: (70, 125));
        Add("volcano", "Racing Game", "Volcano map", "Racing Game Ring of Fire", "working", ["Shape the island", "Lava rivers", "Smoke and ash", "Track layout", "Lighting", "Test and publish"], [41], 24, "Lava flows downhill, adding the glow", (120, 230), quiet: 3, first: (150, 300));
        Add("arena", "Arena Game", "New arena", "Arena game", "working", ["Pick the theme", "Block out the map", "Cover", "Spawns", "Lighting", "Weapons", "Sound", "Balance", "Publish"], [80], 25, "Blocking out the two spawn areas", (560, 820), quiet: 4, first: (580, 860), kind: "design");
        Add("castle", "Castle Build", "Castle gate", "Castle gate plan", "working", ["Plan the towers", "Gatehouse", "Walls", "Details"], [], 6, "Laying out the gatehouse", quiet: 2, kind: "other");
        Add("battery", "Weather App", "Battery page", "Weather App battery", "done", ["Layout", "Read the battery", "Warnings", "Test"], [20, 24, 18, 18], 0, "Battery page is live", first: (60, 120), endedAgo: 1);
        Add("japan", "Racing Game", "Japan city map", "Racing Game Japan", "done", ["Streets", "Buildings", "Neon", "Track", "Test"], [50, 60, 45, 65, 40], 0, "Published", first: (180, 300), endedAgo: 13000);
        Add("skus", "Recipe Site", "SKU import", "SKU import", "done", ["Read", "Match", "Import"], [40, 70, 45], 0, "All SKUs are in", first: (60, 120), endedAgo: 17500, kind: "data");
        Add("clone", "Backup Tool", "Progress bar", "Backup tool", "stopped", ["Plan", "Build", "Test"], [18], 30, "Stopped, no longer needed", first: (60, 100), endedAgo: 2900);
        e.Local.Frames.Add(new() { Id = "trailer", Name = "Trailer render", Folder = @"C:\Renders\trailer", Total = 900, Added = now.AddMinutes(-76), FirstFrame = now.AddMinutes(-76) });
        e.SetScan("trailer", new(412, now.AddMinutes(-76), now.AddSeconds(-4), 11, .1, null));
        return e;
    }

    public static readonly WorkScan Work = new([new("Racing Game", @"maps\volcano.js", DateTimeOffset.UtcNow.AddMinutes(-2), "STATUS.md", "Volcano map. Adding the glow to the lava"),
        new("Sales Report", @"export\totals.py", DateTimeOffset.UtcNow.AddMinutes(-14), null, null), new("Recipe Site", @"import\vendors.csv", DateTimeOffset.UtcNow.AddMinutes(-20), "progress.json", "state: working, step: Final checks")], null);
}
