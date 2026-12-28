using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ProjectTracker.Core;
using Button = System.Windows.Controls.Button;

namespace ProjectTracker.Ui;

public partial class MainWindow : Window
{
    enum Fit { Wide, Mid, Strip }
    readonly Tracker tracker; readonly Tray? tray; readonly ObservableCollection<JobVm> rows = [];
    readonly DispatcherTimer motion; readonly Stopwatch watch = new();
    Fit fit = Fit.Wide; bool detailOpen, leaving, ready; string? picked; JobStatus? only; Page? page; Action? bannerDoes;
    public event Action? Leave;

    public MainWindow(Tracker tracker, Tray? tray)
    {
        this.tracker = tracker; this.tray = tray;
        InitializeComponent();
        List.ItemsSource = rows; BigRing.SizeChanged += (_, _) => SizeWords();
        motion = new DispatcherTimer(DispatcherPriority.Background); motion.Tick += (_, _) => { var s = watch.Elapsed.TotalSeconds; watch.Restart(); BigRing.Step(Math.Min(s, .4)); Pace(); };
        SourceInitialized += (_, _) => Shell.Dress(new WindowInteropHelper(this).Handle);
        SizeChanged += (_, _) => Refit(); Activated += (_, _) => SetMotion(); Deactivated += (_, _) => SetMotion(); StateChanged += (_, _) => SetMotion(); IsVisibleChanged += (_, _) => { SetMotion(); if (IsVisible) { tracker.Look(); tracker.CheckNow(); } };
        SystemParameters.StaticPropertyChanged += (_, e) => { if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation)) SetMotion(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && (page != null || detailOpen)) { ClosePage(); e.Handled = true; } };
        var set = tracker.Real.Settings; Topmost = set.StayOnTop; Place(set);
        tracker.Changed += Render; ready = true;
        if (!set.SetUp && !tracker.Examples) Go(new SetupPage(this, tracker));
        Render();
    }

    // Size and place
    void Place(Settings s)
    {
        Width = Math.Max(MinWidth, Math.Min(s.Width, SystemParameters.VirtualScreenWidth)); Height = Math.Max(MinHeight, Math.Min(s.Height, SystemParameters.VirtualScreenHeight));
        if (s.Left is not { } x || s.Top is not { } y) { var desk = SystemParameters.WorkArea; Width = Math.Max(MinWidth, Math.Min(Width, desk.Width - 40)); Height = Math.Max(MinHeight, Math.Min(Height, desk.Height - 40)); WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
        double l = SystemParameters.VirtualScreenLeft, t = SystemParameters.VirtualScreenTop, r = l + SystemParameters.VirtualScreenWidth, b = t + SystemParameters.VirtualScreenHeight;
        if (x + Width < l + 80 || x > r - 80 || y < t - 10 || y > b - 60) { WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
        WindowStartupLocation = WindowStartupLocation.Manual; Left = x; Top = y; if (s.Maximized) WindowState = WindowState.Maximized;
    }
    public void SavePlace()
    {
        if (!IsLoaded || RestoreBounds.IsEmpty) return;
        var s = tracker.Real.Settings; var b = RestoreBounds; s.Left = b.Left; s.Top = b.Top; s.Width = b.Width; s.Height = b.Height; s.Maximized = WindowState == WindowState.Maximized; tracker.Real.SaveSettings();
    }
    internal void AfterSetup() { tracker.Real.Settings.SetUp = true; tracker.Real.SaveSettings(); ClosePage(); }
    public void PrepareHidden() { tracker.Watched = false; }
    public void Bring(string? key)
    {
        Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate(); if (!Topmost) { Topmost = true; Topmost = false; }
        if (key != null && tracker.Now.Jobs.Any(j => j.Key == key)) { page = null; only = null; Pick(key, true); }
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (leaving) return;
        SavePlace(); var s = tracker.Real.Settings;
        if (!s.Tray || tray == null) { leaving = true; Dispatcher.BeginInvoke(() => Leave?.Invoke()); return; }
        e.Cancel = true; Hide();
        if (!s.SaidTray) { s.SaidTray = true; tracker.Real.SaveSettings(); tray.Say("Still running", "Project Tracker keeps watching from the tray. Right-click its icon to quit.", null); }
    }

    // Movement: slow when another window is in use, stopped when nobody can see it.
    void SetMotion()
    {
        var seen = IsVisible && WindowState != WindowState.Minimized; tracker.Watched = seen;
        var on = seen && tracker.Real.Settings.Movement && SystemParameters.ClientAreaAnimation && Detail.Visibility == Visibility.Visible && page == null;
        BigRing.Moves = on; if (!on) { if (motion.IsEnabled) { motion.Stop(); BigRing.Still(); } return; }
        Pace(); if (!motion.IsEnabled) { watch.Restart(); motion.Start(); }
    }

    /// <summary>Smooth while something is filling, then a few frames a second for the slow pulse.</summary>
    void Pace() { var t = TimeSpan.FromMilliseconds(!BigRing.Settled ? IsActive ? 33 : 120 : IsActive ? 110 : 400); if (motion.Interval != t) motion.Interval = t; }

    void Refit()
    {
        var w = ActualWidth > 0 ? ActualWidth : Width; var now = w < 700 ? Fit.Strip : w < 1180 ? Fit.Mid : Fit.Wide;
        var changed = now != fit; fit = now; if (changed) { if (fit == Fit.Wide) detailOpen = false; page?.Fit(w); }
        Render();
    }

    // Drawing the screen
    internal void Render()
    {
        if (!ready) return;
        var now = DateTimeOffset.UtcNow; var snap = tracker.Now;
        var shown = snap.Jobs.Where(j => only == null || j.Status == only).ToList();
        if (only != null && shown.Count == 0) { only = null; shown = snap.Jobs.ToList(); }
        if (picked != null && snap.Jobs.All(j => j.Key != picked)) { picked = null; detailOpen = false; }
        var focus = snap.Jobs.FirstOrDefault(j => j.Key == picked) ?? snap.Jobs.FirstOrDefault(j => j.Status == JobStatus.NeedsYou) ?? snap.Next ?? snap.Jobs.FirstOrDefault();

        List.ItemTemplate = (DataTemplate)FindResource(fit switch { Fit.Wide => "WideRow", Fit.Mid => "MidRow", _ => "StripRow" });
        var height = fit == Fit.Mid ? 78 : shown.Count > 10 ? 66 : 86;
        for (var i = 0; i < shown.Count; i++)
        {
            var at = -1; for (var k = i; k < rows.Count; k++) if (rows[k].Row.Key == shown[i].Key) { at = k; break; }
            if (at < 0) rows.Insert(i, new JobVm(shown[i])); else { if (at != i) rows.Move(at, i); rows[i].Row = shown[i]; }
            rows[i].Height = height; rows[i].Picked = fit == Fit.Wide && focus?.Key == shown[i].Key;
        }
        while (rows.Count > shown.Count) rows.RemoveAt(rows.Count - 1);

        var wide = fit == Fit.Wide; var overlay = !wide && detailOpen && focus != null;
        HeadBar.Visibility = fit == Fit.Strip ? Visibility.Collapsed : Visibility.Visible; Clock.Visibility = TopButtons.Visibility = wide ? Visibility.Visible : Visibility.Collapsed; MidMenu.Visibility = fit == Fit.Mid ? Visibility.Visible : Visibility.Collapsed;
        Clock.Text = Say.Clock(now);
        Detail.Visibility = focus != null && (wide || overlay) ? Visibility.Visible : Visibility.Collapsed; RingBox.MaxWidth = wide ? Math.Clamp(ActualHeight * .36, 230, 372) : 372; LeftColumn.Width = wide && focus != null ? new GridLength(452) : overlay ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Grid.SetColumnSpan(Detail, overlay ? 2 : 1); Detail.BorderThickness = new Thickness(0, 0, overlay ? 0 : 1, 0); BackButton.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
        List.Visibility = overlay ? Visibility.Collapsed : Visibility.Visible;
        if (focus != null && Detail.Visibility == Visibility.Visible) Fill(focus);
        Empty.Visibility = snap.Jobs.Count == 0 && page == null ? Visibility.Visible : Visibility.Collapsed;
        Empty.Text = tracker.HasKey && !tracker.Examples && tracker.Link.Link is not (Core.Link.Ok or Core.Link.Checking) ? tracker.Real.Cache.LastGood == null ? "No jobs have been read yet." : "No jobs were running at the last check." : tracker.HasKey || tracker.Examples ? "Nothing is running. Claude Code, renders and changing project folders on this PC show up by themselves. Chats in the Claude app show up when they report." : "Nothing is running. Claude Code, renders and changing project folders on this PC show up by themselves. Chats in the Claude app show up when they report.";

        DrawCounts(snap); DrawUsage(now); DrawBanner(now, snap); DrawFoot(now);
        PageBox.Visibility = page != null ? Visibility.Visible : Visibility.Collapsed; page?.Refresh(); SetMotion();
    }

    void Fill(JobRow r)
    {
        var color = Theme.For(r.Status); var vm = new JobVm(r);
        DProject.Text = r.Project; DName.Text = r.Name; DChat.Text = Core.Say.ChatLine(r.Chat, r.Project, r.Name, r.Source == JobSource.GitHub); DChat.Visibility = DChat.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        BigRing.Row = r; DTag.Background = vm.TagBack; DTag.BorderBrush = vm.TagEdge; DTag.BorderThickness = new(1); DWord.Text = r.Word; DWord.Foreground = vm.TagText;
        DLeft.Text = r.Left; SizeWords(); DHint.Text = r.LeftHint;
        Two(KeyOuter, "Outer ring: ", r.Source == JobSource.Frames ? r.Step.ToLowerInvariant() : r.Steps.Count == 0 ? "no steps to show" : r.Status == JobStatus.Done ? "all steps" : "step " + r.Count.Replace("/", " of "));
        Two(KeyInner, "Inner ring: ", r.Used is { } u ? r.Status == JobStatus.Done ? "finished" : $"{Math.Round(u * 100)}% of time used" : "no estimate");
        var note = r.Late.Length > 0 && !r.Note.Contains(r.Late) ? r.Note.Length > 0 ? $"{r.Late}. {r.Note}" : r.Late : r.Note; DNote.Text = note; NoteBox.BorderBrush = color; NoteBox.Visibility = note.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        DSteps.Items.Clear();
        foreach (var s in r.Steps)
        {
            var g = new Grid { Margin = new(0, 5, 0, 4) }; g.ColumnDefinitions.Add(new() { Width = new(26) }); g.ColumnDefinitions.Add(new()); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            var ink = s.Mark == StepMark.Current ? color : s.Mark == StepMark.Finished ? Theme.Text : Theme.Muted;
            void Put(string t, int col, System.Windows.Media.Brush b) { var x = new TextBlock { Text = t, FontSize = 14.5, Foreground = b, TextWrapping = col == 1 ? TextWrapping.Wrap : TextWrapping.NoWrap, Margin = new(col == 2 ? 12 : 0, 0, 0, 0) }; Grid.SetColumn(x, col); g.Children.Add(x); }
            Put(s.Number.ToString(), 0, s.Mark == StepMark.Next ? Theme.Muted : color); Put(s.Name, 1, ink); Put(s.Took, 2, s.Mark == StepMark.Current ? color : Theme.Muted);
            DSteps.Items.Add(new Border { BorderBrush = Theme.Line, BorderThickness = new(0, 0, 0, 1), Child = g });
        }
        Facts.Children.Clear(); Facts.RowDefinitions.Clear(); if (Facts.ColumnDefinitions.Count == 0) { Facts.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); Facts.ColumnDefinitions.Add(new()); }
        void Fact(string a, string b) { if (b.Length == 0) return; var n = Facts.RowDefinitions.Count; Facts.RowDefinitions.Add(new() { Height = GridLength.Auto }); var x = new TextBlock { Text = a, FontSize = 14, Foreground = Theme.Muted, Margin = new(0, 0, 20, 5) }; var y = new TextBlock { Text = b, FontSize = 14, TextWrapping = TextWrapping.Wrap }; Grid.SetRow(x, n); Grid.SetRow(y, n); Grid.SetColumn(y, 1); Facts.Children.Add(x); Facts.Children.Add(y); }
        Fact(r.Status == JobStatus.Done ? "Took" : "Running for", r.Running); Fact("First estimate", r.FirstEstimate); Fact(r.Source == JobSource.Frames ? "Last frame" : "Last update", r.LastUpdate);
        QuietRow.Visibility = r.Source == JobSource.ByHand || r.Status == JobStatus.Done ? Visibility.Collapsed : Visibility.Visible; QuietText.Text = Say.Span(r.QuietMinutes); QuietLess.IsEnabled = r.QuietMinutes > 15; QuietMore.IsEnabled = r.QuietMinutes < 720;
        OpenButton.Visibility = r.Link != null || r.Folder != null ? Visibility.Visible : Visibility.Collapsed; OpenButton.Content = r.Folder != null ? "Open folder" : r.Link?.Contains("/tree/") == true ? "Open branch" : "Open repo";
        var done = tracker.Now.Of(r.Project); var before = done.Count; PastButton.Visibility = done.Any(p => p.Key != r.Key) ? Visibility.Visible : Visibility.Collapsed; PastButton.Content = $"History ({before})"; PastButton.ToolTip = $"Everything {r.Project} has finished"; PastButton.Margin = new(FinishButton.Visibility == Visibility.Visible && r.Status != JobStatus.Done ? 8 : 0, 0, 0, 8);
        HideButton.Content = r.Status == JobStatus.Done ? "Move to history" : "Hide";
        FinishButton.Visibility = r.Status == JobStatus.Done || r.Source == JobSource.Pc && !r.Key.StartsWith("file:") ? Visibility.Collapsed : Visibility.Visible;
    }
    void SizeWords() { var k = Math.Clamp((BigRing.ActualWidth > 0 ? BigRing.ActualWidth : 372) / 372, .5, 1); var n = DLeft.Text.Length; DLeft.FontSize = (n > 14 ? 31 : n > 9 ? 38 : 54) * k; DHint.FontSize = Math.Max(12.5, 15 * k); DWord.FontSize = Math.Max(13, 16 * k); }
    static void Two(TextBlock t, string soft, string strong) { t.Inlines.Clear(); t.Inlines.Add(new Run(soft) { Foreground = Theme.Muted }); t.Inlines.Add(new Run(strong) { FontWeight = FontWeights.Medium }); }

    void DrawUsage(DateTimeOffset now)
    {
        var u = tracker.Examples ? null : tracker.Usage; UsageLine.Visibility = u == null ? Visibility.Collapsed : Visibility.Visible; UsageLine.Inlines.Clear(); if (u == null) return; UsageLine.Margin = new(Clock.Visibility == Visibility.Visible ? 10 : 0, Counts.Children.Count > 0 ? 5 : 0, 0, 0);
        void Put(string name, UsageWindow? w)
        {
            if (w == null) return; if (UsageLine.Inlines.Count > 0) UsageLine.Inlines.Add(new Run("      ")); var (percent, after) = Usage.Say(w, now); UsageLine.Inlines.Add(new Run(name + " "));
            if (percent.Length > 0) UsageLine.Inlines.Add(new Run(percent + " ") { Foreground = w.Used >= 95 ? Theme.Stuck : w.Used >= 80 ? Theme.Need : Theme.Text, FontWeight = FontWeights.Medium }); UsageLine.Inlines.Add(new Run(after));
        }
        Put("Claude 5-hour", u.FiveHour); Put(u.FiveHour == null ? "Claude weekly" : "Weekly", u.Weekly); if (u.Age(now) is { Length: > 0 } age) UsageLine.Inlines.Add(new Run("      " + age));
        UsageLine.ToolTip = "From Claude Code. It refreshes whenever Claude Code gets a reply.";
    }
    void DrawCounts(Snapshot snap)
    {
        Counts.Children.Clear();
        foreach (var s in new[] { JobStatus.NeedsYou, JobStatus.Stuck, JobStatus.Quiet, JobStatus.Working, JobStatus.Held, JobStatus.Done })
        {
            var n = snap.Count(s); if (n == 0 && (fit == Fit.Mid || s == JobStatus.Held)) continue;
            var t = new TextBlock { FontSize = 15.5 }; t.Inlines.Add(new Run(n.ToString()) { FontSize = 21, FontWeight = FontWeights.Medium, Foreground = n == 0 ? Theme.Muted : Theme.For(s) }); t.Inlines.Add(new Run("  " + Engine.Word(s)) { Foreground = n == 0 ? Theme.Muted : Theme.Text });
            var b = new Button { Style = (Style)FindResource("Bare"), Content = t, IsEnabled = n > 0, BorderBrush = only == s ? Theme.For(s) : Theme.Clear, ToolTip = n == 0 ? null : only == s ? "Show all jobs" : "Show only these", Tag = s };
            b.Click += (_, _) => { only = only == s ? null : s; page = null; Render(); }; Counts.Children.Add(b);
        }
    }

    void DrawBanner(DateTimeOffset now, Snapshot snap)
    {
        var l = tracker.Link; var last = tracker.Real.Cache.LastGood is { } g ? $"Showing what was known at {Say.When(g, now)} ({Say.Ago(g, now)})" : "Nothing has been read yet";
        var days = l.KeyEnds is { } e ? (e - now).TotalDays : 999;
        (string Text, System.Windows.Media.Brush Color, string Button, Action Does)? b =
            tracker.Examples ? ("Example jobs. None of these are real.", Theme.Work, "Show my jobs", () => tracker.ShowExamples(false))
            : l.Link is Core.Link.WrongKey or Core.Link.NoAccess ? ($"{l.Message}. {last}.", Theme.Stuck, "Open settings", OpenSettings)
            : l.Link is Core.Link.Offline or Core.Link.Busy or Core.Link.Trouble ? ($"{l.Message}. {last}.", Theme.Quiet, "Try now", () => tracker.CheckNow())
            : l.Link == Core.Link.NoJobs ? ($"{l.Message}.", Theme.Quiet, "Try now", () => tracker.CheckNow())
            : days < 14 ? (days <= 0 ? "Your GitHub key has ended. Make a new one." : $"Your GitHub key stops working {(days < 1 ? "within a day" : $"in {Math.Ceiling(days):0} days")}. Make a new one before then.", Theme.Need, "Open settings", OpenSettings)
            : tracker.Updating ? ($"{tracker.UpdateText}. The app closes and reopens by itself.", Theme.Work, "", () => { })
            : tracker.Update is { } up ? ($"Version {up.Version} is ready. {up.Notes}".Trim(), Theme.Work, "Update now", UpdateNow)
            : snap.Broken.Count > 0 ? (snap.Broken.Count == 1 ? $"One job file can't be read. {snap.Broken[0]}." : $"{snap.Broken.Count} job files can't be read. {string.Join(". ", snap.Broken.Take(2))}.", Theme.Quiet, "Try now", () => tracker.CheckNow())
            : null;
        Banner.Visibility = b == null || page is SetupPage ? Visibility.Collapsed : Visibility.Visible; if (b is not { } x) return;
        BannerText.Text = x.Text; BannerMark.Fill = x.Color; BannerButton.Content = x.Button; BannerButton.Visibility = x.Button.Length > 0 ? Visibility.Visible : Visibility.Collapsed; bannerDoes = x.Does;
    }
    internal async void UpdateNow() { if (await tracker.InstallUpdate()) { leaving = true; Leave?.Invoke(); } }
    void OpenSettings() => Go(new SettingsPage(this, tracker));

    void DrawFoot(DateTimeOffset now)
    {
        var good = tracker.Real.Cache.LastGood; var git = tracker.Examples ? "Example jobs" : !tracker.HasKey ? "GitHub off" : tracker.Link.Link == Core.Link.Checking ? "Checking GitHub" : good == null ? "GitHub not read yet" : $"GitHub checked {Say.Ago(good.Value, now)}";
        var pc = !tracker.Real.Settings.WatchPc ? "PC folder off" : tracker.PcChecked is { } c ? $"PC folder checked {Say.Ago(c, now)}" : "PC folder not read yet";
        var strip = fit == Fit.Strip; StripMenu.Visibility = strip ? Visibility.Visible : Visibility.Collapsed; FootRight.Visibility = strip ? Visibility.Collapsed : Visibility.Visible; Foot.Padding = strip ? new(16, 6, 8, 5) : new(24, 9, 24, 8);
        FootLeft.Inlines.Clear(); FootLeft.TextWrapping = strip ? TextWrapping.Wrap : TextWrapping.NoWrap; FootRight.Text = tracker.Examples ? git : $"{git}       {pc}"; var p = tracker.Pc; var gap = strip ? "   " : "       ";
        void Add(string a, string b) { if (FootLeft.Inlines.Count > 0) FootLeft.Inlines.Add(new Run(gap)); FootLeft.Inlines.Add(new Run(a + "\u00A0")); FootLeft.Inlines.Add(new Run(b.Replace(' ', '\u00A0')) { Foreground = b == "none" ? Theme.Muted : Theme.Text, FontWeight = FontWeights.Medium }); }
        Add("CPU", p.Cpu is { } a1 ? a1 + "%" : "none"); Add("GPU", p.Gpu is { } a2 ? a2 + "%" : "none"); Add("CPU temp", p.CpuTemp is { } a3 ? a3 + " °C" : "off"); Add("GPU temp", p.GpuTemp is { } a4 ? a4 + " °C" : "none");
        FootLeft.ToolTip = p.CpuTemp == null ? "You can turn on the CPU temperature in Settings." : null;
        if (strip) { FootLeft.Inlines.Add(new LineBreak()); FootLeft.Inlines.Add(new Run(git)); if (!tracker.Examples) { FootLeft.Inlines.Add(new LineBreak()); FootLeft.Inlines.Add(new Run(pc)); } }
    }

    // Clicks
    internal void Pick(string key, bool open) { picked = key; if (open && fit != Fit.Wide) { detailOpen = true; DetailScroll.ScrollToTop(); } PageScroll.Content = null; page = null; Render(); }
    void RowClicked(object sender, MouseButtonEventArgs e) { if (((FrameworkElement)sender).DataContext is JobVm v) Pick(v.Row.Key, true); }
    internal void Go(Page p) { page = p; PageScroll.Content = p; PageScroll.ScrollToTop(); p.Fit(ActualWidth > 0 ? ActualWidth : Width); Render(); }
    internal void ClosePage() { page = null; PageScroll.Content = null; detailOpen = false; Render(); }
    string? FocusKey => BigRing.Row?.Key;
    void BackClicked(object s, RoutedEventArgs e) => ClosePage();
    void AddClicked(object s, RoutedEventArgs e) => Go(new AddPage(this, tracker));
    void HistoryClicked(object s, RoutedEventArgs e) => Go(new HistoryPage(this, tracker));
    void PastClicked(object s, RoutedEventArgs e) { if (BigRing.Row is { } r) Go(new HistoryPage(this, tracker, r.Project)); }
    void PcClicked(object s, RoutedEventArgs e) => Go(new PcPage(this, tracker));
    void SettingsClicked(object s, RoutedEventArgs e) => OpenSettings();
    void BannerClicked(object s, RoutedEventArgs e) => bannerDoes?.Invoke();
    void MenuClicked(object s, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = (UIElement)s }; void Item(string t, Action a) { var i = new MenuItem { Header = t }; i.Click += (_, _) => a(); m.Items.Add(i); }
        Item("Add job", () => Go(new AddPage(this, tracker))); Item("History", () => Go(new HistoryPage(this, tracker))); Item("PC jobs", () => Go(new PcPage(this, tracker))); Item("Settings", OpenSettings); m.IsOpen = true;
    }
    void OpenClicked(object s, RoutedEventArgs e) { if (BigRing.Row is not { } r) return; if (r.Folder != null) Shell.Folder(r.Folder); else Shell.Browse(r.Link); }
    void HideClicked(object s, RoutedEventArgs e) { if (FocusKey is { } k) { if (BigRing.Row?.Status == JobStatus.Done) tracker.Engine.Archive(k, DateTimeOffset.UtcNow); else tracker.Engine.Hide(k); detailOpen = false; tracker.Look(); } }
    void FinishClicked(object s, RoutedEventArgs e) { if (FocusKey is { } k) { tracker.Engine.MarkFinished(k, DateTimeOffset.UtcNow); tracker.Look(); } }
    void QuietLessClicked(object s, RoutedEventArgs e) { if (FocusKey is { } k) { tracker.Engine.ChangeQuiet(k, -15); tracker.Look(); } }
    void QuietMoreClicked(object s, RoutedEventArgs e) { if (FocusKey is { } k) { tracker.Engine.ChangeQuiet(k, 15); tracker.Look(); } }

    internal void ApplySettings() { var s = tracker.Real.Settings; Topmost = s.StayOnTop; if (tray != null) tray.Shown = s.Tray; tracker.Real.SaveSettings(); SetMotion(); }
}
