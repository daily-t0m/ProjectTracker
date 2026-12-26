using System.Windows.Threading;
using ProjectTracker.Core;

namespace ProjectTracker.Ui;

/// <summary>Runs the background reading and tells the window when something is new.</summary>
public sealed class Tracker : IDisposable
{
    public Engine Real { get; }
    Engine? example;
    public Engine Engine => example ?? Real;
    public bool Examples => example != null;
    public Snapshot Now { get; private set; } = new([], [], [], 0, []);
    public LinkState Link { get; private set; } = new(Core.Link.Checking, "");
    public WorkScan Work { get; private set; } = new([], null);
    public PcState Pc { get; private set; } = new(false, false, false, null, null, null);
    public static Version Mine { get; } = typeof(Tracker).Assembly.GetName().Version ?? new(1, 0, 0);
    public UpdateInfo? Update { get; private set; }
    public string UpdateText { get; private set; } = "";
    public bool Updating { get; private set; }
    /// <summary>When the PC folder was last read.</summary>
    public DateTimeOffset? PcChecked { get; internal set; }
    public bool HasKey => key != null;
    /// <summary>Set by the window. Readings nobody can see are skipped.</summary>
    public bool Watched { get; set; } = true;

    public event Action? Changed;
    public event Action<IReadOnlyList<Notice>>? News;

    readonly Dispatcher ui; readonly CancellationTokenSource stop = new(); readonly GitHubReader github; readonly Updater updater; readonly Store? store; readonly SemaphoreSlim hurry = new(0, 1);
    string? key; DispatcherTimer? clock;

    public Tracker(Store? store, Dispatcher ui, HttpMessageHandler? http = null, string? key = null, HttpMessageHandler? phoneHttp = null)
    {
        Real = new Engine(store); this.ui = ui; this.key = key; github = new GitHubReader(() => this.key, http); updater = new Updater(); phone = new Phone(phoneHttp); if (store?.Used == true) Real.Settings.SetUp = true; this.store = store;
        if (key == null) Link = new(Core.Link.NoKey, "GitHub isn't set up");
        Look();
    }

