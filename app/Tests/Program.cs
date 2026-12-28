using System.Net;
using System.Text;
using System.Text.Json;
using ProjectTracker.Core;
using ProjectTracker.Tests;
using static ProjectTracker.Tests.Samples;

Say.Zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
int good = 0, bad = 0;
void Check(string what, bool ok, object? got = null) { if (ok) { good++; Console.WriteLine($"  ok    {what}"); } else { bad++; Console.WriteLine($"  FAIL  {what}   got: {got}"); } }
void Part(string name) => Console.WriteLine($"\n{name}");
string[] seven = ["Plan the shot", "Build the dam", "The flood", "Debris and spray", "Boat physics", "Sound", "Test and publish"];
Engine With(params (string Name, string Text)[] files) { var e = new Engine(null); foreach (var (n, t) in files) e.Cache.Files[n] = new() { Sha = Guid.NewGuid().ToString("N"), Text = t }; return e; }
JobRow One(string text, Action<Engine>? more = null, DateTimeOffset? at = null) { var e = With(("a.json", text)); more?.Invoke(e); return e.Read(at ?? Now).Jobs.Single(); }

Part("Every state");
var r = One(File("Racing Game", "Volcano map", "working", seven, [30, 40], 20, left: (120, 240)));
Check("working shows the step", r.Status == JobStatus.Working && r.Step == "Step 3 of 7: The flood", r.Step);
Check("time left is a range", r.Left.Contains(" to "), r.Left);
Check("finish is a rounded local time", r.Finish.StartsWith("Around ") && (r.Finish.Contains(":00") || r.Finish.Contains(":15") || r.Finish.Contains(":30") || r.Finish.Contains(":45")), r.Finish);
Check("seven segments, two full, one part full", r.Segments.Count == 7 && r.Segments.Count(s => s.Fill == 1) == 2 && r.Segments[2].Fill is > 0 and < 1);
Check("step times are shown", r.Steps[0].Took == "30 min" && r.Steps[1].Took == "40 min" && r.Steps[2].Took == "20 min so far", r.Steps[2].Took);
Check("branch link goes to github.com", r.Link == "https://github.com/your-name/example/tree/work/volcano-map", r.Link);
r = One(File("Racing Game", "Dam break", "needs_me", seven, [12, 38], 57, wait: 23, left: (120, 240), note: "6 or 9 meters?"));
Check("needs me shows the question", r.Status == JobStatus.NeedsYou && r.Line == "6 or 9 meters?" && r.Finish == "After you answer", r.Line);
Check("waiting time is left out of the step", r.Steps[2].Took == "57 min so far", r.Steps[2].Took);
Check("running time includes the wait", r.Running == "2 h 10 min", r.Running);
r = One(File("Sales Report", "Export", "stuck", seven, [12, 38], 57, wait: 23, left: (20, 45)));
Check("stuck", r.Status == JobStatus.Stuck && r.Finish == "After it is fixed");
r = One(File("iPad", "Queue", "working", seven, [12], 80, quiet: 72, left: (20, 45)));
Check("quiet after 45 minutes", r.Status == JobStatus.Quiet && r.Word == "No update", r.Status);
Check("a quiet job keeps its last guess, with its time", r.Left.Any(char.IsDigit) && r.LeftHint.StartsWith("guess from "), r.Left + ", " + r.LeftHint);
var noGuess = One(File("iPad", "Queue", "working", seven, [], 80, quiet: 72)); Check("a quiet job that never had one says so", noGuess.Left == "No estimate" && noGuess.LeftHint.StartsWith("last heard "), noGuess.Left);
Check("says may have stopped, never failed", r.Line == "Quiet for 1 h 12 min, may have stopped" && !r.Note.Contains("fail"), r.Line);
Check("44 quiet minutes still counts as working", One(File("iPad", "Queue", "working", seven, [12], 80, quiet: 44)).Status == JobStatus.Working);
Check("the limit can be changed for one job", One(File("iPad", "Queue", "working", seven, [12], 80, quiet: 72), e => { for (var i = 0; i < 3; i++) e.ChangeQuiet("gh:a", 15); }).Status == JobStatus.Working);
r = One(File("Diag", "Battery", "done", seven[..4], [20, 20, 20, 20], 0, quiet: 0));
Check("done", r.Status == JobStatus.Done && r.Step == "All 4 steps finished" && r.Left == "Finished" && r.Segments.All(s => s.Fill == 1), r.Step);
var old = With(("a.json", File("Diag", "Battery", "done", seven[..4], [20, 20, 20, 20], 60, quiet: 60)), ("b.json", File("Castle", "Gate", "stopped", seven[..4], [20], 5)));
var snap = old.Read(Now); Check("finished job stays in the main list", snap.Jobs.Single() is { Status: JobStatus.Done, Finish: "At 12:45 AM" } && snap.Past.Count == 1, snap.Jobs.FirstOrDefault()?.Finish);
snap = old.Read(Now.AddDays(6)); Check("still there on day 6, with its day", snap.Jobs.Count == 1 && !snap.Jobs[0].Finish.StartsWith("At "), snap.Jobs.FirstOrDefault()?.Finish); Check("no notice for old news", old.News(snap, Now.AddDays(6)).Count == 0);
snap = old.Read(Now.AddDays(8));
Check("after a week it moves to history", snap.Jobs.Count == 0 && snap.Past.Count == 2, snap.Jobs.Count);
Check("history search finds it by project, by part of a word and by month, in any order", snap.Past.Count(p => p.Matches("diag")) == 1 && snap.Past.Count(p => p.Matches("batt DIAG january")) == 1 && snap.Past.Count(p => p.Matches("zebra")) == 0 && snap.Past.Count(p => p.Matches("  ")) == 2);
Check("stopped job says where it stopped", snap.Past.Any(p => p.Stopped && p.Compared == "Stopped at step 2 of 4"), snap.Past[0].Compared);

