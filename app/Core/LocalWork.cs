using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ProjectTracker.Core;

/// <summary>A program seen running on this PC.</summary>
public sealed record RunningProgram(int Id, string Name, DateTimeOffset Started, string CommandLine);

/// <summary>Work that ended on this PC, kept so it shows in history and improves later estimates.</summary>
public sealed class EndedWork
{
    public string Key { get; set; } = ""; public string Project { get; set; } = ""; public string Name { get; set; } = ""; public string Kind { get; set; } = ""; public string Note { get; set; } = "";
    public DateTimeOffset Started { get; set; } public DateTimeOffset Finished { get; set; } public bool Stopped { get; set; } public int Steps { get; set; } public double Minutes { get; set; } public string? Folder { get; set; }
    /// <summary>An earlier run of a job that was picked up again. Goes straight to history.</summary>
    public bool Earlier { get; set; }
}

public sealed record AutoRender(FrameWatch Watch, FrameScan Scan, string Name);

/// <summary>Splits a Windows command line the way programs see it.</summary>
public static class CommandLine
{
    public static List<string> Split(string line)
    {
        var parts = new List<string>(); var b = new StringBuilder(); bool quoted = false, any = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (c == '\\') { var n = 0; while (i < line.Length && line[i] == '\\') { n++; i++; } if (i < line.Length && line[i] == '"') { b.Append('\\', n / 2); if (n % 2 == 1) { b.Append('"'); any = true; continue; } } else b.Append('\\', n); i--; any = true; continue; }
            if (c == '"') { quoted = !quoted; any = true; continue; }
            if (char.IsWhiteSpace(c) && !quoted) { if (any || b.Length > 0) parts.Add(b.ToString()); b.Clear(); any = false; continue; }
            b.Append(c);
        }
        if (any || b.Length > 0) parts.Add(b.ToString());
        return parts;
    }
    /// <summary>File name of a Windows or other path, whatever system this runs on.</summary>
    public static string FileName(string path) => path.TrimEnd('\\', '/').Split('\\', '/')[^1];
    public static string Folder(string path) { var i = path.LastIndexOfAny(['\\', '/']); return i < 0 ? "" : path[..i]; }
}

/// <summary>What a Blender or ffmpeg command line says it is doing.</summary>
public sealed record ProgramJob(string Title, string? OutputFolder, int? FirstFrame, int? LastFrame, string? ProjectPath)
{
    public static ProgramJob? Blender(string line)
    {
        var a = CommandLine.Split(line); if (!a.Any(x => x is "-b" or "--background")) return null;   // a window someone is working in is not a job
        string? blend = null, script = null, output = null; int? from = null, to = null; var anim = false;
        for (var i = 1; i < a.Count; i++)
        {
            var next = i + 1 < a.Count ? a[i + 1] : "";
            switch (a[i])
            {
                case "--": i = a.Count; break;
                case "-a" or "--render-anim": anim = true; break;
                case "-o" or "--render-output": output = next; i++; break;
                case "-s" or "--frame-start": from = Number(next); i++; break;
                case "-e" or "--frame-end": to = Number(next); i++; break;
                case "-P" or "--python": script = next; i++; break;
                case "-f" or "--render-frame": anim = true; if (Regex.Match(next, @"^(\d+)\.\.(\d+)$") is { Success: true } m) { from = int.Parse(m.Groups[1].Value); to = int.Parse(m.Groups[2].Value); } i++; break;
                default: if (blend == null && a[i].EndsWith(".blend", StringComparison.OrdinalIgnoreCase)) blend = a[i]; break;
            }
        }
        string? folder = null;
        if (output is { Length: > 0 })
        {
            if (output.StartsWith("//")) output = blend != null && Rooted(blend) ? CommandLine.Folder(blend) + "\\" + output[2..].Replace('/', '\\') : null;
            if (output != null && Rooted(output)) folder = output.EndsWith('\\') || output.EndsWith('/') ? output.TrimEnd('\\', '/') : CommandLine.Folder(output);
        }
        var title = script != null ? "Run " + CommandLine.FileName(script) : blend != null ? (anim ? "Render " : "Open ") + CommandLine.FileName(blend) : "Background job";
        return new(title, anim ? folder : null, from ?? (to != null ? 1 : null), to, new[] { blend, script, output }.FirstOrDefault(p => p != null && Rooted(p)));
    }