    public void Start()
    {
        _ = Task.Run(PollLoop); _ = Task.Run(FrameLoop); _ = Task.Run(WorkLoop); _ = Task.Run(PcLoop); _ = Task.Run(UpdateLoop); _ = Task.Run(StatsLoop); _ = Task.Run(PhoneLoop);
        clock = new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background, (_, _) => Look(), ui); clock.Start();
    }

    public bool SaveKey(string k)
    {
        if (!KeyVault.Save(k)) return false;
        key = k.Trim(); Real.Cache.ETag = ""; Link = new(Core.Link.Checking, ""); Look(); CheckNow(); return true;
    }
    public void RemoveKey() { KeyVault.Remove(); key = null; Link = new(Core.Link.NoKey, "GitHub isn't set up"); Look(); }
    public void Again() { Real.Cache.ETag = ""; if (key != null) { Link = new(Core.Link.Checking, ""); CheckNow(); } Look(); }
    public void CheckNow() { if (hurry.CurrentCount == 0) try { hurry.Release(); } catch (SemaphoreFullException) { } }
    public void ShowExamples(bool on) { example = on ? Core.Examples.Make(DateTimeOffset.UtcNow) : null; Look(); }

    /// <summary>Works out the screen again from what is known. Runs on the window's thread.</summary>
    public void Look()
    {
        if (!ui.CheckAccess()) { ui.BeginInvoke(Look); return; }
        var t = DateTimeOffset.UtcNow; Now = Engine.Read(t);
        // Nobody is listening until the tray is ready, and a notice must not get lost.
        if (News == null) { Changed?.Invoke(); return; }
        // Real jobs still send their notices while examples are on screen.
        var news = Real.News(example == null ? Now : Real.Read(t), t);
        if (news.Count > 0) News.Invoke(news);
        Changed?.Invoke();
    }

    async Task UpdateLoop()
    {
        try { await Task.Delay(TimeSpan.FromSeconds(20), stop.Token); while (true) { if (Real.Settings.CheckUpdates) await CheckUpdate(); await Task.Delay(TimeSpan.FromHours(24), stop.Token); } }
        catch (OperationCanceledException) { }
    }
    public async Task CheckUpdate()
    {
        if (Updating) return; UpdateText = "Checking."; Tell();
        var (found, text) = await Task.Run(() => updater.Check(Mine, stop.Token)); Update = found; UpdateText = text; Tell();
    }
    /// <summary>Downloads the new version, checks it and starts its installer. True means the app should close now.</summary>
    public async Task<bool> InstallUpdate()
    {
        if (Updating || Update is not { } u || store == null) return false; Updating = true; var last = -1;
        void Progress(double p) { var n = (int)(p * 100); if (n / 5 == last / 5 && last >= 0) return; last = n; UpdateText = $"Downloading version {u.Version}, {n}%"; Tell(); }
        Progress(0); var bytes = await Task.Run(() => updater.Download(u, Progress, stop.Token));
        var path = bytes == null ? null : store.SaveInstaller(bytes);
        if (path != null && Shell.Install(path)) return true;
        Updating = false; UpdateText = bytes == null ? "The download didn't arrive in one piece, so nothing was changed. Try again." : "Windows wouldn't start the installer. Nothing was changed."; Tell(); return false;
    }
    void Tell() => ui.BeginInvoke(() => Changed?.Invoke());

    async Task PollLoop()
    {
        var random = new Random(); DateTimeOffset saved = default;
        while (!stop.IsCancellationRequested)
        {
            var wait = TimeSpan.FromSeconds(115 + random.Next(10));
            try
            {
                if (key != null)
                {
                    var asked = key;
                    var (state, changed) = await github.Check(Real.Cache, Real.Settings.Owner, Real.Settings.Repo, DateTimeOffset.UtcNow, stop.Token);
                    // Early versions kept jobs in the app's own repo. They now live in a private one next to it.
                    if (state.Link == Core.Link.NoJobs && Real.Settings.Repo == "ProjectTracker")
                    {
                        var moved = new Cache(); var (there, _) = await github.Check(moved, Real.Settings.Owner, "ProjectTracker-Jobs", DateTimeOffset.UtcNow, stop.Token);
                        if (there.Link == Core.Link.Ok) { Real.Settings.Repo = "ProjectTracker-Jobs"; Real.SaveSettings(); Real.TakeCache(moved); state = there; changed = true; }
                    }
                    if (asked == key) Link = state;
                    if (state.RetryAt is { } at && at - DateTimeOffset.UtcNow is var d && d > wait) wait = d;
                    if (changed || Real.Cache.LastGood is { } g && g - saved > TimeSpan.FromMinutes(5)) { Real.SaveCache(); saved = DateTimeOffset.UtcNow; }
                    Look();
                }
                await hurry.WaitAsync(wait, stop.Token);
            }
            catch (OperationCanceledException) { return; }
            catch (Exception e) when (e is not OutOfMemoryException) { Link = new(Core.Link.Trouble, "Something went wrong while checking GitHub"); Look(); await Task.Delay(30_000); }
        }
    }

    async Task Loop(Func<TimeSpan> every, Action work, SemaphoreSlim? wake = null)
    {
        while (!stop.IsCancellationRequested)
        {
            try { work(); } catch (Exception e) when (e is not OutOfMemoryException) { }
            try { if (wake == null) await Task.Delay(every(), stop.Token); else if (await wake.WaitAsync(every(), stop.Token)) await Task.Delay(250, stop.Token); } catch (OperationCanceledException) { return; }
        }
    }
    readonly SemaphoreSlim scan = new(1, 1);
    public void ScanFramesSoon() => Task.Run(() => { scan.Wait(); try { Real.ScanFrames(DateTimeOffset.UtcNow); } finally { scan.Release(); } Look(); });
    Task FrameLoop() => Loop(() => TimeSpan.FromSeconds(Watched ? 15 : 60), () => { if (Real.Local.Frames.All(f => f.Finished != null)) return; scan.Wait(); try { Real.ScanFrames(DateTimeOffset.UtcNow); } finally { scan.Release(); } });
    Task WorkLoop() => Loop(() => TimeSpan.FromSeconds(Watched ? 45 : 180), () => { ScanFolders(); Look(); });
    internal void ScanFolders() => Work = WorkReader.Scan(Real.Settings.WorkFolder, stop.Token);
    /// <summary>Claude Code sessions, renders and changing folders. Works with no internet and no GitHub key.</summary>
    Task PcLoop()
    {
        var home = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } set ? set : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude");
        var sessions = new CodeSessions(Path.Combine(home, "projects")); var folder = Real.Settings.WorkFolder; var watcher = new LocalWatcher(folder);
        // Windows says when a job file is saved, so the app doesn't have to wait for its next look.
        var wake = new SemaphoreSlim(0, 1); FileSystemWatcher? bell = null; var place = Path.Combine(folder, "jobs");
        void Ring() { try { if (wake.CurrentCount == 0) wake.Release(); } catch (SemaphoreFullException) { } }
        void Listen()
        {
            if (!Directory.Exists(place)) { bell?.Dispose(); bell = null; return; } if (bell != null) return;
            try { bell = new FileSystemWatcher(place, "*.json") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite }; bell.Created += (_, _) => Ring(); bell.Changed += (_, _) => Ring(); bell.Renamed += (_, _) => Ring(); bell.Deleted += (_, _) => Ring(); bell.EnableRaisingEvents = true; }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { bell?.Dispose(); bell = null; }
        }
        return Loop(() => TimeSpan.FromSeconds(Watched ? 6 : 20), () =>
        {
            if (folder != Real.Settings.WorkFolder) { folder = Real.Settings.WorkFolder; place = Path.Combine(folder, "jobs"); watcher = new LocalWatcher(folder); bell?.Dispose(); bell = null; Work = WorkReader.Scan(folder, stop.Token); }
            Listen();
            if (!Real.Settings.WatchPc) { Real.SetPc([], [], [], []); Usage = Core.Usage.Read(Real.Settings.WorkFolder); Look(); return; }
            var now = DateTimeOffset.UtcNow; var (programs, open) = PcStats.Look();
            var ended = watcher.Update(programs, sessions.Scan(now), Work, open, now); Real.SetPc(watcher.Jobs, watcher.Renders, ended, WorkReader.JobFiles(Real.Settings.WorkFolder)); PcChecked = DateTimeOffset.UtcNow; Usage = Core.Usage.Read(Real.Settings.WorkFolder); Look();
        }, wake);
    }
    // The phone page. Its secret is kept in Windows Credential Manager, like the GitHub key.
    const string PhoneName = "Project Tracker phone page"; readonly Phone phone; readonly SemaphoreSlim sending = new(1, 1);
    public string PhoneText { get; private set; } = "";
    public DateTimeOffset? PhoneSent => phone.Sent;
    public string? PhoneLink => Real.Settings.PhonePage.Length > 0 && KeyVault.Load(PhoneName) is { } s ? Phone.Link(Real.Settings.PhonePage, s) : null;
    async Task PhoneLoop() { try { while (true) { await Task.Delay(TimeSpan.FromSeconds(20), stop.Token); if (Real.Settings.Phone) await SendPhone(false); } } catch (OperationCanceledException) { } }
    async Task<bool> SendPhone(bool hurry)
    {
        await sending.WaitAsync(stop.Token);
        try
        {
            if (!hurry && !Real.Settings.Phone) return false; if (KeyVault.Load(PhoneName) is not { } secret) { PhoneText = "Turn it off and on again: its secret is gone from Windows Credential Manager"; Tell(); return false; }
            var at = DateTimeOffset.UtcNow; if (await phone.Send(Real.Settings.PhonePage, secret, Real.Read(at), at, stop.Token, hurry) is { } problem) { PhoneText = problem; Tell(); return problem.Length == 0; } return true;
        }
        catch (Exception e) when (e is not OperationCanceledException and not OutOfMemoryException) { PhoneText = "Something went wrong while sending"; Tell(); return false; }
        finally { sending.Release(); }
    }
    /// <summary>Turns sending on once a first list has really arrived.</summary>
    public async Task PhoneOn(string typed)
    {
        if (Phone.Clean(typed) is not { } page) { PhoneText = "That isn't a workers.dev address"; Tell(); return; }
        if (KeyVault.Load(PhoneName) == null && !KeyVault.Save(Phone.NewSecret(), PhoneName)) { PhoneText = "Windows couldn't save the secret"; Tell(); return; }
        PhoneText = "Sending the first list"; Real.Settings.PhonePage = page; Tell(); Real.Settings.Phone = await SendPhone(true); Real.SaveSettings(); Tell();
    }
    /// <summary>Stops sending and deletes the list from the page. The secret stays, so the widget's link works again later.</summary>
    public async Task PhoneOff()
    {
        Real.Settings.Phone = false; Real.SaveSettings(); await sending.WaitAsync();
        try { PhoneText = KeyVault.Load(PhoneName) is { } s ? await phone.Clear(Real.Settings.PhonePage, s, stop.Token) : ""; if (PhoneText.Length > 0) PhoneText += ". Sending has stopped, but the last list is still on the page"; } finally { sending.Release(); }
        Tell();
    }

    async Task StatsLoop() { var stats = new PcStats(); await Loop(() => TimeSpan.FromSeconds(Watched ? 3 : 30), () => { if (Watched) { Pc = stats.Read(); ui.BeginInvoke(() => Changed?.Invoke()); } }); }

    /// <summary>Claude's own usage limits, when Claude Code has been set up to save them.</summary>
    public Usage? Usage { get; internal set; }
    internal void PretendUpdate(UpdateInfo? u, string text) { Update = u; UpdateText = text; Changed?.Invoke(); }
    internal void Pretend(LinkState link, PcState pc, WorkScan work) { Link = link; Pc = pc; Work = work; Look(); }
    public void Dispose() { stop.Cancel(); clock?.Stop(); github.Dispose(); updater.Dispose(); phone.Dispose(); }
}