Part("Files that are not right");
Check("half-written file gives a reason", JobParser.Parse("x.json", "{\"project\":\"A\", \"state\":", out var err) == null && err.Length > 0, err);
foreach (var (what, text) in new[] { ("empty", ""), ("a list", "[]"), ("a number", "5"), ("no state", "{}"), ("unknown state", "{\"state\":\"flying\",\"started\":\"2027-01-01T00:00:00Z\"}"), ("no times", "{\"state\":\"working\"}"), ("bad time", "{\"state\":\"working\",\"started\":\"soon\"}"), ("random bytes", "\u0000\u0001\ufffd{") })
    Check($"{what}: refused without a crash", JobParser.Parse("x.json", text, out err) == null && err.Length > 0, err);
Check("wrong types everywhere: no crash", JobParser.Parse("x.json", "{\"state\":\"working\",\"started\":\"2027-01-01T00:00:00Z\",\"steps\":{\"a\":1},\"current_step\":\"two\",\"waits\":5,\"minutes_left\":\"soon\",\"project\":7}", out _) != null);
var broken = With(("bad.json", "{oops"), ("ok.json", File("Racing Game", "Map", "working", seven, [30], 5)));
snap = broken.Read(Now);
Check("one bad file does not hide the others", snap.Jobs.Count == 1 && snap.Broken.Single().StartsWith("bad.json"), string.Join(",", snap.Broken));
var keep = new Engine(null); keep.Cache.Files["a.json"] = new() { Sha = "2", Text = "{oops", LastGoodText = File("Racing Game", "Map", "working", seven, [30], 5) };
Check("a file that breaks keeps its last good version", keep.Read(Now) is { Jobs.Count: 1, Broken.Count: 1 });
r = One("{\"state\":\"working\",\"project\":\"A\",\"job\":\"B\",\"started\":\"2027-01-15T06:00:00Z\",\"updated\":\"2027-01-15T06:40:00Z\"}");
Check("missing step list", r.Step == "No step list" && r.Left == "No estimate" && r.Finish == "Not enough to estimate yet" && r.Segments.Count == 1, r.Step + r.Left);
Check("line breaks and hidden characters are cleaned", JobParser.Clean("a\nb\u202Ec\u0007", 50) == "a bc", JobParser.Clean("a\nb\u202Ec\u0007", 50));
foreach (var repo in new[] { "evil.com/x/y", "../..", "a", "https://evil.com", "a/b?x=1", "a/b#c" })
    Check($"odd repo \"{repo}\" gives no link", Engine.BranchLink(new Job { Key = "k", Repo = repo, Branch = "b" }) == null);
Check("odd branch stays on github.com", Engine.BranchLink(new Job { Key = "k", Repo = "a/b", Branch = "../../x y@evil.com" }) == "https://github.com/a/b/tree/x%20y%40evil.com", Engine.BranchLink(new Job { Key = "k", Repo = "a/b", Branch = "../../x y@evil.com" }));

Part("Estimates in words");
Check("nothing to go on", One(File("New", "Thing", "working", seven, [], 6)).Finish == "Not enough to estimate yet");
var lateEngine = With(("a.json", File("Recipe Site", "Import", "working", seven[..5], [30, 30, 30, 30], 5, left: (15, 30))));
lateEngine.Read(Now); var before = lateEngine.Read(Now).Jobs[0];
var lateText = File("Recipe Site", "Import", "working", seven[..5], [30, 30, 30, 30], 95, left: null, now: Now.AddMinutes(90));
lateEngine.Cache.Files["a.json"] = new() { Sha = "later", Text = lateText };
r = lateEngine.Read(Now.AddMinutes(90)).Jobs[0];
Check("past its estimate says so", r.Late.EndsWith("past its first estimate") && r.Line == r.Late, r.Late);
Check("and still gives an updated range", r.Left != before.Left && r.Left.Any(char.IsDigit), $"{before.Left} then {r.Left}");
Check("ranges read well", Say.Range(12, 28) == "10 to 30 min" && Say.Range(2, 4) == "Under 5 min" && Say.Range(118, 242) == "2 to 4 h" && Say.Range(540, 850) == "9 to 14 h" && Say.Range(40, 150) == "40 min to 2.5 h" && Say.Range(72 * 60, 120 * 60) == "3 to 5 days",
    string.Join(" | ", Say.Range(12, 28), Say.Range(2, 4), Say.Range(118, 242), Say.Range(540, 850), Say.Range(40, 150), Say.Range(72 * 60, 120 * 60)));
Check("anything over an hour is in hours", Say.Range(35, 115) == "35 min to 2 h" && Say.Range(50, 82) == "50 min to 1.5 h" && Say.Range(62, 100) == "1 to 2 h" && Say.Range(30, 60) == "30 to 60 min" && Say.Span(115) == "1 h 55 min", string.Join(" | ", Say.Range(35, 115), Say.Range(50, 82), Say.Range(62, 100), Say.Range(30, 60)));
var ranges = true; for (double lo = .5; lo < 9000; lo *= 1.07) for (var k = 1.05; k < 7; k *= 1.2) { var s = Say.Range(lo, lo * k); if (System.Text.RegularExpressions.Regex.Match(s, @"^([\d.]+) to ([\d.]+) ") is { Success: true } m && double.Parse(m.Groups[1].Value) >= double.Parse(m.Groups[2].Value)) { ranges = false; Console.WriteLine($"{lo} {lo * k} {s}"); } }
Check("a range is never backwards or empty", ranges);
Check("never says it finished in the past", Say.Around(Now.AddMinutes(1), .5) == "Any minute now" && Say.Around(Now, 10) == "Around 1:55 AM", Say.Around(Now.AddMinutes(1), .5) + Say.Around(Now, 10));
Check("the day is named when it isn't today", Say.Around(Now, 60 * 30).Contains("Sat"), Say.Around(Now, 60 * 30));