    public static ProgramJob? Ffmpeg(string line)
    {
        var a = CommandLine.Split(line); if (a.Count < 3) return null;
        var output = a[^1]; if (output.StartsWith('-') || output.StartsWith("pipe:") || output is "NUL" or "/dev/null") return new("Convert video", null, null, null, a.FirstOrDefault(Rooted));
        return new("Make " + CommandLine.FileName(output), null, null, null, Rooted(output) ? output : a.Skip(1).FirstOrDefault(Rooted));
    }
    static bool Rooted(string p) => Regex.IsMatch(p, @"^([A-Za-z]:[\\/]|\\\\|/[^/])");
    static int? Number(string s) => int.TryParse(s, out var n) && n is >= 0 and < 10_000_000 ? n : null;
}

/// <summary>What one Claude Code session on this PC is doing, from its own record of the session.</summary>
public sealed class CodeSession
{
    public string Id = "", Folder = "", Branch = "", Title = "", FirstPrompt = "", LastText = "", Doing = "";
    public DateTimeOffset? TurnStart, LastEvent, Ended; public bool Interrupted; public string? Question;
    public readonly List<Todo> Todos = [];
    public sealed class Todo { public string Id = "", Name = ""; public string State = "pending"; public DateTimeOffset? Finished; }
    internal long Offset; int made;

    /// <summary>Reads one line. The layout can change between versions, so anything unfamiliar is skipped.</summary>
    public void Line(string line)
    {
        JsonDocument doc; try { doc = JsonDocument.Parse(line, new() { MaxDepth = 128 }); } catch (JsonException) { return; }
        using (doc)
        {
            var r = doc.RootElement; if (r.ValueKind != JsonValueKind.Object) return;
            foreach (var t in new[] { "customTitle", "aiTitle", "title" }) if (Text(r, t) is { Length: > 0 } title && (t == "customTitle" || !named)) { Title = JobParser.Clean(title, 80); named |= t == "customTitle"; }
            if (Text(r, "summary") is { Length: > 0 } sum && Title.Length == 0) Title = JobParser.Clean(sum, 80);
            if (r.TryGetProperty("isSidechain", out var side) && side.ValueKind == JsonValueKind.True) { Seen(r); return; }
            if (Text(r, "cwd") is { Length: > 0 } cwd) Folder = cwd; if (Text(r, "gitBranch") is { Length: > 0 } g) Branch = g;
            var at = Seen(r); var type = Text(r, "type");
            if (type == "system" && Text(r, "subtype") == "turn_duration") { Ended ??= at; return; }
            if (at is not { } now || !r.TryGetProperty("message", out var m) || m.ValueKind != JsonValueKind.Object) return;
            var meta = r.TryGetProperty("isMeta", out var im) && im.ValueKind == JsonValueKind.True;
            if (type == "user") User(m, now, meta); else if (type == "assistant") Assistant(m, now);
        }
    }
    bool named;
    DateTimeOffset? Seen(JsonElement r) { if (Text(r, "timestamp") is { } s && DateTimeOffset.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t)) { if (LastEvent == null || t > LastEvent) LastEvent = t; return t; } return null; }

    void User(JsonElement m, DateTimeOffset now, bool meta)
    {
        string? said = null; var result = false;
        if (m.TryGetProperty("content", out var c))
            if (c.ValueKind == JsonValueKind.String) said = c.GetString();
            else if (c.ValueKind == JsonValueKind.Array) foreach (var x in c.EnumerateArray())
                {
                    if (Text(x, "type") == "text") said ??= Text(x, "text"); if (Text(x, "type") != "tool_result") continue; result = true; Question = null;
                    if (Regex.Match(x.TryGetProperty("content", out var o) ? o.ToString() : "", @"Task #(\w+) created") is { Success: true } made && Todos.LastOrDefault(t => t.Id.StartsWith('?')) is { } open) (Todos.FirstOrDefault(t => t.Id.StartsWith('?')) ?? open).Id = made.Groups[1].Value;
                }
        if (said == null || result && said.Length == 0 || meta) return;
        if (said.StartsWith("[Request interrupted")) { Ended = now; Interrupted = true; Question = null; return; }
        if (result || said.StartsWith("<local-command") || said.StartsWith("<command-name>/") && Regex.IsMatch(said, "/(clear|model|config|cost|usage|help|status|exit|compact)<")) return;
        TurnStart = now; Ended = null; Interrupted = false; Question = null; Doing = LastText = ""; Todos.RemoveAll(t => t.State == "completed"); if (FirstPrompt.Length == 0 && !said.StartsWith('<')) FirstPrompt = JobParser.Clean(said, 60);
    }

    void Assistant(JsonElement m, DateTimeOffset now)
    {
        Ended = Text(m, "stop_reason") is "end_turn" or "stop_sequence" ? now : null; Interrupted = false;
        if (!m.TryGetProperty("content", out var c) || c.ValueKind != JsonValueKind.Array) return;
        foreach (var x in c.EnumerateArray())
        {
            if (Text(x, "type") == "text" && Text(x, "text") is { Length: > 0 } t) LastText = JobParser.Clean(t.Split('\n').FirstOrDefault(l => l.Trim().Length > 0) ?? "", 140);
            if (Text(x, "type") != "tool_use" || !x.TryGetProperty("input", out var i) || i.ValueKind != JsonValueKind.Object) continue;
            switch (Text(x, "name"))
            {
                case "TodoWrite" when i.TryGetProperty("todos", out var list) && list.ValueKind == JsonValueKind.Array:
                    var fresh = new List<Todo>();
                    foreach (var d in list.EnumerateArray().Take(60)) { var name = JobParser.Clean(Text(d, "content"), 120); var state = Text(d, "status") ?? "pending"; var was = Todos.FirstOrDefault(o => o.Name == name); fresh.Add(new() { Id = "w", Name = name, State = state, Finished = state == "completed" ? was?.Finished ?? now : null }); if (state == "in_progress") Doing = JobParser.Clean(Text(d, "activeForm"), 120); }
                    Todos.Clear(); Todos.AddRange(fresh); break;
                case "TaskCreate": Todos.Add(new() { Id = "?" + ++made, Name = JobParser.Clean(Text(i, "subject"), 120) }); break;
                case "TaskUpdate":
                    var id = Text(i, "taskId"); if (Todos.FirstOrDefault(o => o.Id == id) is not { } todo) break; if (Text(i, "status") is not { } s) break;
                    if (s == "deleted") Todos.Remove(todo); else { todo.State = s; todo.Finished = s == "completed" ? todo.Finished ?? now : null; if (s == "in_progress") Doing = JobParser.Clean(Text(i, "activeForm"), 120); } break;
                case "AskUserQuestion": Question = i.TryGetProperty("questions", out var q) && q.ValueKind == JsonValueKind.Array && q.GetArrayLength() > 0 ? JobParser.Clean(Text(q[0], "question"), 200) : "It has a question for you"; break;
                case "ExitPlanMode": Question = "It has a plan for you to check"; break;
            }
        }
    }
    static string? Text(JsonElement o, string n) => o.ValueKind == JsonValueKind.Object && o.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>Follows Claude Code's session records on this PC. Reads only what was added since last time, and never writes.</summary>
