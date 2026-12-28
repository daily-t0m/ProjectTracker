namespace ProjectTracker.Core;

public enum StepMark { Finished, Current, Next }
public sealed record StepRow(int Number, string Name, StepMark Mark, string Took);
public sealed record Segment(double Fill, bool Current);

/// <summary>Everything the window shows for one job, already in words.</summary>
public sealed record JobRow
{
    public required string Key { get; init; }
    /// <summary>Changes only when something worth a notification happens.</summary>
    public string Event { get; init; } = "";
    public DateTimeOffset? EndedAt { get; init; }
    public JobSource Source { get; init; }
    public JobStatus Status { get; init; }
    public string Word { get; init; } = "";
    public string Project { get; init; } = "";
    public string Name { get; init; } = "";
    public string Chat { get; init; } = "";
    public string Step { get; init; } = "";
    public string Count { get; init; } = "";
    public string Note { get; init; } = "";
    public string Line { get; init; } = "";
    public string Left { get; init; } = "";
    public string LeftHint { get; init; } = "";
    public string Finish { get; init; } = "";
    public string Running { get; init; } = "";
    public string Late { get; init; } = "";
    public string FirstEstimate { get; init; } = "";
    public string LastUpdate { get; init; } = "";
    public double? Used { get; init; }
    public double? MidMinutes { get; init; }
    public double? LowMinutes { get; init; }
    public double? HighMinutes { get; init; }
    public double Progress { get; init; }
    public int QuietMinutes { get; init; }
    public string? Link { get; init; }
    public string? Folder { get; init; }
    public IReadOnlyList<Segment> Segments { get; init; } = [];
    public IReadOnlyList<StepRow> Steps { get; init; } = [];
}

public sealed record PastRow(string Key, bool Stopped, string Project, string Name, string Ended, string First, string Real, string Compared, DateTimeOffset At)
{
    /// <summary>True when every word typed is somewhere in the row.</summary>
    public bool Matches(string search) { var all = $"{Project} {Name} {(Stopped ? "Stopped" : "Done")} {Ended} {Say.Local(At).ToString("MMMM d yyyy dddd", System.Globalization.CultureInfo.GetCultureInfo("en-US"))} {Compared}"; return search.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => all.Contains(w, StringComparison.OrdinalIgnoreCase)); }
}
public sealed record Notice(string Key, JobStatus Status, string Title, string Text);
public sealed record Snapshot(IReadOnlyList<JobRow> Jobs, IReadOnlyList<PastRow> Past, IReadOnlyList<string> Broken, int Hidden, IReadOnlyList<PastRow> Ended)
{
    /// <summary>Everything a project has finished, including jobs still in the main list.</summary>
    public IReadOnlyList<PastRow> Of(string project) => Ended.Where(p => p.Project.Equals(project, StringComparison.OrdinalIgnoreCase)).ToList();

    public int Count(JobStatus s) => Jobs.Count(j => j.Status == s);
    public JobRow? Next => Jobs.Where(j => j.Status == JobStatus.Working && j.MidMinutes != null).MinBy(j => j.MidMinutes);
}

/// <summary>Turns job files, jobs added by hand and frame folders into what the window shows.</summary>
public sealed class Engine
{
    /// <summary>Finished jobs stay in the main list for a week, then move to history.</summary>
    public const double DoneStaysMinutes = 7 * 24 * 60, StillNewsMinutes = 30;
    readonly Store? store;
    readonly object gate = new();
    readonly Dictionary<string, FrameScan> scans = [];
    IReadOnlyList<Job> pcJobs = []; IReadOnlyList<AutoRender> pcRenders = []; Dictionary<string, (string Text, Job? Job, string Error, DateTimeOffset? Saved)> pcFiles = [];
    readonly Dictionary<string, (string Sha, Job? Job, string Error)> parsed = [];

    public Settings Settings { get; }
    public Cache Cache { get; }
    public Records Records { get; }
    public Local Local { get; }

    public Engine(Store? store)
    {
        this.store = store;
        Settings = store?.Load<Settings>("settings.json") ?? new();
        Cache = store?.Load<Cache>("cache.json") ?? new();
        Records = store?.Load<Records>("records.json") ?? new();
        Local = store?.Load<Local>("local.json") ?? new();
        Settings.QuietMinutes = Math.Clamp(Settings.QuietMinutes, 5, 1440);
    }