Part("Two jobs in one chat");
string OneChat(string text) => System.Text.RegularExpressions.Regex.Replace(text, "\"chat\":\"[^\"]*\"", "\"chat\":\"Report chat\"");
var turns = With(("a.json", OneChat(File("Sales Report", "Charts", "working", seven, [], 200, quiet: 180))), ("b.json", OneChat(File("Sales Report", "Quick fixes", "working", seven, [30, 30], 90, quiet: 5, left: (60, 150)))));
var both = turns.Read(Now); var held = both.Jobs.Single(j => j.Name == "Charts");
Check("the one waiting its turn is on hold", held.Status == JobStatus.Held && held.Word == "On hold" && held.Line == "Waiting while the chat works on Quick fixes" && held.Finish == "After Quick fixes", $"{held.Word}, {held.Line}, {held.Finish}");
Check("the one being worked on is not", both.Jobs.First().Name == "Quick fixes" && both.Jobs.First().Status == JobStatus.Working, both.Jobs.First().Word);
Check("being on hold is no news", turns.News(both, Now).Count == 0 && turns.News(turns.Read(Now.AddMinutes(10)), Now.AddMinutes(10)).Count == 0);
Check("the phone page hears it too", Phone.Text(both, Now).Contains("\"state\":\"hold\""));
both = turns.Read(Now.AddMinutes(60)); Check("when both go silent, only the newest says No update", both.Jobs.Count(j => j.Status == JobStatus.Quiet) == 1 && both.Jobs.Single(j => j.Status == JobStatus.Quiet).Name == "Quick fixes" && both.Jobs.Single(j => j.Status == JobStatus.Quiet).Left.Contains(" to "), string.Join(", ", both.Jobs.Select(j => j.Name + " " + j.Word + " " + j.Left)));
turns = With(("a.json", File("Sales Report", "Charts", "working", seven, [], 200, quiet: 180)), ("b.json", File("Sales Report", "Quick fixes", "working", seven, [30, 30], 90, quiet: 5))); Check("two chats on one project don't hold each other", turns.Read(Now).Jobs.Single(j => j.Name == "Charts").Status == JobStatus.Quiet);

Part("A question the chat has moved on from");
string Same(string job, string state, double here, double wait, string chat = "Main chat") => File("Racing Game", job, state, seven, [30], here, wait: wait).Replace("Racing Game " + job, chat);
var moved = With(("old.json", Same("Audio", "needs_me", 5, 60)), ("new.json", Same("Audio fix", "working", 5, 0)));
Check("the newer job shows alone", moved.Read(Now).Jobs is [{ Name: "Audio fix", Status: JobStatus.Working }]);
Check("the old one is in history, not called finished", moved.Read(Now).Past.Single() is { Name: "Audio", Compared: "Moved on to Audio fix" });
moved.Cache.Files["old.json"] = new() { Sha = "again", Text = Same("Audio", "needs_me", 5, 2) }; Check("it comes back when it asks again", moved.Read(Now).Jobs.Any(j => j.Name == "Audio" && j.Status == JobStatus.NeedsYou));
Check("another chat's new job doesn't clear it", With(("old.json", Same("Audio", "needs_me", 5, 60)), ("new.json", Same("Map", "working", 5, 0, "Other chat"))).Read(Now).Jobs.Any(j => j.Status == JobStatus.NeedsYou));
Check("a job started before the question doesn't clear it", With(("old.json", Same("Audio", "needs_me", 5, 10)), ("new.json", Same("Map", "working", 40, 0))).Read(Now).Jobs.Any(j => j.Status == JobStatus.NeedsYou));

Part("Buttons that stay on this PC");
var many = With(("a.json", File("Racing Game", "Map", "working", seven, [30], 5, left: (60, 90))), ("b.json", File("Sales Report", "Map", "needs_me", seven, [30], 5, wait: 3)));
Check("jobs that need you come first", many.Read(Now).Jobs[0].Status == JobStatus.NeedsYou);
many.Hide("gh:b"); Check("hide", many.Read(Now) is { Jobs.Count: 1, Hidden: 1 }); many.ShowHidden(); Check("show hidden", many.Read(Now).Jobs.Count == 2);
many.MarkFinished("gh:a", Now); Check("mark finished shows it as Done", many.Read(Now).Jobs.Any(j => j.Key == "gh:a" && j.Status == JobStatus.Done)); many.Hide("gh:a"); Check("move to history works before the week is up", many.Read(Now).Past.Single().Compared == "Marked finished by you"); many.ShowHidden();
many.Cache.Files["a.json"] = new() { Sha = "n", Text = File("Racing Game", "Map", "working", seven, [30, 9], 5, now: Now.AddMinutes(20)) };
Check("it comes back if the chat reports again", many.Read(Now.AddMinutes(20)).Jobs.Any(j => j.Key == "gh:a" && j.Status == JobStatus.Working));
var hand = new Engine(null); hand.AddByHand("House", "Paint the hall", 180, Now); r = hand.Read(Now.AddMinutes(60)).Jobs.Single();
Check("job added by hand gets a range", r.Left.Contains(" to ") && r.Step == "Added by you", r.Left);
Check("and never shows No update", hand.Read(Now.AddMinutes(170)).Jobs.Single().Status == JobStatus.Working);
Check("and says when it is late", hand.Read(Now.AddMinutes(400)).Jobs.Single().Late.Length > 0);