public sealed class CodeSessions(string folder)
{
    const int Most = 6_000_000;
    readonly Dictionary<string, CodeSession> known = [];

    public IReadOnlyList<(CodeSession Session, DateTimeOffset Active)> Scan(DateTimeOffset now, double hours = 24)
    {
        var list = new List<(CodeSession, DateTimeOffset)>(); if (!Directory.Exists(folder)) return list;
        var quiet = new EnumerationOptions { IgnoreInaccessible = true };
        foreach (var dir in new DirectoryInfo(folder).EnumerateDirectories("*", quiet))
            foreach (var f in Safe(() => dir.GetFiles("*.jsonl", quiet), []))
            {
                DateTimeOffset at = f.LastWriteTimeUtc; if ((now - at).TotalHours > hours) { known.Remove(f.FullName); continue; }
                if (!known.TryGetValue(f.FullName, out var s)) known[f.FullName] = s = new() { Id = Path.GetFileNameWithoutExtension(f.Name) };
                Safe(() => { Follow(f, s); return 0; }, 0);
                // Helpers a session starts write their own files, so a busy session is not mistaken for a quiet one.
                var side = new DirectoryInfo(Path.Combine(dir.FullName, s.Id, "subagents")); if (side.Exists) foreach (var h in Safe(() => side.GetFiles("*.jsonl", quiet), [])) if (h.LastWriteTimeUtc > at) at = h.LastWriteTimeUtc;
                list.Add((s, at));
            }
        return list;
    }