    /// <summary>Swaps in jobs that were read from another repo.</summary>
    public void TakeCache(Cache c) { lock (Cache) { Cache.Source = c.Source; Cache.ETag = c.ETag; Cache.LastGood = c.LastGood; Cache.Files.Clear(); foreach (var (k, f) in c.Files) Cache.Files[k] = f; } }
    public void SaveSettings() => store?.Save("settings.json", Settings);
    public void SaveCache() { lock (Cache) store?.Save("cache.json", Cache); }
    public void SaveRecords() { lock (gate) store?.Save("records.json", Records); }
    public void SaveLocal() { lock (gate) store?.Save("local.json", Local); }

    JobRecord Rec(string key) { if (!Records.Jobs.TryGetValue(key, out var r)) Records.Jobs[key] = r = new(); return r; }

    // Changes made with the buttons. They stay on this PC.
    public void Hide(string key) { lock (gate) Rec(key).Hidden = true; SaveRecords(); }
    /// <summary>Moves a finished job to history before its week is up.</summary>
    public void Archive(string key, DateTimeOffset now) { lock (gate) Rec(key).Archived = now; SaveRecords(); }
    public void ShowHidden() { lock (gate) foreach (var r in Records.Jobs.Values) r.Hidden = false; SaveRecords(); }
    public void MarkFinished(string key, DateTimeOffset now)
    {
        lock (gate)
        {
            if (Local.Hand.Find(h => "hand:" + h.Id == key) is { } hand) hand.Finished ??= now;
            else if (Local.Frames.Find(f => "frames:" + f.Id == key) is { } frames) frames.Finished ??= now;
            else Rec(key).FinishedHere = now;
        }
        SaveRecords(); SaveLocal();
    }
    public void ChangeQuiet(string key, int by) { lock (gate) { var r = Rec(key); r.QuietMinutes = Math.Clamp((r.QuietMinutes ?? Settings.QuietMinutes) + by, 15, 720); } SaveRecords(); }
    public void AddByHand(string project, string name, double minutes, DateTimeOffset now)
    {
        lock (gate) Local.Hand.Add(new() { Id = NewId(), Project = JobParser.Clean(project, 80), Name = JobParser.Clean(name, 80), Low = minutes * .8, High = minutes * 1.25, Started = now });
        SaveLocal();
    }
    public void AddFrames(string name, string folder, int total, bool onlyNew, DateTimeOffset now)
    {
        lock (gate) Local.Frames.Add(new() { Id = NewId(), Name = JobParser.Clean(name, 80), Folder = folder, Total = total, OnlyNew = onlyNew, Added = now });
        SaveLocal();
    }
    static string NewId() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>Counts frames for every watched folder. Slow on big folders, so it runs in the background.</summary>
    public void ScanFrames(DateTimeOffset now)
    {
        FrameWatch[] watches; lock (gate) watches = Local.Frames.Where(f => f.Finished == null).ToArray();
        var changed = false;
        foreach (var w in watches)
        {
            var scan = FrameReader.Scan(w.Folder, now, w.OnlyNew ? w.Added : null);
            lock (gate)
            {
                scans[w.Id] = scan;
                if (w.FirstFrame == null && scan.First != null) { w.FirstFrame = scan.First; changed = true; }
                if (scan.Done >= w.Total && scan.Last != null) { w.Finished = scan.Last; changed = true; }
            }
        }
        if (changed) SaveLocal();
    }

    /// <summary>Takes in what this PC is doing by itself. Nothing here needs GitHub.</summary>
    public void SetPc(IReadOnlyList<Job> jobs, IReadOnlyList<AutoRender> renders, IReadOnlyList<EndedWork> ended, IReadOnlyList<(string Name, string Text, DateTimeOffset? Saved)> files)
    {
        var changed = false;
        lock (gate)
        {
            pcJobs = jobs; pcRenders = renders; var next = new Dictionary<string, (string, Job?, string, DateTimeOffset?)>(); var soon = DateTimeOffset.UtcNow.AddMinutes(2);
            foreach (var (name, text, at) in files)
            {
                pcFiles.TryGetValue(name, out var had); var saved = at > soon ? null : at; if (had.Text == text && had.Saved == saved) { next[name] = had; continue; }
                var job = JobParser.Parse(name, text, out var error, JobSource.Pc); next[name] = (text, job?.SavedAt(saved) ?? had.Job, error, saved);
            }
            pcFiles = next;
            foreach (var e in ended) if (Local.Ended.All(x => x.Key != e.Key)) { Local.Ended.Add(e); changed = true; }
            if (Local.Ended.Count > 300) Local.Ended = Local.Ended.OrderByDescending(e => e.Finished).Take(300).ToList();
        }
        if (changed) SaveLocal();
    }