Part("Finished work picked up again");
var again = With(("a.json", File("Racing Game", "Dam break", "done", seven, [30, 30, 30, 30, 30, 30, 30], 0, quiet: 0))); again.News(again.Read(Now), Now); var late10 = Now.AddDays(10); Check("after 10 days it is in history", again.Read(late10) is { Jobs.Count: 0, Past.Count: 1 });
again.Cache.Files["a.json"] = new() { Sha = "r2", Text = File("Racing Game", "Dam break", "working", seven, [15], 5, now: late10) }; snap = again.Read(late10); r = snap.Jobs.Single();
Check("a new run brings it back to the main list", r is { Status: JobStatus.Working, Running: "20 min", Step: "Step 2 of 7: Build the dam" }, r.Running); Check("the earlier run stays in history", snap.Past.Single().Real == "3 h 30 min" && snap.Of("racing game").Count == 1, snap.Past.FirstOrDefault()?.Real); Check("looking again adds nothing twice", again.Read(late10).Past.Count == 1);
again.Cache.Files["a.json"] = new() { Sha = "r3", Text = File("Racing Game", "Dam break", "done", seven, [15, 10, 10, 10, 10, 10, 10], 0, quiet: 0, now: late10.AddHours(1)) }; snap = again.Read(late10.AddHours(1)); Check("finished again: Done, one notice, two in its history", snap.Jobs.Single().Status == JobStatus.Done && again.News(snap, late10.AddHours(1)).Count == 1 && snap.Of("Racing Game").Count == 2, snap.Of("Racing Game").Count);
var same = With(("a.json", File("Sim", "Water", "done", seven, [10, 10, 10, 10, 10, 10, 10], 0, quiet: 0))); same.Read(Now); same.Archive("gh:a", Now); Check("moved to history by hand", same.Read(Now).Jobs.Count == 0);
var reopened = System.Text.RegularExpressions.Regex.Replace(File("Sim", "Water", "done", seven, [10, 10, 10, 10, 10, 10, 10], 0, quiet: 0).Replace("\"state\":\"done\"", "\"state\":\"working\""), "\"updated\":\"[^\"]+\"", $"\"updated\":\"{Iso(late10)}\""); same.Cache.Files["a.json"] = new() { Sha = "x", Text = reopened }; r = same.Read(late10.AddMinutes(12)).Jobs.Single();
Check("the same job reopened counts from now, not 10 days", r is { Status: JobStatus.Working, Running: "12 min" }, r.Running);

Part("Notifications, once each");
var n = With(("a.json", File("Racing Game", "Map", "working", seven, [30], 5)));
Check("the first look is silent", n.News(n.Read(Now), Now).Count == 0);
void Put(string sha, string t) => n.Cache.Files["a.json"] = new() { Sha = sha, Text = t };
Put("2", File("Racing Game", "Map", "needs_me", seven, [30], 5, wait: 1)); var news = n.News(n.Read(Now), Now);
Check("needs you: one", news.Count == 1 && news[0].Title == "Racing Game, Map needs you", news.Count); Check("not again", n.News(n.Read(Now.AddMinutes(9)), Now.AddMinutes(9)).Count == 0);
Put("3", File("Racing Game", "Map", "working", seven, [30], 5, now: Now.AddMinutes(10))); Check("working again: none", n.News(n.Read(Now.AddMinutes(10)), Now.AddMinutes(10)).Count == 0);
Put("4", File("Racing Game", "Map", "needs_me", seven, [30], 5, wait: 1, now: Now.AddMinutes(20))); Check("a new question: one more", n.News(n.Read(Now.AddMinutes(20)), Now.AddMinutes(20)).Count == 1);
Put("5", File("Racing Game", "Map", "working", seven, [30], 5, now: Now.AddMinutes(30)));
Check("gone quiet: one", n.News(n.Read(Now.AddMinutes(90)), Now.AddMinutes(90)) is [{ Status: JobStatus.Quiet }]); Check("not again a day later", n.News(n.Read(Now.AddMinutes(1500)), Now.AddMinutes(1500)).Count == 0);
Put("6", File("Racing Game", "Map", "stuck", seven, [30], 5, wait: 1, now: Now.AddMinutes(1510))); Check("stuck: one", n.News(n.Read(Now.AddMinutes(1510)), Now.AddMinutes(1510)) is [{ Status: JobStatus.Stuck }]);
Put("7", File("Racing Game", "Map", "done", seven, [30, 1, 1, 1, 1, 1, 1], 0, quiet: 0, now: Now.AddMinutes(1520))); Check("done: one", n.News(n.Read(Now.AddMinutes(1521)), Now.AddMinutes(1521)) is [{ Status: JobStatus.Done }]); Check("not again", n.News(n.Read(Now.AddMinutes(1525)), Now.AddMinutes(1525)).Count == 0);