    static void Follow(FileInfo f, CodeSession s)
    {
        if (f.Length < s.Offset) s.Offset = 0; if (f.Length == s.Offset) return;
        using var file = new FileStream(f.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (s.Offset == 0 && file.Length > Most) { Read(file, s, 200_000); s.Offset = file.Length - Most; Skip(file, s); }
        Read(file, s, long.MaxValue);
    }
    static void Skip(FileStream file, CodeSession s) { file.Position = s.Offset; int b; while ((b = file.ReadByte()) >= 0 && b != '\n') { } s.Offset = file.Position; }
    static void Read(FileStream file, CodeSession s, long most)
    {
        file.Position = s.Offset; var chunk = new byte[1 << 16]; var line = new MemoryStream(); long done = 0; int n;
        while (done < most && (n = file.Read(chunk, 0, chunk.Length)) > 0)
        {
            var from = 0; for (var i = 0; i < n; i++) if (chunk[i] == '\n') { line.Write(chunk, from, i - from); if (line.Length is > 1 and < 30_000_000) s.Line(Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length)); s.Offset += line.Length + 1; line.SetLength(0); from = i + 1; }
            line.Write(chunk, from, n - from); done += n;   // half a line stays unread until the rest arrives
        }
    }
    static T Safe<T>(Func<T> f, T other) { try { return f(); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return other; } }
}

/// <summary>Puts together everything this PC is doing by itself: Claude Code, background renders and changing project folders.</summary>
public sealed class LocalWatcher(string workFolder)
{
    public const double WorthKeeping = 5, FolderQuiet = 10;
    readonly Dictionary<string, (RunningProgram Program, ProgramJob Job, string Project)> programs = []; readonly Dictionary<string, (DateTimeOffset First, bool Again)> busy = []; readonly Dictionary<string, FrameScan> frames = [];
    public List<Job> Jobs { get; private set; } = []; public List<AutoRender> Renders { get; private set; } = [];