    static Job FromEnded(EndedWork e) => new()
    { Key = e.Key, Source = JobSource.Pc, Project = e.Project, Name = e.Name, Kind = e.Kind, Chat = "On this PC", State = e.Stopped ? "stopped" : "done", Note = e.Note, Started = e.Earlier ? e.Finished.AddMinutes(-e.Minutes) : e.Started, Updated = e.Finished, Finished = e.Finished, Folder = e.Folder, Doing = "Finished" };

    /// <summary>Leaves out work that another job already shows.</summary>
    List<Job> FromPc(List<Job> others, DateTimeOffset now)
    {
        // While a job is reporting, its tool and test folders aren't jobs of their own. The PC jobs page still lists them.
        var reporting = others.Any(o => o.Source != JobSource.ByHand && !o.Ended && (o.State != "working" || (now - o.Updated).TotalMinutes < Settings.QuietMinutes));
        var busy = others.Concat(pcJobs.Where(j => !j.Key.StartsWith("cw:"))).Where(j => !j.Ended).Select(j => j.Project).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Files a job wrote just before it ended aren't new work.
        bool Leftover(Job j) => j.Changed is { } at && others.Any(o => o.Source != JobSource.ByHand && o.Ended && o.Finished is { } end && at <= end.AddMinutes(3) && j.Started <= end && (j.Helper || o.Project.Equals(j.Project, StringComparison.OrdinalIgnoreCase)));
        return pcJobs.Where(j => !(reporting && j.Helper) && !Leftover(j)).Where(j => j.Key.StartsWith("cw:") ? !busy.Contains(j.Project)
            : !j.Key.StartsWith("cc:") || !others.Any(o => o.Key.StartsWith("file:") && !o.Ended && o.Updated >= j.Started && o.Project.Equals(j.Project, StringComparison.OrdinalIgnoreCase))).ToList();
    }

    internal void SetScan(string id, FrameScan scan) { lock (gate) scans[id] = scan; }