Part("GitHub, with a stand-in that can fail");
var hub = new FakeHub(); string? key = null; var reader = new GitHubReader(() => key, hub); var cache = new Cache();
Check("a chat name that repeats the title is left out", Say.ChatLine("Project Tracker app", "Project Tracker", "Adding CPU temps", false) == "" && Say.ChatLine("", "A", "B", true) == ""); Check("one that says more is kept", Say.ChatLine("Weekend ideas", "Garden App", "Login page", true) == "Chat: Weekend ideas" && Say.ChatLine("On this PC", "Garden App", "Files", false) == "On this PC");
long Epoch(double min) => Samples.Now.AddMinutes(min).ToUnixTimeSeconds(); string Use(double five, double inMin, double week, double inWeek, double saved) => $$"""{"format":1,"five_hour":{"used":{{five}},"resets_at":{{Epoch(inMin)}}},"seven_day":{"used":{{week}},"resets_at":{{Epoch(inWeek)}}},"saved":{{Epoch(-saved)}}}""";
var usage = Usage.Parse(Use(42.6, 100, 61, 4 * 1440, 2))!; Check("reads Claude usage", Usage.Say(usage.FiveHour!, Samples.Now).Percent == "42%" && Usage.Say(usage.FiveHour!, Samples.Now).After.StartsWith("used, resets ") && usage.Age(Samples.Now) == "", Usage.Say(usage.FiveHour!, Samples.Now)); Check("the weekly limit names its day", Usage.Say(usage.Weekly!, Samples.Now).After.Contains("day "), Usage.Say(usage.Weekly!, Samples.Now).After);
Check("an old number shows no percentage after the limit starts over", Usage.Say(Usage.Parse(Use(97, -5, 61, 4000, 60))!.FiveHour!, Samples.Now) is { Percent: "" } over && over.After.StartsWith("started over")); Check("says how old the numbers are", Usage.Parse(Use(97, 5, 61, 4000, 60))!.Age(Samples.Now).StartsWith("as of "));
Check("broken usage files are ignored", new[] { "", "{", "[]", "{}", "{\"saved\":1800000000}", "{\"saved\":1800000000,\"five_hour\":{\"used\":\"x\"}}", "{\"saved\":5,\"five_hour\":{\"used\":5,\"resets_at\":1800000000}}" }.All(t => Usage.Parse(t) == null)); Check("one limit alone is fine", Usage.Parse($$"""{"saved":{{Epoch(0)}},"five_hour":{"used":5,"resets_at":{{Epoch(9)}}},"seven_day":null}""") is { Weekly: null, FiveHour.Used: 5 });
var setup = Usage.SetupCommand(@"C:\Sam's Work"); Check("the setup command has the person's own folder and the script", !setup.Contains("__") && setup.Contains(@"$folder = 'C:\Sam''s Work'") && setup.Contains(@"$file = 'C:\Sam''s Work\claude-usage.json'") && setup.Contains("rate_limits"));
if (Environment.GetEnvironmentVariable("SETUP_OUT") is { Length: > 0 } to) System.IO.File.WriteAllText(to, Usage.SetupCommand(Environment.GetEnvironmentVariable("SETUP_FOLDER")!));
// A real shape: three steps saved together, a wide pace, and the chat's own guess of 70 to 180 minutes.
var wide = new Job { Key = "x", Project = "Game", Name = "Sound", Kind = "build", State = "working", Started = Samples.Now.AddMinutes(-121), Updated = Samples.Now.AddMinutes(-7), CurrentStep = 8, LeftLow = 70, LeftHigh = 180, Steps = new double?[] { -97, -81, -81, -81, -38, -7, -7, null }.Select(m => new JobStep("Step", m is { } x ? Samples.Now.AddMinutes(x) : null)).ToList() };
var close = Estimator.For(wide, [], 1, Samples.Now)!; Check("steps saved together don't blow up the range", close.High / close.Low < 3.3 && close.Low > 45 && close.High < 190, Say.Range(close.Low, close.High));
foreach (var (typed, want) in new[] { ("me/garden", "me/garden"), (" https://github.com/me/garden.git ", "me/garden"), ("github.com/me/garden/", "me/garden"), ("garden", ""), ("me/a/b", ""), ("me/../x", ""), ("me/ga rden", "") }) { var got = GitHubReader.RepoName(typed); Check($"repo name \"{typed}\"", (got is { } g ? $"{g.Owner}/{g.Repo}" : "") == want, got); }
async Task<LinkState> Poll() => (await reader.Check(cache, "your-name", "ProjectTracker", Now)).State;
Check("no key yet", (await Poll()).Link == Link.NoKey && hub.Calls == 0);
key = "github_pat_" + new string('x', 60);
for (var i = 0; i < 30; i++) hub.Files[$"job-{i}.json"] = File("Project " + i % 7, "Job " + i, i % 9 == 0 ? "needs_me" : "working", seven, Enumerable.Repeat(12.0 + i, i % 6).ToArray(), 5, wait: i % 9 == 0 ? 4 : 0);
Check("30 jobs at once", (await Poll()).Link == Link.Ok && cache.Files.Count == 30 && hub.Blobs == 30, hub.Blobs);
var big = new Engine(null); foreach (var (k, f) in cache.Files) big.Cache.Files[k] = f; var watch = System.Diagnostics.Stopwatch.StartNew(); snap = big.Read(Now); 
Check($"all 30 show, needs-you first ({watch.ElapsedMilliseconds} ms)", snap.Jobs.Count == 30 && snap.Jobs.Take(4).All(j => j.Status == JobStatus.NeedsYou));
hub.Reset(); await Poll(); Check("nothing changed: one small request, no downloads", hub.Calls == 1 && hub.Blobs == 0, hub.Calls);
hub.Files["job-3.json"] += " "; hub.Reset(); await Poll(); Check("one changed: only that one is downloaded", hub.Blobs == 1, hub.Blobs);
hub.Files.Remove("job-4.json"); await Poll(); Check("a removed file goes away", cache.Files.Count == 29);
hub.Mode = "offline"; var st = await Poll(); Check("no internet: says so and keeps the jobs", st.Link == Link.Offline && cache.Files.Count == 29 && cache.LastGood == Now, st.Message);
hub.Mode = "slow"; st = await Poll(); Check("connection that times out: same", st.Link == Link.Offline && cache.Files.Count == 29, st.Link);
hub.Mode = "wrong"; st = await Poll(); Check("wrong key", st.Link == Link.WrongKey && cache.Files.Count == 29, st.Message);
hub.Mode = "norepo"; st = await Poll(); Check("key without this repo", st.Link == Link.NoAccess && st.Message.Contains("doesn't include"), st.Message);
hub.Mode = "noread"; st = await Poll(); Check("key without Contents", st.Link == Link.NoAccess && st.Message.Contains("Contents"), st.Message);
hub.Mode = "busy"; st = await Poll(); Check("asked to slow down", st.Link == Link.Busy && st.RetryAt == Now.AddSeconds(90), st.RetryAt);
hub.Mode = "nojobs"; st = await Poll(); Check("repo without a jobs folder", st.Link == Link.NoJobs, st.Link);
hub.Mode = "garbage"; st = await Poll(); Check("nonsense answer", st.Link == Link.Trouble && cache.Files.Count == 29, st.Link);
hub.Mode = "ok"; hub.Ends = "2027-01-20 06:45:00 UTC"; cache.ETag = ""; st = await Poll(); Check("key end date is read", st.KeyEnds == Now.AddDays(5), st.KeyEnds);
hub.FailBlobAfter = 2; foreach (var k in hub.Files.Keys.Take(5).ToList()) hub.Files[k] += " "; st = await Poll(); var kept = cache.ETag; hub.FailBlobAfter = -1; hub.Reset(); st = await Poll();
Check("connection lost halfway: the rest comes next time", st.Link == Link.Ok && hub.Blobs == 5, hub.Blobs);
Check("only reading was ever asked for", hub.OnlyGet);
foreach (var (k, ok) in new[] { ("", false), ("ghp_" + new string('a', 40), false), ("hello", false), ("github_pat_" + new string('a', 60), true), ("  github_pat_" + new string('a', 60) + "\n", true) }) Check($"key check: {(k.Length > 12 ? k.Trim()[..11] + "..." : k.Length == 0 ? "empty" : k)}", GitHubReader.KeyProblem(k) == null == ok);