    public string ProjectOf(string? path, string other)
    {
        if (string.IsNullOrEmpty(path)) return other; var p = path.Replace('/', '\\').TrimEnd('\\'); var w = workFolder.Replace('/', '\\').TrimEnd('\\') + "\\";
        if (p.StartsWith(w, StringComparison.OrdinalIgnoreCase)) { var first = p[w.Length..].Split('\\')[0]; if (first.Length > 0 && !first.StartsWith('.')) return first; }
        return other;
    }
    string SessionProject(string folder) { var p = folder.Replace('/', '\\'); var tree = p.IndexOf(@"\.claude\worktrees\", StringComparison.OrdinalIgnoreCase); if (tree > 0) p = p[..tree]; var name = CommandLine.FileName(p); return ProjectOf(p, name.Length > 0 ? name : "Claude Code"); }

    /// <summary>Returns work that has just ended.</summary>
    public List<EndedWork> Update(IReadOnlyList<RunningProgram> running, IReadOnlyList<(CodeSession Session, DateTimeOffset Active)> sessions, WorkScan work, bool claudeRunning, DateTimeOffset now)
    {
        var ended = new List<EndedWork>(); var jobs = new List<Job>(); var renders = new List<AutoRender>();
        foreach (var (s, active) in sessions)
        {
            if (s.TurnStart is not { } start || s.Folder.Length == 0) continue;
            var closed = s.Ended == null && !claudeRunning && (now - active).TotalMinutes > 3; var end = s.Ended ?? (closed ? active : null);
            var project = SessionProject(s.Folder); var name = s.Title.Length > 0 ? s.Title : s.FirstPrompt.Length > 0 ? s.FirstPrompt : "Session"; var key = $"cc:{s.Id}:{start.ToUnixTimeSeconds()}";
            if (end is { } e) { var stopped = closed || s.Interrupted; if ((e - start).TotalMinutes >= WorthKeeping) ended.Add(new() { Key = key, Project = project, Name = name, Kind = "claude-code", Note = closed ? "Claude Code was closed" : s.Interrupted ? "Interrupted" : s.LastText, Started = start, Finished = e, Stopped = stopped, Steps = s.Todos.Count, Minutes = (e - start).TotalMinutes, Folder = s.Folder }); continue; }
            var at = s.Todos.FindIndex(t => t.State == "in_progress"); if (at < 0) at = s.Todos.FindIndex(t => t.State != "completed"); if (at < 0) at = Math.Max(0, s.Todos.Count - 1);
            var updated = active > s.LastEvent ? active : s.LastEvent ?? active; if (updated > now) updated = now;
            jobs.Add(new()
            {
                Key = key, Source = JobSource.Pc, Project = project, Name = name, Kind = "claude-code", Chat = "Claude Code on this PC", State = s.Question != null ? "needs_me" : "working", Steps = s.Todos.Select(t => new JobStep(t.Name, t.Finished is { } f && f >= start ? f : null)).ToList(), CurrentStep = at + 1,
                Note = s.Question ?? (s.Doing.Length > 0 ? s.Doing : s.LastText), Doing = "Working in Claude Code", Started = start, Updated = updated, Waits = s.Question != null ? [new(s.LastEvent ?? updated, null)] : [], Folder = s.Folder,
            });
        }

        var here = new HashSet<string>();
        foreach (var p in running)
        {
            if ((now - p.Started).TotalSeconds < 10) continue; var job = p.Name == "blender" ? ProgramJob.Blender(p.CommandLine) : p.Name == "ffmpeg" ? ProgramJob.Ffmpeg(p.CommandLine) : null; if (job == null) continue;
            var key = $"pc:{p.Name}:{p.Id}:{p.Started.ToUnixTimeSeconds()}"; here.Add(key); var project = ProjectOf(job.ProjectPath, p.Name == "blender" ? "Blender" : "ffmpeg"); programs[key] = (p, job, project);
            if (job.OutputFolder != null && job.FirstFrame is { } a && job.LastFrame is { } b && b >= a)
            {
                var scan = FrameReader.Scan(job.OutputFolder, now, p.Started); frames[key] = scan;
                renders.Add(new(new() { Id = key, Name = project, Folder = job.OutputFolder, Total = b - a + 1, Added = p.Started, FirstFrame = p.Started }, scan, job.Title)); continue;
            }
            jobs.Add(new() { Key = key, Source = JobSource.Pc, Project = project, Name = job.Title, Kind = p.Name, Helper = work.Projects.Any(w => !w.Repo && w.Name.Equals(project, StringComparison.OrdinalIgnoreCase)), Chat = (p.Name == "blender" ? "Blender" : "ffmpeg") + " on this PC", Doing = p.Name == "blender" ? "Running in Blender" : "Running in ffmpeg", Started = p.Started, Updated = now, Folder = job.OutputFolder });
        }
        foreach (var (key, p) in programs.Where(x => !here.Contains(x.Key)).ToList())
        {
            programs.Remove(key); var took = (now - p.Program.Started).TotalMinutes; int? total = p.Job.LastFrame - p.Job.FirstFrame + 1; var done = total != null && p.Job.OutputFolder != null ? FrameReader.Scan(p.Job.OutputFolder, now.AddSeconds(2), p.Program.Started).Done : 0; frames.Remove(key);
            var app = p.Program.Name == "blender" ? "Blender" : "ffmpeg"; var part = total != null && p.Job.OutputFolder != null && done < total;
            if (took >= WorthKeeping) ended.Add(new() { Key = key, Project = p.Project, Name = p.Job.Title, Kind = p.Program.Name, Note = part ? $"{app} closed at frame {done} of {total}" : total != null && p.Job.OutputFolder != null ? $"All {total} frames are there" : $"{app} closed. Check the result", Started = p.Program.Started, Finished = now, Stopped = part, Minutes = took, Folder = p.Job.OutputFolder });
        }

        // A project folder that keeps changing is shown unless something above already explains it. One save isn't work: it has to change again later.
        var explained = jobs.Select(j => j.Project).Concat(renders.Select(r => r.Watch.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var w in work.Projects)
        {
            if (w.Changed is not { } changed || (now - changed).TotalMinutes > FolderQuiet || changed > now.AddMinutes(5)) { busy.Remove(w.Name); continue; }
            if (!busy.TryGetValue(w.Name, out var seen)) seen = (changed < now ? changed : now, false); if ((changed - seen.First).TotalSeconds >= 30) seen.Again = true; busy[w.Name] = seen; if (!seen.Again || explained.Contains(w.Name)) continue; var since = seen.First;
            jobs.Add(new() { Key = "cw:" + w.Name, Source = JobSource.Pc, Project = w.Name, Name = "Files changing", Kind = "folder", Helper = !w.Repo, Changed = changed, Chat = $"{workFolder}\\{w.Name}", Doing = "Last change " + Say.Ago(changed, now), Note = string.IsNullOrEmpty(w.StatusText) ? w.NewestFile : w.StatusText, Started = since, Updated = now, Folder = $"{workFolder}\\{w.Name}" });
        }
        Jobs = jobs; Renders = renders; return ended;
    }
}