    public Snapshot Read(DateTimeOffset now)
    {
        lock (gate)
        {
            var jobs = new List<Job>(); var broken = new List<string>();
            KeyValuePair<string, CachedFile>[] files; lock (Cache) files = Cache.Files.ToArray();
            foreach (var (name, file) in files)
            {
                if (!parsed.TryGetValue(name, out var p) || p.Sha != file.Sha)
                {
                    var j = JobParser.Parse(name, file.Text, out var error);
                    if (j == null && file.LastGoodText != null) j = JobParser.Parse(name, file.LastGoodText, out _);
                    parsed[name] = p = (file.Sha, j, error);
                }
                if (p.Error.Length > 0) broken.Add($"{name}: {Say.Lower(p.Error)}");
                if (p.Job != null) jobs.Add(p.Job);
            }
            jobs.AddRange(Local.Hand.Select(FromHand));
            foreach (var (name, f) in pcFiles) { if (f.Error.Length > 0) broken.Add($"{name}: {Say.Lower(f.Error)}"); if (f.Job == null) continue;
                // The same job reported in both places shows once, with the newest news.
                var twin = jobs.FindIndex(j => j.Key == "gh:" + f.Job.Key["file:".Length..]); if (twin < 0) jobs.Add(f.Job); else if (f.Job.Updated >= jobs[twin].Updated) jobs[twin] = f.Job;
            }
            jobs.AddRange(FromPc(jobs, now)); jobs.AddRange(Local.Ended.Select(FromEnded));
            var renders = pcRenders.Where(a => Local.Frames.All(f => f.Finished != null || !string.Equals(f.Folder, a.Watch.Folder, StringComparison.OrdinalIgnoreCase))).ToList();
            foreach (var old in Records.Jobs.Keys.Where(k => k[..Math.Min(3, k.Length)] is "cc:" or "pc:" or "cw:").Except(jobs.Select(j => j.Key).Concat(renders.Select(a => a.Watch.Id))).ToList()) Records.Jobs.Remove(old);

            var reopened = false; for (var i = 0; i < jobs.Count; i++) if (jobs[i].Key.StartsWith("gh:") || jobs[i].Key.StartsWith("file:")) jobs[i] = Run(jobs[i], ref reopened);
            if (reopened) { store?.Save("local.json", Local); store?.Save("records.json", Records); jobs.RemoveAll(j => Local.Ended.Any(e => e.Key == j.Key)); jobs.AddRange(Local.Ended.Select(FromEnded)); }

            var past = jobs.Where(j => j.State == "done").Select(j => new PastJob(j.Key, j.Project, j.Name, j.Kind, j.ActiveTotal(now), j.Steps.Count)).ToList();
            var bias = ChatBias(jobs);
            var rows = new List<JobRow>(); var history = new List<PastRow>(); var all = new List<PastRow>(); var earlier = Local.Ended.Where(e => e.Earlier).Select(e => e.Key).ToHashSet(); var hidden = 0; var changed = false;

            foreach (var j in jobs)
            {
                var rec = Rec(j.Key);
                var here = rec.FinishedHere is { } f && !j.Ended && j.Updated <= f ? rec.FinishedHere : null;
                var next = here == null ? MovedOn(j, jobs) : null;
                var ended = j.Finished ?? here ?? next?.Started;
                var est = ended == null ? Estimator.For(j, past, j.Source == JobSource.ByHand ? 1 : bias, now) : null;
                changed |= Remember(j, rec, est, now);
                if (rec.Hidden && ended == null) { hidden++; continue; }
                if (ended is { } end)
                {
                    var row = Past(j, rec, end, here != null, now, next?.Name); all.Add(row);
                    if (rec.Hidden || rec.Archived >= end || earlier.Contains(j.Key) || j.State == "stopped" || next != null || (now - end).TotalMinutes > DoneStaysMinutes) { history.Add(row); continue; }
                }
                // Without news the last guess is still worth showing, as it stood when the chat last reported.
                var then = ended == null ? Estimator.For(j, past, j.Source == JobSource.ByHand ? 1 : bias, j.Updated) : null;
                rows.Add(Row(j, rec, est, ended, now, then, ended == null ? Ahead(j, jobs) : null));
            }
            foreach (var w in Local.Frames)
            {
                var key = "frames:" + w.Id; var rec = Rec(key);
                if (rec.Hidden && w.Finished == null) { hidden++; continue; }
                scans.TryGetValue(w.Id, out var scan);
                var est = scan == null || w.Finished != null ? null : FrameReader.Left(scan, w.Total, now);
                var from = w.FirstFrame ?? w.Added; var used = ((w.Finished ?? now) - from).TotalMinutes;
                if (est != null && rec.FirstLow == null) { rec.FirstLow = used + est.Low; rec.FirstHigh = used + est.High; changed = true; }
                if (w.Finished is { } end)
                {
                    var row = new PastRow(key, false, w.Name, "Frames", Say.When(end, now), First(rec), Say.Span(used), Compare(rec, used), end); all.Add(row);
                    if (rec.Hidden || rec.Archived >= end || (now - end).TotalMinutes > DoneStaysMinutes) { history.Add(row); continue; }
                }
                rows.Add(FrameRow(key, w, scan, est, rec, used, now));
            }
            foreach (var a in renders)
            {
                var rec = Rec(a.Watch.Id); if (rec.Hidden) { hidden++; continue; }
                var est = FrameReader.Left(a.Scan, a.Watch.Total, now); var used = (now - a.Watch.Added).TotalMinutes;
                if (est != null && rec.FirstLow == null) { rec.FirstLow = used + est.Low; rec.FirstHigh = used + est.High; changed = true; }
                rows.Add(FrameRow(a.Watch.Id, a.Watch, a.Scan, est, rec, used, now) with { Name = a.Name, Chat = "Blender on this PC", Source = JobSource.Pc });
            }
            if (changed) store?.Save("records.json", Records);

            rows = rows.OrderBy(r => r.Status).ThenBy(r => r.MidMinutes ?? double.MaxValue).ThenByDescending(r => r.EndedAt).ThenBy(r => r.Project).ThenBy(r => r.Name).ToList();
            return new(rows, history.OrderByDescending(h => h.At).ToList(), broken, hidden, all.OrderByDescending(h => h.At).ToList());
        }
    }

