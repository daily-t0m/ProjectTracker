using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ProjectTracker.Core;
using ProjectTracker.Ui;
using Button = System.Windows.Controls.Button;

/// <summary>Opens the real window on a Windows machine, clicks through it and saves pictures. Not part of the app people get.</summary>
static class Program
{
    static int good, bad; static string folder = "";
    static void Check(string what, bool ok, object? got = null) { if (ok) good++; else bad++; Console.WriteLine($"  {(ok ? "ok   " : "FAIL ")} {what}{(ok ? "" : $"   got: {got}")}"); }
    static void Pump(int ms = 150) { var f = new DispatcherFrame(); var t = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Background, (_, _) => f.Continue = false, Dispatcher.CurrentDispatcher); t.Start(); Dispatcher.PushFrame(f); t.Stop(); }
    static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject { for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var c = VisualTreeHelper.GetChild(root, i); if (c is T t) yield return t; foreach (var x in All<T>(c)) yield return x; } }
    static T Named<T>(MainWindow w, string n) where T : class => (T)w.FindName(n);
    static void Click(ButtonBase b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(); }
    static void Click(MainWindow w, string text) => Click(All<Button>(w).First(b => b.IsVisible && b.Content as string == text));
    static string Words(DependencyObject o) => string.Join(" | ", All<TextBlock>(o).Where(t => t.IsVisible).Select(t => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text));

    static void Picture(MainWindow w, string name, double scale = 1.25)
    {
        Pump(250); var root = Named<Grid>(w, "Root"); root.UpdateLayout();
        var b = new RenderTargetBitmap((int)(root.ActualWidth * scale), (int)(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); b.Render(root);
        var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using var f = File.Create(Path.Combine(folder, name + ".png")); e.Save(f);
    }
    static void Overflow(MainWindow w, string where)
    {
        var root = Named<Grid>(w, "Root"); var out_ = new List<string>();
        foreach (var t in All<TextBlock>(root).Where(t => t.IsVisible && t.ActualWidth > 0)) { var p = t.TransformToAncestor(root).Transform(new(0, 0)); if (p.X < -1 || p.X + t.ActualWidth > root.ActualWidth + 1) out_.Add(t.Text); }
        var black = All<TextBlock>(root).Where(t => t.IsVisible && t.Text.Length > 0 && t.Foreground is SolidColorBrush { Color: { R: < 8, G: < 8, B: < 8 } }).Select(t => t.Text).ToList();
        Check($"no unreadable black text: {where}", black.Count == 0, string.Join(" / ", black.Take(4)));
        Check($"nothing runs off the side: {where}", out_.Count == 0, string.Join(" / ", out_.Take(4)));
    }

    /// <summary>After a release: finds it, downloads it and saves it the way the app does.</summary>
    static int RealUpdate(string folder)
    {
        using var u = new Updater(); var store = new Store(folder);
        var (found, text) = Task.Run(() => u.Check(new Version(0, 0, 1))).Result; Check($"finds the release: {text}", found != null, text); if (found == null) return 1;
        Check("the newest version isn't offered again", Task.Run(() => u.Check(found.Version)).Result.Update == null);
        var bytes = Task.Run(() => u.Download(found)).Result; Check($"downloads it and the fingerprint matches ({(bytes?.Length ?? 0) / 1_000_000} MB)", bytes != null); if (bytes == null) return 1;
        Check("saves it in the settings folder only", store.SaveInstaller(bytes) == Path.Combine(Path.GetFullPath(folder), "update.exe")); return bad == 0 ? 0 : 1;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--update")) return RealUpdate(args[^1]);
        folder = args.Length > 0 ? args[0] : "pictures"; Directory.CreateDirectory(folder);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Say.Zone = TimeZoneInfo.FindSystemTimeZoneById("Eastern Standard Time");
        var app = new App(); app.InitializeComponent(); var wrong = new List<string>(); app.DispatcherUnhandledException += (_, x) => { x.Handled = true; wrong.Add(x.Exception.ToString()); };
        var trace = new StringWriter(); PresentationTraceSources.Refresh(); PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(trace)); PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

        Console.WriteLine("\nThe window");
        var temp = Directory.CreateTempSubdirectory("ptcheck").FullName; var tracker = new Tracker(new Store(temp), Dispatcher.CurrentDispatcher, key: "github_pat_test", phoneHttp: new PhoneStub()); var set = tracker.Real.Settings; set.Movement = false; set.SetUp = true;
        tracker.Pretend(new(Link.Ok, "", DateTimeOffset.UtcNow.AddDays(80)), new(true, false, true, 38, 96, 64, 71), Examples.Work); tracker.PcChecked = DateTimeOffset.UtcNow; tracker.Real.Cache.LastGood = DateTimeOffset.UtcNow.AddMinutes(-1);
        using var tray = new Tray(); tray.Shown = true; var w = new MainWindow(tracker, tray) { Width = 1500, Height = 940 }; w.Show(); Pump(400); Console.WriteLine($"        screen {SystemParameters.PrimaryScreenWidth} by {SystemParameters.PrimaryScreenHeight}, window {w.ActualWidth} by {w.ActualHeight}"); w.Width = 1500; w.Height = 940; Pump(200);
        Check("opens with no jobs", Words(w).Contains("Nothing is running")); Picture(w, "00-empty", 1);
        tracker.ShowExamples(true); Pump(300); Picture(w, "01-main-needs-you"); Overflow(w, "main window");
        var text = Words(w); foreach (var s in new[] { "Needs you", "Stuck", "No update", "Working", "Done" }) Check($"shows {s}", text.Contains(s));
        Check("lettering is Oxanium", Theme.Font.GetTypefaces().Any(t => t.FaceNames.Values.Any(v => v.Contains("Light"))) && new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Light, FontStretches.Normal).TryGetGlyphTypeface(out var gt) && gt.FamilyNames.Values.Any(v => v.Contains("Oxanium")));
        var list = Named<System.Windows.Controls.ListBox>(w, "List"); w.Pick("gh:volcano", true); Pump(); Check("picking a job puts it in the ring", Named<System.Windows.Documents.Run>(w, "DName").Text == "Volcano map"); Picture(w, "02-main-working");
        w.Pick("gh:vendors", true); Pump(); Picture(w, "03-main-late"); w.Pick("frames:trailer", true); Pump(); Check("a render shows frames", Named<TextBlock>(w, "KeyOuter").Text.Contains("412") || Words(Named<Border>(w, "Detail")).Contains("frame 412 of 900"));
        w.Pick("gh:queue", true); Pump(); Check("quiet job says may have stopped", Words(Named<Border>(w, "Detail")).Contains("may have stopped"));
        var before = Named<TextBlock>(w, "QuietText").Text; for (var i = 0; i < 3; i++) Click(Named<Button>(w, "QuietMore")); Check("+ raises that job's limit until it counts as working", before == "45 min" && tracker.Now.Jobs.First(j => j.Key == "gh:queue").Status == JobStatus.Working, before);
        var counts = Named<WrapPanel>(w, "Counts"); Click(counts.Children.OfType<Button>().First(b => (JobStatus)b.Tag == JobStatus.Stuck)); Check("a count filters the list", list.Items.Count == 1, list.Items.Count); Click(counts.Children.OfType<Button>().First(b => (JobStatus)b.Tag == JobStatus.Stuck)); Check("and again shows all", list.Items.Count == 9, list.Items.Count);
        Click(w, "History"); Check("history opens", Words(w).Contains("35 min over") || Words(w).Contains("Within the estimate")); Picture(w, "04-history", 1); var hunt = All<System.Windows.Controls.TextBox>(w).First(t => t.IsVisible); hunt.Text = "japan"; Pump(); Check("history search", Words(w).Contains("1 of 3") && Words(w).Contains("Japan city map") && !Words(w).Contains("SKU import"), Words(w)); Picture(w, "16-search", 1); Click(w, "Clear"); Check("clear shows all again", Words(w).Contains("SKU import")); Click(w, "Back to all jobs");
        w.Pick("gh:battery", true); Pump(); Check("a project on its first run has no history button", !Named<Button>(w, "PastButton").IsVisible); w.Pick("gh:dam", true); Pump(); Check("a project has its own history button", Named<Button>(w, "PastButton") is { IsVisible: true, Content: "History (1)" }, Named<Button>(w, "PastButton").Content); Overflow(w, "history button"); Picture(w, "17-project-button", 1); Click(Named<Button>(w, "PastButton")); Check("which shows only that project", Words(w).Contains("Racing Game history") && Words(w).Contains("Japan city map") && !Words(w).Contains("SKU import")); Picture(w, "18-project-history", 1); Click(w, "Back to all jobs");
        Click(w, "PC jobs"); Check("PC jobs opens", Words(w).Contains("Watch a render")); Picture(w, "05-pc-jobs", 1); Click(w, "Back to all jobs");
        Click(w, "Settings"); Check("settings opens", Words(w).Contains("Windows Credential Manager")); Picture(w, "06-settings", 1); All<TextBlock>(w).First(t => t.Text == "Telling you").BringIntoView(); Pump(300); Check("the CPU temperature is offered, and is off", Words(w).Contains("Turn on") && Words(w).Contains("anti-cheat")); Picture(w, "23-cpu-temperature", 1); Overflow(w, "CPU temperature setting");
        var box = All<PasswordBox>(w).First(); var paste = false; for (var i = 0; i < 5 && !paste; i++) try { System.Windows.Clipboard.SetText("ghp_" + new string('a', 40)); Click(w, "Paste"); paste = box.Password.StartsWith("ghp_"); } catch (System.Runtime.InteropServices.ExternalException) { Pump(200); }
        Check("the Paste button works", paste); box.Clear(); box.Focus(); box.Paste(); Check("Ctrl+V style paste works", box.Password.StartsWith("ghp_"), box.Password.Length);
        Click(All<Button>(w).First(b => b.IsVisible && b.Content is "Save key" or "Replace key")); Check("an older key that can write is refused", Words(w).Contains("older kind of key")); System.Windows.Clipboard.Clear(); Click(w, "Back to all jobs");
        Click(w, "Add job"); Picture(w, "07-add-job", 1); var name = All<System.Windows.Controls.TextBox>(w).First(t => t.IsVisible); name.Text = "Paint the hall"; Click(w, "2 h"); Click(All<Button>(w).Last(b => b.IsVisible && b.Content is "Add job"));
        Check("a job added by hand shows up", tracker.Now.Jobs.Any(j => j.Project == "Paint the hall"), tracker.Now.Jobs.Count); Click(w, "Mark finished"); Check("mark finished", tracker.Now.Jobs.Single().Status == JobStatus.Done && tracker.Now.Past.Count == 0); Click(w, "Move to history"); Check("move to history", tracker.Now.Jobs.Count == 0 && tracker.Now.Past.Count == 1);
        tracker.ShowExamples(true); w.Width = 1000; Pump(300); Picture(w, "08-middle", 1); Overflow(w, "middle width"); w.Width = 345; w.Height = 1000; Pump(300); Picture(w, "09-strip", 1.5); Overflow(w, "narrow strip");
        w.Pick("gh:dam", true); Pump(); Picture(w, "10-strip-open", 1.25); Overflow(w, "job opened in the strip"); Click(Named<Button>(w, "BackButton")); Check("back button returns to the list", list.IsVisible);

        w.Width = 1500; Pump(300); string Flat(TextBlock t) => new System.Windows.Documents.TextRange(t.ContentStart, t.ContentEnd).Text.Replace('\u00A0', ' '); var foot = Flat(Named<TextBlock>(w, "FootLeft")); Check("bottom bar: CPU, GPU, CPU temp, GPU temp, nothing else", System.Text.RegularExpressions.Regex.Replace(foot, " +", " ") == "CPU 38% GPU 96% CPU temp 71 °C GPU temp 64 °C", foot);
        tracker.ShowExamples(false); Pump(); Check("and when GitHub and the PC folder were checked", Named<TextBlock>(w, "FootRight").Text is var fr0 && fr0.Contains("GitHub checked") && fr0.Contains("PC folder checked"), Named<TextBlock>(w, "FootRight").Text); Picture(w, "15-bottom", 1);
        using (var core = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew("PtCore", 4096)) using (var v = core.CreateViewAccessor()) { v.Write(1536, 2u); v.Write(1540, 1u); v.Write(1544, 55f); v.Write(1548, 61f); Check("CPU temperature from Core Temp's layout", CpuHeat.CoreTemp("PtCore") == 61); }
        using (var hw = System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew("PtHw", 4096)) using (var v = hw.CreateViewAccessor()) { v.Write(0, 0x53695748u); v.Write(32, 100u); v.Write(36, 316u); v.Write(40, 2u); v.Write(100, 1u); v.Write(416, 1u); var l = System.Text.Encoding.ASCII.GetBytes("CPU Package"); v.WriteArray(416 + 12, l, 0, l.Length); v.Write(416 + 284, 67.4); Check("and from HWiNFO's", CpuHeat.HwInfo("PtHw") is > 67 and < 68); } Check("without either: no number", CpuHeat.Read() == null);
        Console.WriteLine("\nClaude usage"); tracker.ShowExamples(false); w.ClosePage(); Pump(); Check("hidden until it is set up", Named<TextBlock>(w, "UsageLine").Visibility != Visibility.Visible); var clockNow = DateTimeOffset.UtcNow;
        string Line() => new System.Windows.Documents.TextRange(Named<TextBlock>(w, "UsageLine").ContentStart, Named<TextBlock>(w, "UsageLine").ContentEnd).Text; w.Width = 1500; tracker.Usage = new(new(84.2, clockNow.AddMinutes(95)), new(61, clockNow.AddDays(3)), clockNow); w.Render(); Pump(300);
        Check("shows both limits by the clock", Line().Contains("Claude 5-hour 84% used, resets") && Line().Contains("Weekly 61% used, resets"), Line()); Picture(w, "24-usage"); Overflow(w, "usage line"); w.Width = 900; Pump(300); Overflow(w, "usage line, narrower"); Picture(w, "25-usage-narrow"); w.Width = 1500; tracker.Usage = null; w.Render(); tracker.ShowExamples(true); Pump(200);
        tracker.ShowExamples(false); tracker.Usage = new(new(84.2, clockNow.AddMinutes(95)), new(61, clockNow.AddDays(3)), clockNow.AddHours(-3)); w.Render(); var seenAll = ""; bool Inside(FrameworkElement e) { var bar = Named<Border>(w, "HeadBar"); var box = e.TransformToAncestor(bar).TransformBounds(new(0, 0, e.ActualWidth, e.ActualHeight)); return e.ActualWidth > 0 && box.Left >= 0 && box.Right <= bar.ActualWidth - 20 && LayoutInformation.GetLayoutClip(e) == null; }
        foreach (var wide in new[] { 1900, 1500, 1300, 1200, 1185, 1100, 900, 720 })
        {
            w.Width = wide; w.Render(); Pump(200); if (!Inside(Named<Button>(w, w.ActualWidth >= 1180 ? "SettingsButton" : "MidMenu"))) seenAll += $" button at {wide};"; if (!Inside(Named<TextBlock>(w, "UsageLine"))) seenAll += $" usage at {wide};"; foreach (var b in Named<WrapPanel>(w, "Counts").Children.OfType<Button>()) if (!Inside(b)) seenAll += $" count at {wide};";
            if (wide == 1200) Picture(w, "27-usage-buttons", 1);
        }
        Check("the usage line never pushes a button off the window", seenAll.Length == 0, seenAll); tracker.Usage = null; w.Width = 1500; w.Render(); tracker.ShowExamples(true); Pump(200);
        Console.WriteLine("\nPhone widget"); w.Width = 1500; w.Render(); tracker.ShowExamples(true); Click(w, "Settings"); System.Windows.Controls.TextBox Page() => All<System.Windows.Controls.TextBox>(w).First(t => t.MaxLength == 200); Page().BringIntoView(); Pump(300);
        Check("off at first, with nothing sent", !set.Phone && PhoneStub.Asked.Count == 0 && !All<Button>(w).Any(b => b.IsVisible && b.Content is "Copy widget link")); Page().Text = "https://evil.com"; Click(w, "Start sending"); Pump(300); Check("only a workers.dev address is taken", !set.Phone && Words(w).Contains("isn't a workers.dev address") && PhoneStub.Asked.Count == 0);
        Page().Text = "test-page.me.workers.dev"; Click(w, "Start sending"); Pump(1500); Check("turning it on sends the list", set.Phone && PhoneStub.Asked is [{ How: "POST" }] && Words(w).Contains("On. Last sent"), string.Join(", ", PhoneStub.Asked)); Picture(w, "26-phone", 1); Overflow(w, "phone settings");
        var linked = ""; for (var i = 0; i < 5 && linked.Length == 0; i++) try { Click(w, "Copy widget link"); linked = System.Windows.Clipboard.GetText(); } catch (System.Runtime.InteropServices.ExternalException) { Pump(300); } Check("the widget link is copied", linked.StartsWith("https://test-page.me.workers.dev/j/") && linked == PhoneStub.Asked[0].Url);
        var hush = KeyVault.Load("Project Tracker phone page"); Check("the secret is in Windows Credential Manager and in no file", hush is { Length: 43 } && !Directory.EnumerateFiles(temp).Any(f => File.ReadAllText(f).Contains(hush)) && !linked.Contains(hush));
        Click(w, "Stop and delete the list"); Pump(800); Check("stopping deletes the list", !set.Phone && PhoneStub.Asked[^1].How == "DELETE" && Words(w).Contains("Start sending")); KeyVault.Remove("Project Tracker phone page"); tracker.ShowExamples(false); w.ClosePage(); Pump();
        Console.WriteLine("\nCPU temperature"); const string shared = @"Local\PtHeat"; Check("no reader: no number", CpuShare.Read(shared) == null);
        using (var give = new CpuShare.Writer(shared, "D:P(A;;GA;;;WD)")) { give.Set(null); Check("a reader without a sensor says so", CpuShare.Read(shared) is double.NaN); give.Set(61.4); Check("a reading comes across", CpuShare.Read(shared) == 61.4); }
        Check("Intel's own name is used first", CpuReader.Pick([("CPU Core #1", 71f), ("CPU Core #1 Distance to TjMax", 29f), ("Core Max", 72f), ("CPU Package", 70f)]) == 70); Check("and AMD's", CpuReader.Pick([("Core (Tctl/Tdie)", 58f), ("CCD1 (Tdie)", 55f)]) == 58); Check("empty sensors give nothing", CpuReader.Pick([("CPU Package", null), ("Core Max", 0f)]) == null);
        Check("it's off on a new PC", !CpuReader.Installed);
        Console.WriteLine("\nKey and connection messages"); tracker.ShowExamples(false); w.Width = 1500; w.Height = 940; tracker.Real.Cache.LastGood = DateTimeOffset.UtcNow.AddMinutes(-25);
        foreach (var (l, m, want) in new[] { (Link.Offline, "Can't reach GitHub", "25 min ago"), (Link.WrongKey, "GitHub refused your key. It may be wrong, deleted or expired", "refused your key"), (Link.NoAccess, "Your key doesn't include your-name/racing-game", "doesn't include") }) { tracker.Pretend(new(l, m), tracker.Pc, Examples.Work); Pump(); Check($"{l} is shown", Named<TextBlock>(w, "BannerText").Text.Contains(want), Named<TextBlock>(w, "BannerText").Text); if (l == Link.WrongKey) Picture(w, "11-wrong-key", 1); Check($"{l} doesn't claim nothing is running", !Words(w).Contains("Nothing is running")); }
        tracker.Pretend(new(Link.Ok, "", DateTimeOffset.UtcNow.AddDays(4.5)), tracker.Pc, Examples.Work); Pump(); Check("key about to end is shown", Named<TextBlock>(w, "BannerText").Text.Contains("in 5 days"), Named<TextBlock>(w, "BannerText").Text);

        tracker.Pretend(new(Link.Ok, "", DateTimeOffset.UtcNow.AddDays(90)), tracker.Pc, Examples.Work); tracker.PretendUpdate(new(new(9, 1, 0), "Example of a new version.", 1, 1, ""), "Version 9.1.0 is ready."); Pump(); Check("a new version is offered", Named<TextBlock>(w, "BannerText").Text.StartsWith("Version 9.1.0 is ready") && Named<Button>(w, "BannerButton").Content is "Update now"); Click(w, "Settings"); Check("settings shows the version and both buttons", Words(w).Contains("You have version") && All<Button>(w).Count(b => b.IsVisible && b.Content is "Update now" or "Check for updates") >= 2); All<ScrollViewer>(w).First(s => s.IsVisible && s.ScrollableHeight > 0).ScrollToEnd(); Picture(w, "14-update", 1); tracker.PretendUpdate(null, ""); Click(w, "Back to all jobs");

        Console.WriteLine("\n30 jobs"); var now = DateTimeOffset.UtcNow; string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ssZ");
        string[] projects = ["Racing Game", "Sales Report", "Recipe Site", "Weather App", "Music Player", "Home Budget"]; tracker.Pretend(new(Link.Ok, "", now.AddDays(90)), tracker.Pc, Examples.Work);
        for (var i = 0; i < 30; i++) { var state = i < 2 ? "needs_me" : i == 2 ? "stuck" : "working"; tracker.Real.Cache.Files[$"j{i}.json"] = new() { Sha = "s" + i, Text = $$"""{"state":"{{state}}","project":"{{projects[i % 6]}}","job":"Example job {{i + 1}}","chat":"c","note":"Example note {{i + 1}}","started":"{{Iso(now.AddMinutes(-90 - i))}}","updated":"{{Iso(now.AddMinutes(i is 3 or 4 ? -70 : -4))}}","current_step":2,"steps":[{"name":"First","finished":"{{Iso(now.AddMinutes(-80))}}"},{"name":"Second"},{"name":"Third"},{"name":"Fourth"}],"minutes_left":{"low":{{10 + i * 9}},"high":{{25 + i * 17}} } }""" }; }
        tracker.Real.Cache.Files["broken.json"] = new() { Sha = "b", Text = "{oops" }; var clock = Stopwatch.StartNew(); tracker.Look(); Pump(1); Named<Grid>(w, "Root").UpdateLayout(); Check($"30 jobs draw quickly ({clock.ElapsedMilliseconds} ms)", clock.ElapsedMilliseconds < 1500 && list.Items.Count == 30); Picture(w, "12-thirty"); Check("the broken file is mentioned", Named<TextBlock>(w, "BannerText").Text.Contains("broken.json"));

        Console.WriteLine("\nMovement and load"); double Load(int ms) { using var p = Process.GetCurrentProcess(); var a = p.TotalProcessorTime; var s = Stopwatch.StartNew(); Pump(ms); p.Refresh(); return 100 * (p.TotalProcessorTime - a).TotalMilliseconds / s.ElapsedMilliseconds; }
        Pump(1500); var idle = Load(5000); set.Movement = true; w.ApplySettings(); w.Activate(); Pump(2500); var moving = Load(6000); w.Hide(); Pump(500); var hiddenLoad = Load(6000); Console.WriteLine($"        one processor core: {idle:0.0}% still, {moving:0.0}% moving, {hiddenLoad:0.0}% hidden (this machine draws without a graphics card)"); Check("nearly nothing when hidden", hiddenLoad < 5, hiddenLoad); w.Show(); Pump();
        set.Movement = false; w.ApplySettings();

        Console.WriteLine("\nWork on this PC, with no GitHub key"); w.Hide(); var pc = Path.Combine(temp, "pc"); var records = Path.Combine(temp, "claude", "projects", "C--ProjectTracker-Racing Game"); Directory.CreateDirectory(records); Directory.CreateDirectory(pc);
        foreach (var d in new[] { "Racing Game", "MiniGolf", "MiniGolf\\.git", "sim\\out", "jobs" }) Directory.CreateDirectory(Path.Combine(@"C:\ProjectTracker", d)); File.WriteAllText(@"C:\ProjectTracker\MiniGolf\course.js", "x"); var t0 = DateTimeOffset.UtcNow;
        string At(double m) => t0.AddMinutes(m).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        File.WriteAllText(Path.Combine(records, "one.jsonl"), string.Join("\n",
            $$"""{"type":"ai-title","aiTitle":"Dam break flood"}""", $$"""{"type":"user","timestamp":"{{At(-34)}}","cwd":"C:\\ProjectTracker\\Racing Game","message":{"role":"user","content":"Add the flood"} }""",
            $$"""{"type":"assistant","timestamp":"{{At(-22)}}","message":{"role":"assistant","content":[{"type":"tool_use","name":"TodoWrite","input":{"todos":[{"content":"Build the wall","status":"completed","activeForm":"a"},{"content":"Add the water","status":"in_progress","activeForm":"Making the water break through the wall"},{"content":"Debris and spray","status":"pending","activeForm":"b"},{"content":"Test it","status":"pending","activeForm":"c"}]} }]} }""") + "\n");
        File.WriteAllText(@"C:\ProjectTracker\jobs\brush-tools_foam.json", $$"""{"format":1,"project":"brush-tools","job":"Foam brush","chat":"Claude Code","state":"needs_me","current_step":2,"note":"Soft or hard edges?","started":"{{At(-50)}}","updated":"{{At(-6)}}","waits":[{"from":"{{At(-6)}}","to":null}],"steps":[{"name":"Brush shape","finished":"{{At(-30)}}"},{"name":"Edges","finished":null},{"name":"Export","finished":null}] }""");
        var fake = Path.Combine(temp, "blender.exe"); File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), fake); var run = Process.Start(new ProcessStartInfo(fake, @"/k rem -b C:\ProjectTracker\sim\water.blend -o C:\ProjectTracker\sim\out\f_#### -s 1 -e 250 -a") { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true })!;
        for (var i = 1; i <= 60; i++) { var fr = $@"C:\ProjectTracker\sim\out\f_{i:0000}.png"; File.WriteAllText(fr, "x"); File.SetLastWriteTimeUtc(fr, run.StartTime.ToUniversalTime().AddSeconds(i * .15)); }
        Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", Path.Combine(temp, "claude")); Pump(11000);
        var alone = new Tracker(new Store(pc), Dispatcher.CurrentDispatcher); alone.Real.Settings.Movement = false; var w2 = new MainWindow(alone, tray) { Width = 1500, Height = 940 }; w2.Show(); File.SetLastWriteTimeUtc(@"C:\ProjectTracker\MiniGolf\course.js", DateTime.UtcNow.AddMinutes(-3)); alone.Start(); Pump(6000); Check("one saved file isn't shown as work", !alone.Now.Jobs.Any(x => x.Project == "MiniGolf")); File.WriteAllText(@"C:\ProjectTracker\MiniGolf\course.js", "y"); alone.ScanFolders(); Pump(7000); w2.ClosePage(); Pump(300);
        JobRow? Find(string p) => alone.Now.Jobs.FirstOrDefault(x => x.Project == p); Check("Claude Code session, with its steps", Find("Racing Game") is { Name: "Dam break flood", Step: "Step 2 of 4: Add the water" }, Find("Racing Game")?.Step); Check("a real background process is read and its frames counted", Find("sim") is { Name: "Render water.blend", Step: "Frame 60 of 250" }, Find("sim")?.Step ?? "missing");
        Check("job file from C:\\ProjectTracker\\jobs", Find("brush-tools") is { Status: JobStatus.NeedsYou, Line: "Soft or hard edges?" }, Find("brush-tools")?.Line); Check("a changing folder", Find("MiniGolf") is { Name: "Files changing" }, Find("MiniGolf")?.Name); Check("nobody asked GitHub", alone.Link.Link == Link.NoKey); w2.Pick(Find("Racing Game")?.Key ?? "", true); Pump(200); Picture(w2, "13-this-pc"); Overflow(w2, "this PC");
        run.Kill(true); run.WaitForExit(); Pump(8000); Check("the render stops showing when it closes", Find("sim")?.Name != "Render water.blend", Find("sim")?.Name);
        w2.Hide(); Pump(8000); var fresh = @"C:\ProjectTracker\jobs\bench_speed.json"; File.WriteAllText(fresh + ".tmp", $$"""{"state":"working","project":"bench","job":"Speed","started":"{{At(-1)}}","updated":"{{At(0)}}"}"""); File.Move(fresh + ".tmp", fresh); var seen = Stopwatch.StartNew(); while (Find("bench")?.Name != "Speed" && seen.ElapsedMilliseconds < 8000) Pump(50); Check($"a saved job file shows up almost at once, even with the window hidden ({seen.ElapsedMilliseconds} ms)", seen.ElapsedMilliseconds < 3000);
        // The way PROMPT-CHAT.txt says to do it, with its own example.
        var guide = File.ReadAllText("app/Release/PROMPT-CHAT.txt"); var from = guide.IndexOf("\n{") + 1; var sample = guide[from..(guide.IndexOf("\n}", from) + 2)]; fresh = @"C:\ProjectTracker\jobs\garden-app_login-page.json"; File.WriteAllText(fresh + ".tmp", sample); File.Move(fresh + ".tmp", fresh); Pump(3000);
        Check("the example job in PROMPT-CHAT.txt shows in the app", Find("Garden App") is { Name: "Building the login page", Step: "Step 3 of 5: Connect accounts" }, Find("Garden App")?.Step ?? "missing");
        alone.Dispose(); Environment.SetEnvironmentVariable("CLAUDE_CONFIG_DIR", null); foreach (var d in new[] { "jobs", "sim", "MiniGolf", "Racing Game" }) Directory.Delete(Path.Combine(@"C:\ProjectTracker", d), true);

        Console.WriteLine("\nA new PC"); var newcomer = new Tracker(new Store(Path.Combine(temp, "new")), Dispatcher.CurrentDispatcher); newcomer.Real.Settings.Movement = false; var w3 = new MainWindow(newcomer, tray) { Width = 1500, Height = 940 }; w3.Show(); Pump(400);
        Check("asks for the folder first", Words(w3).Contains("Set up Project Tracker")); Check("starts empty, with nobody's details", newcomer.Now.Jobs.Count == 0 && newcomer.Now.Past.Count == 0 && newcomer.Real.Settings is { Owner: "", Repo: "" }); Picture(w3, "21-first-start"); Overflow(w3, "first start");
        var fields = All<System.Windows.Controls.TextBox>(w3).Where(t => t.IsVisible).ToList(); fields[0].Text = "somewhere"; Click(w3, "Start"); Check("a half path is refused", Words(w3).Contains("full folder path") && !newcomer.Real.Settings.SetUp);
        fields[0].Text = @"C:\NotThereYet"; fields[1].Text = "just-a-name"; Click(w3, "Start"); Check("a half repo name is refused", Words(w3).Contains("your-name/repo-name")); fields[1].Text = ""; Click(w3, "Start"); Pump();
        Check("works with only the folder", newcomer.Real.Settings is { SetUp: true, WorkFolder: @"C:\NotThereYet", Owner: "" } && !Words(w3).Contains("Set up Project Tracker")); Check("the app didn't make the folder", !Directory.Exists(@"C:\NotThereYet")); Click(w3, "Settings"); Overflow(w3, "settings with the folder box"); Picture(w3, "22-settings", 1); w3.Width = 345; Pump(300); Overflow(w3, "settings in the strip"); newcomer.Dispose(); w3.Hide();
        Check("setup isn't asked twice", !new Store(Path.Combine(temp, "new")).Used && new Tracker(new Store(Path.Combine(temp, "new")), Dispatcher.CurrentDispatcher).Real.Settings.SetUp);
        var older = Path.Combine(temp, "older"); Directory.CreateDirectory(older); File.WriteAllText(Path.Combine(older, "settings.json"), """{"Owner":"someone","Repo":"ProjectTracker","WorkFolder":"C:\\Work"}"""); using (var kept = new Tracker(new Store(older), Dispatcher.CurrentDispatcher)) Check("someone updating keeps their settings and isn't asked", kept.Real.Settings is { SetUp: true, Owner: "someone", WorkFolder: @"C:\Work" });

        Console.WriteLine("\nTray and notifications"); foreach (var n in new[] { 16, 24, 32 }) foreach (var (p, need, tag) in new[] { (.0, false, "none"), (.3, false, "30"), (.8, false, "80"), (.45, true, "needs") }) using (var b = Tray.Draw(n, p, need)) if (n == 32) b.Save(Path.Combine(folder, $"tray-{tag}.png"));
        tray.Update(tracker.Now); var said = true; try { tray.Say("Racing Game, Dam break needs you", "Should the wave be 6 or 9 meters high?", "gh:dam"); Pump(500); } catch (Exception e) { said = false; Console.WriteLine(e); } Check("a notification can be sent", said); Check("the tones are real sound files", Tones.NeedsYou().Length > 20000 && Tones.Finished().Length > 20000);

        Console.WriteLine("\nWindows Credential Manager"); const string test = "Project Tracker test"; var secret = "github_pat_" + new string('z', 82); Check("saves and reads back", KeyVault.Save(secret, test) && KeyVault.Load(test) == secret); KeyVault.Remove(test); Check("removes", KeyVault.Load(test) == null);
        Check("the key is in no file", !Directory.EnumerateFiles(temp).Any(f => File.ReadAllText(f).Contains("github_pat")));
        Console.WriteLine("\nThis PC"); using (var stats = null as IDisposable) { var s = new PcStats(); Thread.Sleep(400); var r = s.Read(); Check($"processor load reads ({r.Cpu}%)", r.Cpu is >= 0 and <= 100); Console.WriteLine($"        graphics card: {(r.Gpu == null ? "none on this machine, so not tested" : r.Gpu + "%")}"); }
        foreach (var (p, yes) in new[] { (@"C:\Users\t\.local\bin\claude.exe", true), (@"C:\Users\t\AppData\Roaming\Claude\claude-code\2.1.0\claude.exe", true), (@"C:\Users\t\AppData\Local\AnthropicClaude\app-1.0\claude.exe", false), (@"C:\Program Files\WindowsApps\Claude_1.0\app\Claude.exe", false) }) Check($"{(yes ? "Claude Code" : "Claude desktop app")}: {p}", PcStats.IsClaudeCode(p) == yes);

        Console.WriteLine("\nReal GitHub"); var token = Environment.GetEnvironmentVariable("READ_KEY");
        if (!string.IsNullOrEmpty(token))
        {
            LinkState Ask(string k) { using var g = new GitHubReader(() => k); return Task.Run(() => g.Check(new Cache(), Updater.Owner, Updater.Repo, DateTimeOffset.UtcNow)).Result.State; }
            var ok = Ask(token); Check("the public repo holds no jobs", ok.Link == Link.NoJobs, ok.Link + " " + ok.Message); var no = Ask("github_pat_wrong"); Check("a wrong key is refused", no.Link == Link.WrongKey, no.Message);
        }
        Check("no errors while clicking around", wrong.Count == 0, string.Join("\n", wrong.Take(2))); var binding = trace.ToString(); Check("every label on screen is wired up", binding.Length == 0, binding.Length > 900 ? binding[..900] : binding);
        tracker.Dispose(); Directory.Delete(temp, true); Console.WriteLine($"\n{good} passed, {bad} failed"); return bad == 0 ? 0 : 1;
    }
}

sealed class PhoneStub : System.Net.Http.HttpMessageHandler
{
    public static readonly List<(string How, string Url)> Asked = [];
    protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage q, CancellationToken ct) { Asked.Add((q.Method.Method, q.RequestUri!.ToString())); return Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent("{}") }); }
}