Part("It can't write to GitHub");
var gate = new HttpClient(new ReadOnlyHandler(new FakeHub()));
foreach (var m in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Patch, HttpMethod.Delete })
{ var stopped = false; try { await gate.SendAsync(new(m, "https://api.github.com/repos/a/b/contents/x")); } catch (InvalidOperationException) { stopped = true; } Check($"{m} is blocked", stopped); }
{ var stopped = false; try { await gate.GetAsync("https://example.com/"); } catch (InvalidOperationException) { stopped = true; } Check("any other address is blocked", stopped); }

Part("The phone page");
{
    foreach (var (typed, want) in new[] { ("project-tracker-phone.me.workers.dev", "https://project-tracker-phone.me.workers.dev"), (" https://A.me.workers.dev/ ", "https://a.me.workers.dev"), ("http://a.me.workers.dev", ""), ("https://evil.com", ""), ("https://workers.dev.evil.com", ""), ("https://x@a.me.workers.dev", ""), ("https://a.me.workers.dev:8443", ""), ("", "") }) Check($"address {typed.Trim()}", (Phone.Clean(typed) ?? "") == want, Phone.Clean(typed));
    var secret = Phone.NewSecret(); const string pageAt = "https://a.me.workers.dev"; Check("the link doesn't hold the secret", secret.Length == 43 && Phone.NewSecret() != secret && !Phone.Link(pageAt, secret).Contains(secret) && Phone.Link(pageAt, secret).Length == pageAt.Length + 67);
    var got = new List<(string How, string Url, string Key, string Body)>(); var code = HttpStatusCode.OK;
    using var phone = new Phone(new PhoneHub(q => { got.Add((q.Method.Method, q.RequestUri!.ToString(), q.Headers.Authorization?.ToString() ?? "", q.Content?.ReadAsStringAsync().Result ?? "")); return code == 0 ? throw new HttpRequestException() : new(code) { Content = new StringContent("{}") }; }));
    var jobs = With(("a.json", File("Racing Game", "Map", "needs_me", seven, [30], 5, wait: 10)), ("b.json", File("Racing Game", "Sound", "working", seven, [30, 20], 5)), ("c.json", File("Racing Game", "Old", "done", ["A"], [5], 0))); jobs.Cache.Files["a.json"].Text = jobs.Cache.Files["a.json"].Text;
    Check("sends the first list", await phone.Send(pageAt, secret, jobs.Read(Now), Now, default) == "" && got.Count == 1 && got[0].How == "POST" && got[0].Url == Phone.Link(pageAt, secret) && got[0].Key == "Bearer " + secret);
    using var doc = JsonDocument.Parse(got[0].Body); var sentJobs = doc.RootElement.GetProperty("jobs"); Check("with the running jobs only", sentJobs.GetArrayLength() == 2 && sentJobs[0].GetProperty("state").GetString() == "needs_me", got[0].Body);
    var one = sentJobs[1]; Check("with its step and time left", one.GetProperty("step").GetInt32() == 3 && one.GetProperty("steps").GetInt32() == 7 && one.GetProperty("high").GetDouble() > one.GetProperty("low").GetDouble(), one.ToString());
    Check("and nothing else", one.EnumerateObject().Select(p => p.Name).SequenceEqual(["name", "project", "state", "step", "steps", "doing", "low", "high", "used"]), one.ToString());
    Check("nothing new: waits 10 minutes", await phone.Send(pageAt, secret, jobs.Read(Now.AddMinutes(5)), Now.AddMinutes(5), default) == null && await phone.Send(pageAt, secret, jobs.Read(Now.AddMinutes(10)), Now.AddMinutes(10), default) == "");
    var other = With(("b.json", File("Racing Game", "Sound", "working", seven, [30, 20, 9], 1))).Read(Now); Check("a change goes out after 100 seconds, not before", await phone.Send(pageAt, secret, other, Now.AddMinutes(11), default) == null && await phone.Send(pageAt, secret, other, Now.AddMinutes(11.7), default) == "");
    Check("at most 864 saves a day, under the free 1,000", 86400 / Phone.Soonest.TotalSeconds <= 1000); var had = got.Count; Check("any other address gets nothing", (await phone.Send("https://evil.com", secret, other, Now.AddHours(1), default))!.Contains("workers.dev") && got.Count == had);
    code = HttpStatusCode.Conflict; Check("someone else's page says so", (await phone.Send(pageAt, secret, other, Now.AddHours(1), default))!.Contains("another copy")); code = 0; Check("offline says so, and it tries again", (await phone.Send(pageAt, secret, other, Now.AddHours(1), default)) == "Can't reach the page");
    code = HttpStatusCode.OK; Check("turning it off deletes the list", await phone.Clear(pageAt, secret, default) == "" && got[^1].How == "DELETE" && phone.Sent == null); Check("it's off on a new PC", new Settings() is { Phone: false, PhonePage: "" });
}