    /// <summary>
    /// Notices when a finished job is worked on again. The finished run is kept in history and the job starts
    /// counting afresh, so a gap of days is never taken for working time.
    /// </summary>
    Job Run(Job j, ref bool changed)
    {
        var rec = Rec(j.Key); if (rec.RunStart is { } from && from > j.Started) j = j.From(from);
        if (rec.LastRun is { } last && (!j.Ended || j.Started >= last.Finished && j.Finished > last.Finished))
        {
            last.Key = $"old:{j.Key}@{last.Finished.ToUnixTimeSeconds()}"; last.Earlier = true;
            if (Local.Ended.All(e => e.Key != last.Key)) { Local.Ended.Add(last); Records.Jobs[last.Key] = new() { FirstLow = rec.FirstLow, FirstHigh = rec.FirstHigh, Told = "Done" }; }
            rec.LastRun = null; rec.FirstLow = rec.FirstHigh = rec.FirstChatMid = rec.FirstChatAt = null; rec.Told = null; rec.Archived = rec.FinishedHere = null; rec.Hidden = false; rec.RunStart = null; changed = true;
            if (j.Started <= last.Finished) { var again = j.Updated > last.Finished ? j.Updated : last.Finished; rec.RunStart = again; j = j.From(again); }
        }
        if (j.Ended && (rec.LastRun == null || rec.LastRun.Finished != j.Finished))
        { rec.LastRun = new() { Key = j.Key, Project = j.Project, Name = j.Name, Kind = j.Kind, Note = j.Note, Started = j.Started, Finished = j.Finished!.Value, Stopped = j.State == "stopped", Steps = j.Steps.Count, Minutes = j.ActiveTotal(j.Finished.Value), Folder = j.Folder }; changed = true; }
        return j;
    }

    static Job FromHand(HandJob h) => new()
    {
        Key = "hand:" + h.Id, Source = JobSource.ByHand, Project = h.Project.Length > 0 ? h.Project : h.Name, Name = h.Project.Length > 0 ? h.Name : "",
        State = h.Finished == null ? "working" : "done", Started = h.Started, Updated = h.Started, Finished = h.Finished, LeftLow = h.Low, LeftHigh = h.High,
    };

    /// <summary>How far off chats' own first estimates have been. 1 means spot on, 2 means jobs took twice as long.</summary>
    double ChatBias(List<Job> jobs)
    {
        var ratios = jobs.Where(j => j.State == "done" && j.Source == JobSource.GitHub).OrderByDescending(j => j.Finished).Select(j =>
        {
            var r = Rec(j.Key);
            return r.FirstChatMid is > 1 && r.FirstChatAt is { } at ? (j.ActiveTotal(j.Finished!.Value) - at) / r.FirstChatMid.Value : double.NaN;
        }).Where(x => double.IsFinite(x) && x > 0).Take(12).ToList();
        return ratios.Count < 3 ? 1 : Math.Clamp(Estimator.Median(ratios), .4, 2.5);
    }

    static bool Remember(Job j, JobRecord rec, Estimate? est, DateTimeOffset now)
    {
        var changed = false; var used = j.ActiveTotal(now);
        if (est != null && rec.FirstLow == null) { rec.FirstLow = used + est.Low; rec.FirstHigh = used + est.High; changed = true; }
        if (rec.FirstChatMid == null && !j.Ended && j.LeftLow is { } lo && j.LeftHigh is { } hi)
        { rec.FirstChatMid = (lo + hi) / 2; rec.FirstChatAt = j.ActiveMinutes(j.Started, j.Updated); changed = true; }
        return changed;
    }

    static string First(JobRecord r) => r.FirstLow is { } a && r.FirstHigh is { } b ? Say.Range(a, b) : "Not recorded";
    static string Compare(JobRecord r, double real) => r.FirstLow is not { } a || r.FirstHigh is not { } b ? ""
        : real > b + 1 ? $"{Say.Span(real - b)} over" : real < a - 1 ? $"{Say.Span(a - real)} under" : "Within the estimate";

    /// <summary>A job still waiting for an answer when its own chat has since started a newer one: the wait is over. If the old job reports again, it comes back.</summary>
    static Job? MovedOn(Job j, List<Job> jobs) => j.State is not ("needs_me" or "stuck") || j.Chat.Length == 0 || !Reported(j) ? null
        : jobs.Where(o => o.Key != j.Key && Reported(o) && o.Started > j.Updated && o.Project.Equals(j.Project, StringComparison.OrdinalIgnoreCase) && o.Chat.Equals(j.Chat, StringComparison.OrdinalIgnoreCase)).MinBy(o => o.Started);
    /// <summary>The job this chat has reported on since. A chat does one job at a time, so an older one that is silent is waiting its turn.</summary>
    static Job? Ahead(Job j, List<Job> jobs) => j.State != "working" || j.Chat.Length == 0 || !Reported(j) ? null
        : jobs.Where(o => o.Key != j.Key && !o.Ended && Reported(o) && o.Updated > j.Updated && o.Project.Equals(j.Project, StringComparison.OrdinalIgnoreCase) && o.Chat.Equals(j.Chat, StringComparison.OrdinalIgnoreCase)).MaxBy(o => o.Updated);
    static bool Reported(Job j) => j.Key.StartsWith("gh:") || j.Key.StartsWith("file:");

