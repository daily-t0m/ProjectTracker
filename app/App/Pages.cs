using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ProjectTracker.Core;
using Brush = System.Windows.Media.Brush;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace ProjectTracker.Ui;

/// <summary>A screen that covers the job list: history, PC jobs, settings, add job.</summary>
public abstract class Page : StackPanel
{
    protected readonly MainWindow Win; protected readonly Tracker Tracker; protected bool Narrow;
    protected Page(MainWindow w, Tracker t, string title, bool back = true)
    {
        Win = w; Tracker = t; Margin = new(24, 18, 24, 28); MaxWidth = 1000; HorizontalAlignment = HorizontalAlignment.Left;
        if (back) Add(Press("Back to all jobs", w.ClosePage), 0, 16); Add(Words(title, 27, null, FontWeights.Medium), 0, 14);
    }
    public virtual void Refresh() { }
    public void Fit(double width) { Narrow = width < 760; Margin = Narrow ? new(16, 14, 14, 20) : new(24, 18, 24, 28); Refitted(); }
    protected virtual void Refitted() { }

    protected T Add<T>(T e, double above = 0, double below = 0) where T : FrameworkElement { e.Margin = new(e.Margin.Left, above, e.Margin.Right, below); Children.Add(e); return e; }
    protected static TextBlock Words(string t, double size = 15, Brush? color = null, FontWeight? weight = null) => new() { Text = t, FontSize = size, Foreground = color ?? Theme.Text, FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
    protected static Button Press(string t, Action does, bool main = false) { var b = new Button { Content = t, HorizontalAlignment = HorizontalAlignment.Left }; if (main) b.Style = (Style)System.Windows.Application.Current.FindResource("Main"); b.Click += (_, _) => does(); return b; }
    protected static CheckBox Tick(string t, string? more, bool on, Action<bool> does)
    {
        var p = new StackPanel(); p.Children.Add(Words(t)); if (more != null) p.Children.Add(Words(more, 13.5, Theme.Muted));
        var c = new CheckBox { Content = p, IsChecked = on, Margin = new(0, 0, 0, 12), HorizontalAlignment = HorizontalAlignment.Left }; c.Click += (_, _) => does(c.IsChecked == true); return c;
    }
    protected static WrapPanel Side(params UIElement[] all) { var p = new WrapPanel(); foreach (var a in all) { if (a is FrameworkElement f) f.Margin = new(0, 0, 8, 8); p.Children.Add(a); } return p; }
    protected TextBlock Head(string t) => Add(Words(t, 19, null, FontWeights.Medium), 20, 10);
    protected static Border Ruled(UIElement e) => new() { BorderBrush = Theme.Line, BorderThickness = new(0, 0, 0, 1), Padding = new(0, 9, 0, 9), Child = e };
}

public sealed class HistoryPage : Page
{
    readonly StackPanel list = new(); string last = ""; readonly TextBox find = new() { Width = 340, HorizontalAlignment = HorizontalAlignment.Left }; readonly TextBlock count = Words("", 14, Theme.Muted); readonly Button clear;
    readonly string? project;
    public HistoryPage(MainWindow w, Tracker t, string? project = null) : base(w, t, project == null ? "History" : project + " history") {
        this.project = project; if (project != null) Add(Press("All history", () => w.Go(new HistoryPage(w, t))), 0, 14); Add(Words(project != null ? "Everything this project has finished, including earlier runs of the same job." : "Finished jobs move here after a week. Real time leaves out time spent waiting for you or stuck.", 14, Theme.Muted), 0, 14);
        Add(Words(project != null ? "Search by job or day" : "Search by project, job or day", 14, Theme.Muted), 0, 4); clear = Press("Clear", () => { find.Clear(); find.Focus(); }); count.VerticalAlignment = VerticalAlignment.Center; Add(Side(find, clear, count), 0, 6); find.TextChanged += (_, _) => { last = ""; Refresh(); }; Add(list); Refresh(); Loaded += (_, _) => find.Focus();
    }
    protected override void Refitted() { last = ""; Refresh(); }
    public override void Refresh()
    {
        var all = project == null ? Tracker.Now.Past : Tracker.Now.Of(project); var found = all.Where(r => r.Matches(find.Text)).ToList(); var rows = found.Take(200).ToList(); clear.IsEnabled = find.Text.Length > 0; count.Text = find.Text.Trim().Length > 0 ? $"{found.Count} of {all.Count}" : $"{all.Count} job{(all.Count == 1 ? "" : "s")}"; var sign = Narrow + string.Join("|", rows.Select(r => r.ToString())); if (sign == last) return; last = sign;
        list.Children.Clear(); if (rows.Count == 0) { list.Children.Add(Words(all.Count == 0 ? "Nothing here yet." : "No finished job matches that.", 15, Theme.Muted)); return; }
        if (!Narrow) list.Children.Add(Row("Job", "Ended", "First estimate", "Real time", "How close", Theme.Muted, null, true));
        foreach (var r in rows)
            if (Narrow) { var p = new StackPanel(); p.Children.Add(Words($"{r.Project} {r.Name}".Trim(), 15.5, null, FontWeights.Medium)); p.Children.Add(Words($"{(r.Stopped ? "Stopped" : "Done")} {Say.Lower(r.Ended)}", 13.5, r.Stopped ? Theme.Quiet : Theme.Done)); p.Children.Add(Words($"First estimate: {Say.Lower(r.First)}. Real: {r.Real}", 13.5, Theme.Muted)); if (r.Compared.Length > 0) p.Children.Add(Words(r.Compared, 13.5)); list.Children.Add(Ruled(p)); }
            else list.Children.Add(Row($"{r.Project}|{r.Name}", r.Ended, r.First, r.Real, r.Compared, Theme.Text, r.Stopped));
    }
    static Border Row(string job, string ended, string first, string real, string close, Brush ink, bool? stopped, bool head = false)
    {
        var g = new Grid(); foreach (var w in new[] { 300.0, 200, 150, 130, 220 }) g.ColumnDefinitions.Add(new() { Width = new(w) });
        void Put(int c, string t, Brush b, FontWeight? weight = null) { var x = Words(t, 14.5, b, weight); x.Margin = new(0, 0, 12, 0); x.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(x, c); g.Children.Add(x); }
        if (head) Put(0, job, ink); else { var p = new StackPanel(); var two = job.Split('|', 2); p.Children.Add(Words(two[0], 15.5, null, FontWeights.Medium)); if (two[1].Length > 0) p.Children.Add(Words(two[1], 14, Theme.Muted)); g.Children.Add(p); }
        if (head) Put(1, ended, ink); else { var p = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; p.Children.Add(Words(stopped == true ? "Stopped" : "Done", 14.5, stopped == true ? Theme.Quiet : Theme.Done, FontWeights.Medium)); p.Children.Add(Words(ended, 13.5, Theme.Muted)); Grid.SetColumn(p, 1); g.Children.Add(p); }
        Put(2, first, first == "Not recorded" ? Theme.Muted : ink); Put(3, real, ink); Put(4, close, ink); return Ruled(g);
    }
}

public sealed class AddPage : Page
{
    readonly TextBox name = new() { Width = 340, HorizontalAlignment = HorizontalAlignment.Left }, project = new() { Width = 340, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock time = Words("", 30, null, FontWeights.Light), wrong = Words("", 14, Theme.Stuck); int minutes = 60;
    public AddPage(MainWindow w, Tracker t) : base(w, t, "Add a job")
    {
        Add(Words("For anything that doesn't report to GitHub. It stays on this PC.", 14, Theme.Muted), 0, 16);
        Add(Words("Name", 14, Theme.Muted), 0, 4); Add(name, 0, 14); Add(Words("Project, if it has one", 14, Theme.Muted), 0, 4); Add(project, 0, 16);
        Add(Words("How long you think it will take", 14, Theme.Muted), 0, 2); Add(time, 0, 8);
        Add(Side(Press("− 1 h", () => Set(minutes - 60)), Press("− 15 min", () => Set(minutes - 15)), Press("+ 15 min", () => Set(minutes + 15)), Press("+ 1 h", () => Set(minutes + 60))));
        Add(Side(new[] { 30, 60, 120, 240, 480 }.Select(m => (UIElement)Press(Say.Span(m), () => Set(m))).ToArray()), 0, 10); Add(wrong, 0, 4);
        Add(Press("Add job", Save, true)); Set(60); Loaded += (_, _) => name.Focus();
    }
    void Set(int m) { minutes = Math.Clamp(m, 5, 60 * 24 * 14); time.Text = Say.Span(minutes); }
    void Save()
    {
        if (name.Text.Trim().Length == 0) { wrong.Text = "Give the job a name."; name.Focus(); return; }
        if (Tracker.Examples) Tracker.ShowExamples(false);
        Tracker.Real.AddByHand(project.Text, name.Text, minutes, DateTimeOffset.UtcNow); Tracker.Look(); Win.ClosePage();
    }
}

public sealed class PcPage : Page
{
    readonly TextBox name = new() { Width = 300, HorizontalAlignment = HorizontalAlignment.Left }, total = new() { Width = 120, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 7 };
    readonly TextBlock folder = Words("No folder picked", 14, Theme.Muted), wrong = Words("", 14, Theme.Stuck), programs = Words("", 15); readonly CheckBox fresh; readonly StackPanel work = new(); string? path; string last = "";
    public PcPage(MainWindow w, Tracker t) : base(w, t, "PC jobs")
    {
        Add(programs, 0, 4); Head("Watch a render or simulation");
        Add(Words("Pick the folder its frames are saved to. The app counts finished frames and never opens or changes them.", 14, Theme.Muted), 0, 12);
        Add(Side(Press("Pick folder", PickFolder), folder), 0, 4); folder.VerticalAlignment = VerticalAlignment.Center;
        Add(Words("Total number of frames", 14, Theme.Muted), 0, 4); Add(total, 0, 12); total.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
        Add(Words("Name", 14, Theme.Muted), 0, 4); Add(name, 0, 14); fresh = Tick("Count only frames made from now on", "Use this when the folder still has frames from an earlier render.", false, _ => { }); Add(fresh, 0, 10);
        Add(wrong, 0, 4); Add(Press("Start watching", Save, true)); Head(t.Real.Settings.WorkFolder); Add(work); Refresh();
    }
    public override void Refresh()
    {
        var p = Tracker.Pc; programs.Text = $"Blender is {(p.Blender ? "running" : "off")}. Claude Code is {(p.ClaudeCode ? "running" : "off")}. ffmpeg is {(p.Ffmpeg ? "running" : "off")}.";
        var now = DateTimeOffset.UtcNow; var scan = Tracker.Examples ? Core.Examples.Work : Tracker.Work; var sign = scan.Problem + string.Join("|", scan.Projects.Select(x => x + Say.Ago(x.Changed ?? now, now))); if (sign == last) return; last = sign; work.Children.Clear();
        if (scan.Problem != null) work.Children.Add(Words(scan.Problem + ".", 15, Theme.Muted)); else if (scan.Projects.Count == 0) work.Children.Add(Words("No project folders yet.", 15, Theme.Muted));
        foreach (var x in scan.Projects.Take(60))
        {
            var s = new StackPanel(); s.Children.Add(Words(x.Name, 16, null, FontWeights.Medium)); s.Children.Add(Words(x.Changed is { } c ? $"{x.NewestFile} changed {Say.Ago(c, now)}" : "Empty", 14, Theme.Muted));
            if (x.StatusFile != null) s.Children.Add(Words($"{x.StatusFile}: {x.StatusText}", 14)); work.Children.Add(Ruled(s));
        }
    }
    void PickFolder() { var d = new Microsoft.Win32.OpenFolderDialog { Title = "Pick the folder with the frames" }; if (d.ShowDialog(Win) != true) return; path = d.FolderName; folder.Text = path; folder.Foreground = Theme.Text; if (name.Text.Length == 0) name.Text = Path.GetFileName(path); }
    void Save()
    {
        if (path == null) { wrong.Text = "Pick a folder first."; return; }
        if (!int.TryParse(total.Text, out var n) || n < 1) { wrong.Text = "Type the total number of frames."; total.Focus(); return; }
        if (Tracker.Examples) Tracker.ShowExamples(false);
        Tracker.Real.AddFrames(name.Text.Trim().Length > 0 ? name.Text : Path.GetFileName(path), path, n, fresh.IsChecked == true, DateTimeOffset.UtcNow); Tracker.ScanFramesSoon(); Win.ClosePage();
    }
}

/// <summary>Picks the project folder and the optional GitHub repo. Used on first launch and in Settings.</summary>
public sealed class WhereBox : StackPanel
{
    readonly TextBox folder = new() { Width = 420, HorizontalAlignment = HorizontalAlignment.Left }, repo = new() { Width = 420, HorizontalAlignment = HorizontalAlignment.Left }; public readonly TextBlock Wrong; readonly Tracker tracker;
    public WhereBox(Tracker t, Func<string, double, Brush?, TextBlock> words, Func<string, Action, Button> press, bool askRepo)
    {
        tracker = t; var s = t.Real.Settings; folder.Text = s.WorkFolder; repo.Text = s.Owner.Length > 0 ? $"{s.Owner}/{s.Repo}" : ""; Wrong = words("", 14, Theme.Stuck);
        void Put(FrameworkElement e, double above, double below) { e.Margin = new(0, above, 0, below); Children.Add(e); }
        Put(words("Project folder", 14, Theme.Muted), 0, 4); Put(folder, 0, 8);
        Put(press("Pick folder", () => { var d = new Microsoft.Win32.OpenFolderDialog { Title = "Pick your project folder" }; if (d.ShowDialog(Window.GetWindow(this)) == true) folder.Text = d.FolderName; }), 0, 6);
        Put(words("Job files go in a folder named jobs inside it. This app never makes or changes anything there. The prompt in PROMPT-CHAT.txt makes the folder.", 13.5, Theme.Muted), 0, 14);
        if (askRepo) { Put(words("A GitHub repo of yours to read jobs from, optional", 14, Theme.Muted), 0, 4); Put(repo, 0, 6); Put(words("Leave it empty to use only this PC. Updates come by themselves and need no repo or key.", 13.5, Theme.Muted), 0, 8); }
        Children.Add(Wrong);
    }
    public void Fit(bool narrow) => folder.Width = repo.Width = narrow ? 270 : 420;
    public bool Save()
    {
        var s = tracker.Real.Settings; var place = folder.Text.Trim().TrimEnd('\\'); if (place.Length == 2) place += "\\"; (string Owner, string Repo)? r = null;
        if (repo.Text.Trim().Length > 0 && (r = GitHubReader.RepoName(repo.Text)) == null) { Wrong.Text = "Write the repo as your-name/repo-name."; return false; }
        if (!Path.IsPathFullyQualified(place)) { Wrong.Text = @"Use a full folder path, such as C:\ProjectTracker."; return false; }
        Wrong.Text = ""; s.WorkFolder = place; if (r is { } x) (s.Owner, s.Repo) = x; else { s.Owner = ""; s.Repo = ""; } tracker.Real.SaveSettings(); tracker.Again(); return true;
    }
}

/// <summary>The first screen on a new PC. Only the folder is needed.</summary>
public sealed class SetupPage : Page
{
    readonly WhereBox where; readonly PasswordBox key = new() { Width = 420, HorizontalAlignment = HorizontalAlignment.Left };
    public SetupPage(MainWindow w, Tracker t) : base(w, t, "Set up Project Tracker", false)
    {
        Add(Words("Pick the folder your projects are in. That's all the app needs. GitHub is only for chats that can't save to this PC.", 15, Theme.Muted), 0, 18);
        where = new(t, (a, b, c) => Words(a, b, c), (a, b) => Press(a, b), true); Add(where, 0, 6);
        Add(Words("GitHub key, only if you filled in a repo", 14, Theme.Muted), 0, 4); Add(key, 0, 8);
        Add(Side(Press("Paste", () => { try { if (System.Windows.Clipboard.ContainsText()) key.Password = System.Windows.Clipboard.GetText().Trim(); } catch (System.Runtime.InteropServices.ExternalException) { } }), Press("Open GitHub's key page", () => Shell.Browse(SettingsPage.KeyPage))), 0, 0);
        Add(Words("Use a fine-grained key for that one repo, with Contents set to Read-only. It is kept in Windows Credential Manager, never in a file. You can also do this later in Settings.", 13.5, Theme.Muted), 0, 18);
        Add(Press("Start", Start, true));
    }
    void Start()
    {
        var k = key.Password.Trim(); if (k.Length > 0 && GitHubReader.KeyProblem(k) is { } bad) { where.Wrong.Text = bad; return; }
        if (!where.Save()) return; if (k.Length > 0 && Tracker.Real.Settings.Owner.Length == 0) { where.Wrong.Text = "Fill in the GitHub repo that key is for, or leave both empty."; return; }
        if (k.Length > 0 && !Tracker.SaveKey(k)) { where.Wrong.Text = "Windows couldn't save the key."; return; } key.Clear(); Win.AfterSetup();
    }
    protected override void Refitted() { where?.Fit(Narrow); key.Width = Narrow ? 270 : 420; }
}

public sealed class SettingsPage : Page
{
    readonly PasswordBox key = new() { Width = 420, HorizontalAlignment = HorizontalAlignment.Left }; readonly TextBlock state = Words("", 15), wrong = Words("", 14, Theme.Stuck), quiet = Words("", 15), update = Words("", 15), heat = Words("", 15), use = Words("", 15), phone = Words("", 15); readonly TextBox page = new() { Width = 420, HorizontalAlignment = HorizontalAlignment.Left, MaxLength = 200 }; readonly Button phoneOn, phoneOff, phoneCopy; string? phoneNews; readonly Button updateNow, remove, heatOn, heatOff, hidden, examples; readonly Button save;
    public const string KeyPage = "https://github.com/settings/personal-access-tokens/new"; readonly WhereBox where;
    Settings S => Tracker.Real.Settings;
    public SettingsPage(MainWindow w, Tracker t) : base(w, t, "Settings")
    {
        Add(Words("Folder and repo", 19, null, FontWeights.Medium), 0, 8); where = new(t, (a, b, c) => Words(a, b, c), (a, b) => Press(a, b), true); Add(where, 0, 0); Add(Press("Save folder and repo", () => { where.Save(); Refresh(); }, true), 0, 0);
        Head("GitHub key"); Add(state, 0, 12);
        foreach (var (n, line) in new[] { "Open GitHub's key page with the button below and sign in.", "Name the key Project Tracker and pick how long it lasts.", "Under Repository access, choose Only select repositories and pick your jobs repo.", "Under Permissions, add Contents and set it to Read-only.", "Make the key, copy it and paste it here." }.Select((x, i) => (i + 1, x))) Add(Words($"{n}   {line}", 14.5, Theme.Muted), 0, 4);
        Add(Press("Open GitHub's key page", () => Shell.Browse(KeyPage)), 10, 14);
        Add(key, 0, 8); save = Press("Save key", Save, true); remove = Press("Remove key", () => { Tracker.RemoveKey(); Refresh(); }); Add(Side(Press("Paste", Paste), save, remove)); Add(wrong, 0, 2);
        Add(Words("The key is kept in Windows Credential Manager. It is never saved to a file.", 13.5, Theme.Muted), 0, 0);
        Head("Window");
        Add(Tick("Stay on top of other windows", null, S.StayOnTop, v => { S.StayOnTop = v; w.ApplySettings(); }), 0, 12);
        Add(Tick("Keep running in the tray", "Closing the window hides it there. Without this, closing quits the app.", S.Tray, v => { S.Tray = v; w.ApplySettings(); }), 0, 12);
        CheckBox? start = null; start = Tick("Start with Windows", null, S.StartWithWindows, v => { if (Shell.StartWithWindows(v)) S.StartWithWindows = v; else start!.IsChecked = S.StartWithWindows; w.ApplySettings(); }); Add(start, 0, 12);
        Add(Tick("Movement", "Also stops when Windows animation effects are off.", S.Movement, v => { S.Movement = v; w.ApplySettings(); }), 0, 12);
        Head("This PC");
        Add(Tick("Show work on this PC by itself", "Claude Code sessions, background renders, and project folders that keep changing. Reads only, and needs no GitHub.", S.WatchPc, v => { S.WatchPc = v; w.ApplySettings(); }), 0, 12);
        Head("Claude usage"); Add(use, 0, 8);
        Add(Words("Shows how much of your Claude 5-hour and weekly limits is used, at the top of the window. It counts everything on your account: the website, the apps and Claude Code. The numbers come from Claude Code, so they refresh when it replies. It costs no usage, and the app never signs in to Claude.", 13.5, Theme.Muted), 0, 6);
        Add(Words("To turn it on, copy the command and paste it into PowerShell once. Use the Windows account where you use Claude Code. It needs no administrator rights.", 13.5, Theme.Muted), 0, 10);
        Add(Press("Copy PowerShell command", () => { try { System.Windows.Clipboard.SetText(Usage.SetupCommand(S.WorkFolder)); useNews = "Copied. Paste it into PowerShell and press Enter."; } catch (System.Runtime.InteropServices.ExternalException) { useNews = "Windows couldn't copy it. Try again."; } Refresh(); }));
        Head("Phone widget"); Add(phone, 0, 8);
        Add(Words("Sends your running jobs to a private page of your own, so a widget on your phone can show them. It sends the project, job and step names and the times, and nothing else. This PC has to be on.", 13.5, Theme.Muted), 0, 6);
        Add(Words("You need a free Cloudflare page first. The steps are in the phone folder on this app's GitHub page. Anyone who has the widget link can see the list, so keep it to yourself.", 13.5, Theme.Muted), 0, 10);
        Add(Words("Page address, ending in workers.dev", 14, Theme.Muted), 0, 4); page.Text = S.PhonePage; Add(page, 0, 8);
        phoneOn = Press("Start sending", () => _ = Tracker.PhoneOn(page.Text)); phoneOff = Press("Stop and delete the list", () => _ = Tracker.PhoneOff());
        phoneCopy = Press("Copy widget link", () => { try { if (Tracker.PhoneLink is { } l) { System.Windows.Clipboard.SetText(l); phoneNews = "Copied."; } } catch (System.Runtime.InteropServices.ExternalException) { phoneNews = "Windows couldn't copy it. Try again."; } Refresh(); }); Add(Side(phoneOn, phoneCopy, phoneOff));
        Head("CPU temperature"); Add(heat, 0, 8);
        Add(Words("Turning it on adds a small background reader and the PawnIO driver, which comes from its maker. Windows asks for administrator approval once. Turning it off removes both.", 13.5, Theme.Muted), 0, 6);
        Add(Words("Leave it off if you play online games. Some anti-cheat blocks this driver: FACEIT won't start while it's installed. Others could treat it the same way.", 13.5, Theme.Need), 0, 10);
        heatOn = Press("Turn on", () => Heat(CpuReader.Install)); heatOff = Press("Turn off and remove", () => Heat(CpuReader.Remove)); Add(Side(heatOn, heatOff));
        Head("Telling you");
        Add(Tick("Windows notifications", "When a job finishes, needs you, gets stuck or goes quiet. Once each.", S.Notifications, v => { S.Notifications = v; w.ApplySettings(); }), 0, 12);
        Add(Tick("Sound", "One soft tone when a job needs you, another when one finishes.", S.Sound, v => { S.Sound = v; w.ApplySettings(); if (v) Tones.Play(Tones.NeedsYou()); }), 0, 14);
        var less = Press("−", () => Quiet(-15)); var more = Press("+", () => Quiet(15)); quiet.VerticalAlignment = VerticalAlignment.Center; Add(Side(less, more, quiet));
        Head("Updates"); Add(update, 0, 10); updateNow = Press("Update now", w.UpdateNow, true); Add(Side(Press("Check for updates", () => _ = Tracker.CheckUpdate()), updateNow));
        Add(Tick("Check once a day", "Nothing installs until you click Update now.", S.CheckUpdates, v => { S.CheckUpdates = v; w.ApplySettings(); }), 0, 12);
        Head("Jobs"); hidden = Press("", () => { Tracker.Engine.ShowHidden(); Tracker.Look(); }); examples = Press("", () => { Tracker.ShowExamples(!Tracker.Examples); Win.ClosePage(); }); Add(Side(hidden, examples)); Refresh();
    }
    string? useNews; string? heatNews; bool heatBusy;
    async void Heat(string what)
    {
        heatBusy = true; heatNews = null; Refresh(); heatNews = await CpuReader.Ask(what); heatBusy = false; Refresh();
    }
    void Quiet(int by) { S.QuietMinutes = Math.Clamp(S.QuietMinutes + by, 15, 720); Tracker.Real.SaveSettings(); Tracker.Look(); }
    public override void Refresh()
    {
        var l = Tracker.Link; var where = $"{S.Owner}/{S.Repo}";
        (state.Text, state.Foreground) = l.Link switch
        {
            Core.Link.NoKey => ("No key saved. The app works without one, showing only this PC.", Theme.Muted), Core.Link.Checking => ("Checking your key.", Theme.Muted),
            Core.Link.Ok => ($"Connected to {where}." + (l.KeyEnds is { } e ? $" The key works until {Say.Local(e):MMMM d, yyyy}." : ""), Theme.Done),
            Core.Link.NoJobs => ($"Your key works, but {l.Message}.", Theme.Need), Core.Link.WrongKey or Core.Link.NoAccess => (l.Message + ".", Theme.Stuck), _ => (l.Message + ". Your key is still saved.", Theme.Muted),
        };
        var at = DateTimeOffset.UtcNow; string Limit(UsageWindow? x) { if (x == null) return "no number yet"; var (p, a) = Usage.Say(x, at); return (p + " " + a).Trim(); }
        use.Text = useNews ?? (Tracker.Usage is { } u ? $"5-hour: {Limit(u.FiveHour)}. Weekly: {Limit(u.Weekly)}. {(u.Age(at) is { Length: > 0 } old ? char.ToUpper(old[0]) + old[1..] + "." : "")}".Trim() : "Not set up.");
        var sends = S.Phone; phoneOn.Visibility = sends ? Visibility.Collapsed : Visibility.Visible; phoneOff.Visibility = phoneCopy.Visibility = sends ? Visibility.Visible : Visibility.Collapsed; page.IsEnabled = !sends;
        phone.Text = (Tracker.PhoneText.Length > 0 ? Tracker.PhoneText + "." : !sends ? "Off." : Tracker.PhoneSent is { } went ? $"On. Last sent {Say.Ago(went, at)}." : "On. Waiting for the first send.") + (sends && phoneNews != null ? " " + phoneNews : "");
        var on = CpuReader.Installed; heatOn.Visibility = on || heatBusy ? Visibility.Collapsed : Visibility.Visible; heatOff.Visibility = on && !heatBusy ? Visibility.Visible : Visibility.Collapsed;
        heat.Text = heatBusy ? "Working. Windows may ask for approval." : heatNews ?? (!on ? "Off." : CpuShare.Read() is not { } now ? "On, waiting for the first reading." : double.IsNaN(now) ? "On, but this processor doesn't give a temperature." : $"On. {Math.Round(now)} °C now.");
        remove.Visibility = Tracker.HasKey ? Visibility.Visible : Visibility.Collapsed; save.Content = Tracker.HasKey ? "Replace key" : "Save key";
        update.Text = $"You have version {Tracker.Mine.ToString(3)}." + (Tracker.UpdateText.Length > 0 ? " " + Tracker.UpdateText : ""); updateNow.Visibility = Tracker.Update != null && !Tracker.Updating ? Visibility.Visible : Visibility.Collapsed;
        quiet.Text = $"Show No update after {Say.Span(S.QuietMinutes)}"; var n = Tracker.Now.Hidden; hidden.Content = n == 0 ? "No hidden jobs" : $"Show hidden jobs ({n})"; hidden.IsEnabled = n > 0; examples.Content = Tracker.Examples ? "Show my jobs" : "Show example jobs";
    }
    protected override void Refitted() { key.Width = Narrow ? 270 : 420; where.Fit(Narrow); page.Width = Narrow ? 270 : 420; }
    void Paste() { try { if (System.Windows.Clipboard.ContainsText()) { key.Password = System.Windows.Clipboard.GetText().Trim(); wrong.Text = ""; } else wrong.Text = "There is nothing to paste. Copy the key on GitHub first."; } catch (System.Runtime.InteropServices.ExternalException) { wrong.Text = "Windows is busy with the clipboard. Try again."; } }
    void Save()
    {
        if (GitHubReader.KeyProblem(key.Password) is { } problem) { wrong.Text = problem; return; }
        if (S.Owner.Length == 0) { wrong.Text = "Fill in and save your GitHub repo above first."; return; }
        if (!Tracker.SaveKey(key.Password)) { wrong.Text = "Windows couldn't save the key."; return; }
        key.Clear(); wrong.Text = ""; Refresh();
    }
}