Part("It can't change files outside its settings folder");
var temp = Directory.CreateTempSubdirectory("pt").FullName; var store = new Store(Path.Combine(temp, "settings"));
foreach (var name in new[] { "../x.json", "/tmp/x.json", "a/b.json", "x.txt", @"..\x.json" }) { var stopped = false; try { store.Save(name, new Settings()); } catch (InvalidOperationException) { stopped = true; } Check($"saving to {name} is blocked", stopped); }
var saver = new Engine(store); saver.Settings.QuietMinutes = 60; saver.SaveSettings(); saver.AddByHand("", "Test", 30, Now); Check("settings and hand jobs come back", new Engine(store) is { Settings.QuietMinutes: 60, Local.Hand.Count: 1 });
System.IO.File.WriteAllText(Path.Combine(store.Folder, "settings.json"), "{broken"); Check("damaged settings file: starts fresh", new Engine(store).Settings.QuietMinutes == 45);
var src = Path.Combine(AppContext.BaseDirectory, "../../../../"); var writers = new System.Text.RegularExpressions.Regex(@"File\.(Write|Append|Create|Delete|Move|Copy|Replace|Set|OpenWrite)|Directory\.(Create|Delete|Move|Set)|FileMode\.(Create|Append|Truncate|OpenOrCreate)|FileAccess\.(Write|ReadWrite)|new StreamWriter|\.Delete\(|\.MoveTo\(|\.CopyTo\(");
var found = new[] { "Core", "App" }.Select(d => Path.Combine(src, d)).Where(Directory.Exists).SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories)).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
    .Where(f => Path.GetFileName(f) is not ("Store.cs" or "CpuReader.cs") && writers.IsMatch(System.IO.File.ReadAllText(f))).Select(Path.GetFileName).ToList();
Check("only Store.cs and the CPU reader contain code that writes files", found.Count == 0, string.Join(", ", found));
var heatCode = System.IO.File.ReadAllText(Path.Combine(src, "App", "CpuReader.cs")); var places = new System.Text.RegularExpressions.Regex(@"(?:File\.(?:Write\w+|Copy)|Directory\.(?:Create\w*|Delete))\((?:Environment\.ProcessPath!, )?(\w+)").Matches(heatCode).Select(m => m.Groups[1].Value).Distinct().ToList();
Check("the CPU reader only writes in its own folder", places.Count > 0 && places.All(p => p is "Folder" or "Ours" or "Exe" or "DriverSetup"), string.Join(", ", places));

Part("C:\\ProjectTracker, using a made-up folder");
var work = Path.Combine(temp, "ProjectTracker"); foreach (var d in new[] { "Racing Game/maps", "Sales Report", "Racing Game/node_modules/x", "Empty" }) Directory.CreateDirectory(Path.Combine(work, d));
void Make(string p, string t, int minutesAgo) { var f = Path.Combine(work, p); System.IO.File.WriteAllText(f, t); System.IO.File.SetLastWriteTimeUtc(f, Now.AddMinutes(-minutesAgo).UtcDateTime); }
Make("Racing Game/maps/volcano.js", "x", 2); Make("Racing Game/node_modules/x/new.js", "x", 0); Make("Racing Game/STATUS.md", "# Status\nAdding the glow\n", 9); Make("Sales Report/progress.json", "{\"state\":\"working\",\"step\":\"Totals\"}", 14); Make("Sales Report/a.txt", "x", 30);
string Print() => string.Join("\n", Directory.EnumerateFileSystemEntries(work, "*", SearchOption.AllDirectories).Order().Select(p => $"{p}|{System.IO.File.GetLastWriteTimeUtc(p).Ticks}|{(System.IO.File.Exists(p) ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.IO.File.ReadAllBytes(p))) : "")}"));
var was = Print(); var ws = WorkReader.Scan(work); 
Check("newest change per project, packages ignored", ws.Projects[0] is { Name: "Racing Game" } p0 && p0.NewestFile.EndsWith("volcano.js"), ws.Projects[0].NewestFile);
Check("status files are found and read", ws.Projects[0].StatusText == "Status. Adding the glow" && ws.Projects[1].StatusText == "state: working, step: Totals", ws.Projects[0].StatusText + " / " + ws.Projects[1].StatusText);
Check("nothing in the folder changed", Print() == was);
Check("missing folder gives a plain message", WorkReader.Scan(Path.Combine(temp, "nope")).Problem!.Contains("isn't on this PC"));