    static PastRow Past(Job j, JobRecord rec, DateTimeOffset end, bool here, DateTimeOffset now, string? next)
    {
        var real = j.ActiveMinutes(j.Started, end); var stopped = j.State == "stopped" || next != null;
        return new(j.Key, stopped, j.Project, j.Name, Say.When(end, now), First(rec), Say.Span(real),
            next != null ? $"Moved on to {next}" : stopped ? j.Steps.Count > 0 ? $"Stopped at step {j.CurrentStep} of {j.Steps.Count}" : "Stopped" : here ? "Marked finished by you" : Compare(rec, real), end);
    }

    JobRow Row(Job j, JobRecord rec, Estimate? est, DateTimeOffset? ended, DateTimeOffset now, Estimate? then, Job? ahead)
    {
        var quiet = rec.QuietMinutes ?? Settings.QuietMinutes;
        var status = ended != null ? JobStatus.Done : j.State switch
        {
            "needs_me" => JobStatus.NeedsYou, "stuck" => JobStatus.Stuck,
            _ => j.Source != JobSource.ByHand && (now - j.Updated).TotalMinutes >= quiet ? ahead != null ? JobStatus.Held : JobStatus.Quiet : JobStatus.Working,
        };
        if (status is JobStatus.Quiet or JobStatus.Held) est = then;
        var used = j.ActiveMinutes(j.Started, ended ?? now);
        var n = j.Steps.Count; var took = Estimator.StepMinutes(j);
        var here = j.ActiveMinutes(Estimator.CurrentStepStart(j), now);

        // Expected length of the current step: what is left, shared over the steps still to do.
        double part = 0;
        if (est != null && n > 0)
        {
            var known = took.Where(t => t != null).Select(t => t!.Value).ToList();
            var each = known.Count > 0 ? known.Average() : (est.Mid + here) / Math.Max(1, n - j.CurrentStep + 1);
            part = Math.Clamp(here / Math.Max(1, Math.Max(each, here * 1.08)), .04, .94);
        }
        var segments = new List<Segment>(); var steps = new List<StepRow>();
        for (var i = 0; i < n; i++)
        {
            var mark = ended != null || i < j.CurrentStep - 1 ? StepMark.Finished : i == j.CurrentStep - 1 ? StepMark.Current : StepMark.Next;
            segments.Add(new(mark == StepMark.Finished ? 1 : mark == StepMark.Current ? part : 0, mark == StepMark.Current));
            steps.Add(new(i + 1, j.Steps[i].Name, mark, mark == StepMark.Next ? "" : mark == StepMark.Current ? Say.Span(here) + " so far" : took[i] is { } t ? Say.Span(t) : ""));
        }
        var whole = est == null ? (double?)null : used / Math.Max(.1, used + est.Mid);
        if (n == 0) segments.Add(new(ended != null ? 1 : j.Source == JobSource.ByHand ? whole ?? 0 : 0, ended == null));

        var stepText = ended != null ? n > 0 && j.State == "done" ? $"All {n} steps finished" : "Finished"
            : n > 0 ? $"Step {j.CurrentStep} of {n}: {j.Steps[j.CurrentStep - 1].Name}" : j.Source == JobSource.ByHand ? "Added by you" : j.Doing.Length > 0 ? j.Doing : "No step list";
        var late = ended == null && status is not (JobStatus.Quiet or JobStatus.Held) && rec.FirstHigh is { } fh && used > fh + 1 ? $"{Say.Span(used - fh)} past its first estimate" : "";
        var range = est == null ? "No estimate" : Say.Range(est.Low, est.High);
        // Scripts and changing folders have no end the app could know, so they show how long they have been going.
        var open = est == null && n == 0 && (j.Key.StartsWith("pc:") || j.Key.StartsWith("cw:")); var going = $"or {Say.Span((now - j.Started).TotalMinutes)}, no set end";
        var (left, hint, finish) = status switch
        {
            JobStatus.Done => ("Finished", Say.Lower(Say.Ended(ended!.Value, now)), Say.Ended(ended.Value, now)),
            JobStatus.NeedsYou => (range, est == null ? "waiting for you" : "left once you answer", "After you answer"),
            JobStatus.Stuck => (range, est == null ? "waiting for a fix" : "left once it is fixed", "After it is fixed"),
            JobStatus.Quiet => (range, (est == null ? "last heard " : "guess from ") + Say.When(j.Updated, now), "Last heard " + Say.When(j.Updated, now)),
            JobStatus.Held => (range, "once it starts again", $"After {ahead!.Name}"),
            _ => open ? (j.Kind == "folder" ? "Active" : "Running", "f" + going, "F" + going) : est == null ? (range, "not enough to estimate yet", "Not enough to estimate yet") : (range, Say.Lower(Say.Around(now, est.Mid)), Say.Around(now, est.Mid)),
        };
        var silent = $"Quiet for {Say.Span((now - j.Updated).TotalMinutes)}, may have stopped";
        return new()
        {
            Key = j.Key, Event = status switch { JobStatus.Done => "Done", JobStatus.Quiet => $"Quiet {j.Updated.UtcTicks}", _ => $"{status} {(j.Waits.LastOrDefault(w => w.To == null)?.From ?? j.Updated).UtcTicks}" },
            EndedAt = ended, Source = j.Source, Status = status, Word = Word(status), Project = j.Project, Name = j.Name,
            Chat = j.Source == JobSource.ByHand ? "Added by you on this PC" : j.Chat, Step = stepText, Count = ended != null ? $"{n}/{n}" : n > 0 ? $"{j.CurrentStep}/{n}" : "",
            Note = status == JobStatus.Quiet ? silent + (j.Note.Length > 0 ? $". Last note: {j.Note}" : "") : j.Note,
            Line = status switch { JobStatus.Quiet => silent, JobStatus.Held => $"Waiting while the chat works on {ahead!.Name}", JobStatus.NeedsYou or JobStatus.Stuck => j.Note, JobStatus.Done => rec.FirstLow != null ? "First estimate was " + Say.Lower(First(rec)) : j.Note, _ => late.Length > 0 ? late : j.Note },
            Left = left, LeftHint = hint, Finish = finish, Running = Say.Span(((ended ?? now) - j.Started).TotalMinutes), Late = late,
            FirstEstimate = rec.FirstLow == null ? "" : First(rec), LastUpdate = j.Source == JobSource.ByHand ? "" : Say.When(j.Updated, now),
            Used = status is JobStatus.Quiet or JobStatus.Held ? null : ended != null ? 1 : whole, MidMinutes = status == JobStatus.Working ? est?.Mid : null, LowMinutes = status == JobStatus.Working ? est?.Low : null, HighMinutes = status == JobStatus.Working ? est?.High : null,
            Progress = ended != null ? 1 : n > 0 ? (j.CurrentStep - 1 + part) / n : whole ?? 0, QuietMinutes = quiet,
            Link = BranchLink(j), Folder = j.Folder, Segments = segments, Steps = steps,
        };
    }

