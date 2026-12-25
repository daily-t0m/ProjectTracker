using System.Windows;
using ProjectTracker.Core;

namespace ProjectTracker.Ui;

public partial class App : System.Windows.Application
{
    Mutex? only; EventWaitHandle? knock; Tracker? tracker; Tray? tray; MainWindow? window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Games and renders always go first.
        using (var me = System.Diagnostics.Process.GetCurrentProcess()) me.PriorityClass = System.Diagnostics.ProcessPriorityClass.BelowNormal;
        if (e.Args.Contains("--selftest")) { SelfTest(); return; }
        only = new Mutex(true, @"Local\ProjectTracker.OneCopy", out var first);
        knock = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\ProjectTracker.Open");
        if (!first) { knock.Set(); Shutdown(); return; }
        ThreadPool.RegisterWaitForSingleObject(knock, (_, _) => Dispatcher.BeginInvoke(() => window?.Bring(null)), null, -1, false);
        DispatcherUnhandledException += (_, x) => { x.Handled = true; System.Diagnostics.Debug.WriteLine(x.Exception); };

        var store = new Store(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProjectTracker"));
        tracker = new Tracker(store, Dispatcher, key: KeyVault.Load());
        var set = tracker.Real.Settings; if (set.StartWithWindows) Shell.StartWithWindows(true);
        tray = new Tray(); tray.Update(tracker.Now); tray.Shown = set.Tray;
        window = new MainWindow(tracker, tray); MainWindow = window;
        tray.Open += key => window.Bring(key); tray.Quit += Leave; window.Leave += Leave;
        tracker.Changed += () => tray.Update(tracker.Now); tracker.News += Tell;
        if (e.Args.Contains("--tray") && set.Tray) window.PrepareHidden(); else window.Show();
        tracker.Start();
    }

    /// <summary>The installer runs this to be sure a new version can open. Nothing is shown or saved.</summary>
    void SelfTest()
    {
        var late = new Thread(() => { Thread.Sleep(45_000); Environment.Exit(4); }) { IsBackground = true }; late.Start();
        try
        {
            var t = new Tracker(null, Dispatcher, key: "none"); t.ShowExamples(true); var w = new MainWindow(t, null);
            var root = (FrameworkElement)w.Content; root.Measure(new(1200, 800)); root.Arrange(new(0, 0, 1200, 800)); root.UpdateLayout(); Environment.Exit(t.Now.Jobs.Count > 5 ? 0 : 3);
        }
        catch (Exception) { Environment.Exit(3); }
    }

    void Tell(IReadOnlyList<Notice> news)
    {
        var set = tracker!.Real.Settings;
        if (set.Notifications)
            if (news.Count <= 3) foreach (var n in news) tray!.Say(n.Title, n.Text, n.Key);
            else tray!.Say($"{news.Count} jobs changed", string.Join(", ", news.Take(5).Select(n => n.Title)), news[0].Key);
        if (set.Sound) if (news.Any(n => n.Status is JobStatus.NeedsYou or JobStatus.Stuck)) Tones.Play(Tones.NeedsYou()); else if (news.Any(n => n.Status == JobStatus.Done)) Tones.Play(Tones.Finished());
    }

    void Leave() { window?.SavePlace(); tracker?.Dispose(); tray?.Dispose(); Shutdown(); }
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e) { window?.SavePlace(); tray?.Dispose(); base.OnSessionEnding(e); }
}