Part("Counting frames");
var fr = Path.Combine(temp, "render"); Directory.CreateDirectory(fr); var t0 = Now.AddSeconds(-412 * 11 - 5);
for (var i = 1; i <= 412; i++) { var f = Path.Combine(fr, $"trailer_{i:0000}.png"); System.IO.File.WriteAllText(f, "x"); System.IO.File.SetLastWriteTimeUtc(f, t0.AddSeconds(i * 11 + i % 3).UtcDateTime); }
System.IO.File.WriteAllText(Path.Combine(fr, "trailer_0413.png"), ""); System.IO.File.WriteAllText(Path.Combine(fr, "notes_1.txt"), "x");
var fs = FrameReader.Scan(fr, Now); Check("counts finished frames, not empty placeholders", fs.Done == 412, fs.Done); Check("speed from recent frames", fs.SecondsEach is > 10.5 and < 11.5, fs.SecondsEach);
var fe = new Engine(null); fe.AddFrames("Trailer render", fr, 900, false, Now.AddMinutes(-1)); fe.ScanFrames(Now); r = fe.Read(Now).Jobs.Single();
Check("488 frames at 11 seconds is about 90 minutes", r.Step == "Frame 412 of 900" && r.MidMinutes is > 85 and < 94, $"{r.MidMinutes} {r.Left}"); Console.WriteLine($"        shows: {r.Left}, {r.Finish}, {r.Line}");
for (var i = 413; i <= 420; i++) { var f = Path.Combine(fr, $"trailer_{i:0000}.png"); System.IO.File.WriteAllText(f, "x"); System.IO.File.SetLastWriteTimeUtc(f, Now.AddMinutes(180 + i * .2).UtcDateTime); }
Check("a long pause doesn't spoil the speed", FrameReader.Scan(fr, Now.AddMinutes(300)).SecondsEach is > 9 and < 13, FrameReader.Scan(fr, Now.AddMinutes(300)).SecondsEach);
Check("no new frames for an hour shows No update", ((Func<bool>)(() => { fe.ScanFrames(Now.AddMinutes(400)); return fe.Read(Now.AddMinutes(400)).Jobs.Single().Status == JobStatus.Quiet; }))());

PcTests.Run(Check, Part, temp);
await UpdateTests.Run(Check, Part);
Accuracy.Run(Check);
Directory.Delete(temp, true);
Console.WriteLine($"\n{good} passed, {bad} failed");
return bad == 0 ? 0 : 1;

sealed class PhoneHub(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken ct) { try { return Task.FromResult(answer(q)); } catch (HttpRequestException e) { return Task.FromException<HttpResponseMessage>(e); } } }

sealed class FakeHub : HttpMessageHandler
{
    public Dictionary<string, string> Files = []; public string Mode = "ok"; public int Calls, Blobs, FailBlobAfter = -1; public string? Ends; public bool OnlyGet = true;
    public void Reset() { Calls = Blobs = 0; }
    static string Sha(string s) => Convert.ToHexStringLower(System.Security.Cryptography.SHA1.HashData(Encoding.UTF8.GetBytes(s)));
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage q, CancellationToken ct)
    {
        Calls++; OnlyGet &= q.Method == HttpMethod.Get; var path = q.RequestUri!.AbsolutePath;
        HttpResponseMessage Say(HttpStatusCode c, string body) { var a = new HttpResponseMessage(c) { Content = new StringContent(body) }; if (Ends != null) a.Headers.TryAddWithoutValidation("github-authentication-token-expiration", Ends); return a; }
        switch (Mode)
        {
            case "offline": throw new HttpRequestException("No such host is known");
            case "slow": throw new TaskCanceledException("timed out");
            case "wrong": return Task.FromResult(Say(HttpStatusCode.Unauthorized, "{\"message\":\"Bad credentials\"}"));
            case "norepo": return Task.FromResult(Say(HttpStatusCode.NotFound, "{\"message\":\"Not Found\"}"));
            case "noread": return Task.FromResult(Say(HttpStatusCode.Forbidden, "{\"message\":\"Resource not accessible by personal access token\"}"));
            case "busy": var b = Say(HttpStatusCode.TooManyRequests, "{}"); b.Headers.RetryAfter = new(TimeSpan.FromSeconds(90)); return Task.FromResult(b);
            case "nojobs": return Task.FromResult(path.Contains("/git/") ? Say(HttpStatusCode.NotFound, "{}") : Say(HttpStatusCode.OK, "{}"));
            case "garbage": return Task.FromResult(Say(HttpStatusCode.OK, "<html>"));
        }
        if (path.EndsWith("/git/trees/HEAD:jobs"))
        {
            var tag = "\"" + Sha(string.Join("|", Files.OrderBy(f => f.Key).Select(f => f.Key + f.Value))) + "\"";
            if (q.Headers.TryGetValues("If-None-Match", out var had) && had.First() == tag) return Task.FromResult(Say(HttpStatusCode.NotModified, ""));
            var a = Say(HttpStatusCode.OK, JsonSerializer.Serialize(new { tree = Files.Select(f => new { path = f.Key, type = "blob", sha = Sha(f.Value), size = f.Value.Length }) }));
            a.Headers.TryAddWithoutValidation("ETag", tag); return Task.FromResult(a);
        }
        Blobs++; if (FailBlobAfter >= 0 && Blobs > FailBlobAfter) throw new HttpRequestException("lost");
        var sha = path.Split('/')[^1]; return Task.FromResult(Say(HttpStatusCode.OK, Files.Values.First(v => Sha(v) == sha)));
    }
}