    JobRow FrameRow(string key, FrameWatch w, FrameScan? scan, Estimate? est, JobRecord rec, double used, DateTimeOffset now)
    {
        var done = w.Finished != null ? w.Total : Math.Min(scan?.Done ?? 0, w.Total); var part = w.Total > 0 ? (double)done / w.Total : 0;
        var quiet = rec.QuietMinutes ?? Settings.QuietMinutes; var last = scan?.Last ?? w.Added;
        if (last < w.Added) last = w.Added;
        var status = w.Finished != null ? JobStatus.Done : (now - last).TotalMinutes >= quiet ? JobStatus.Quiet : JobStatus.Working;
        var speed = scan?.SecondsEach is { } s ? s < 90 ? $"One frame every {(s < 10 ? s.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : Math.Round(s))} seconds lately" : $"One frame every {Say.Span(s / 60)} lately" : "Waiting for more frames";
        var late = w.Finished == null && rec.FirstHigh is { } fh && used > fh + 1 ? $"{Say.Span(used - fh)} past its first estimate" : "";
        var note = scan?.Problem ?? (status == JobStatus.Quiet ? $"No new frame for {Say.Span((now - last).TotalMinutes)}, may have stopped" : status == JobStatus.Done ? "First estimate was " + Say.Lower(First(rec)) : late.Length > 0 ? late : speed);
        return new()
        {
            Key = key, Event = status == JobStatus.Quiet ? $"Quiet {last.UtcTicks}" : status.ToString(), Source = JobSource.Frames, Status = status, Word = Word(status), Project = w.Name, Name = "Frames", Chat = "On this PC: " + w.Folder,
            Step = w.Finished != null ? $"All {w.Total} frames finished" : $"Frame {done} of {w.Total}", Count = $"{Math.Floor(part * 100)}%", Note = note, Line = note,
            Left = status == JobStatus.Done ? "Finished" : status == JobStatus.Quiet ? "Unknown" : est == null ? "No estimate" : Say.Range(est.Low, est.High),
            LeftHint = status == JobStatus.Done ? Say.Lower(Say.Ended(w.Finished!.Value, now)) : status == JobStatus.Quiet ? "no new frames" : est == null ? "not enough to estimate yet" : Say.Lower(Say.Around(now, est.Mid)),
            EndedAt = w.Finished, Finish = status == JobStatus.Done ? Say.Ended(w.Finished!.Value, now) : status == JobStatus.Quiet ? "Last frame " + Say.When(last, now) : est == null ? "Not enough to estimate yet" : Say.Around(now, est.Mid),
            Running = Say.Span(used), Late = late, FirstEstimate = rec.FirstLow == null ? "" : First(rec), LastUpdate = scan?.Last is { } l ? Say.When(l, now) : "",
            Used = status == JobStatus.Done ? 1 : status == JobStatus.Quiet || est == null ? null : used / Math.Max(.1, used + est.Mid), MidMinutes = status == JobStatus.Working ? est?.Mid : null, LowMinutes = status == JobStatus.Working ? est?.Low : null, HighMinutes = status == JobStatus.Working ? est?.High : null,
            Progress = part, QuietMinutes = quiet, Folder = w.Folder, Segments = [new(part, w.Finished == null)],
        };
    }

    public static string Word(JobStatus s) => s switch
    { JobStatus.NeedsYou => "Needs you", JobStatus.Stuck => "Stuck", JobStatus.Quiet => "No update", JobStatus.Working => "Working", JobStatus.Held => "On hold", JobStatus.Done => "Done", _ => "Stopped" };

    /// <summary>A link to the branch, always on github.com whatever the job file says.</summary>
    public static string? BranchLink(Job j)
    {
        var parts = (j.Repo ?? "").Split('/');
        if (parts.Length != 2 || parts.Any(p => p.Length == 0 || p is "." or ".." || p.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')))) return null;
        var home = $"https://github.com/{parts[0]}/{parts[1]}";
        return string.IsNullOrEmpty(j.Branch) ? home : home + "/tree/" + string.Join("/", j.Branch.Split('/').Where(p => p is not ("" or "." or "..")).Select(Uri.EscapeDataString));
    }

    /// <summary>News since the last look, once per event. The very first look stays silent.</summary>
    public IReadOnlyList<Notice> News(Snapshot snap, DateTimeOffset now)
    {
        var news = new List<Notice>();
        lock (gate)
        {
            if (!Records.Started && snap.Jobs.Count == 0 && snap.Past.Count == 0) return news;
            var changed = !Records.Started;
            foreach (var r in snap.Jobs)
            {
                if (r.Status is JobStatus.Working or JobStatus.Held) continue;
                var rec = Rec(r.Key);
                if (rec.Told == r.Event) continue;
                rec.Told = r.Event; changed = true;
                if (r.EndedAt is { } end && (now - end).TotalMinutes > StillNewsMinutes) continue;   // finished while the app was closed long ago
                var title = (r.Name.Length > 0 && r.Source is not JobSource.Frames ? $"{r.Project}, {r.Name}" : r.Project) + r.Status switch
                { JobStatus.NeedsYou => " needs you", JobStatus.Stuck => " is stuck", JobStatus.Quiet => " may have stopped", _ => " is done" };
                news.Add(new(r.Key, r.Status, title, r.Status == JobStatus.Done ? $"Finished {Say.Lower(r.Finish)} after {r.Running}" : r.Line.Length > 0 ? r.Line : r.Step));
            }
            if (!Records.Started) { Records.Started = true; news.Clear(); }
            if (changed) store?.Save("records.json", Records);
        }
        return news;
    }
}
