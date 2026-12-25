using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.ServiceProcess;
using Microsoft.Win32;

namespace ProjectTracker.Ui;

/// <summary>One number shared between the reader and the app: magic, format, temperature, time.</summary>
public static class CpuShare
{
    public const string Name = @"Global\ProjectTracker.CpuTemp"; const uint Magic = 0x50544331; const int Size = 32;
    [StructLayout(LayoutKind.Sequential)] struct SECURITY { public int Length; public IntPtr Descriptor; public int Inherit; }
    [DllImport("kernel32", EntryPoint = "CreateFileMappingW", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateMapping(IntPtr file, ref SECURITY s, uint protect, uint high, uint low, string name);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32")] static extern IntPtr LocalFree(IntPtr h);
    [DllImport("advapi32", EntryPoint = "ConvertStringSecurityDescriptorToSecurityDescriptorW", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool Describe(string sddl, uint revision, out IntPtr descriptor, IntPtr size);

    /// <summary>Written by the reader. People signed in to this PC can read it and nobody but the reader can change it.</summary>
    public sealed class Writer : IDisposable
    {
        readonly IntPtr handle; readonly MemoryMappedFile map; readonly MemoryMappedViewAccessor view;
        public Writer(string name = Name, string sddl = "D:P(A;;GA;;;SY)(A;;GR;;;IU)")
        {
            if (!Describe(sddl, 1, out var d, IntPtr.Zero)) throw new Win32Exception();
            var s = new SECURITY { Length = Marshal.SizeOf<SECURITY>(), Descriptor = d }; handle = CreateMapping(new IntPtr(-1), ref s, 4, 0, Size, name); var error = Marshal.GetLastWin32Error(); LocalFree(d);
            if (handle == IntPtr.Zero) throw new Win32Exception(error); if (error == 183) { CloseHandle(handle); throw new IOException("Somebody else already uses this name."); }
            map = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.ReadWrite); view = map.CreateViewAccessor(0, Size, MemoryMappedFileAccess.ReadWrite);
        }
        public void Set(double? temperature) { view.Write(8, temperature ?? double.NaN); view.Write(16, DateTime.UtcNow.Ticks); view.Write(4, 1); view.Write(0, Magic); }
        public void Dispose() { view.Dispose(); map.Dispose(); CloseHandle(handle); }
    }

    /// <summary>Null when the reader isn't running. NaN when it runs but this processor gives no temperature.</summary>
    public static double? Read(string name = Name)
    {
        try
        {
            using var m = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read); using var v = m.CreateViewAccessor(0, Size, MemoryMappedFileAccess.Read);
            if (v.ReadUInt32(0) != Magic || v.ReadInt32(4) != 1) return null; var age = DateTime.UtcNow.Ticks - v.ReadInt64(16);
            return age > TimeSpan.FromSeconds(15).Ticks || age < -TimeSpan.FromSeconds(15).Ticks ? null : v.ReadDouble(8);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}

/// <summary>The background reader. It runs apart from the app, reads the processor's own sensor every 2 seconds and shares only that number.</summary>
sealed class ReaderService : ServiceBase
{
    readonly CancellationTokenSource stop = new(); Task work = Task.CompletedTask;
    public ReaderService() { ServiceName = CpuReader.Service; CanStop = true; CanShutdown = true; AutoLog = false; }
    protected override void OnStart(string[] args) => work = Task.Run(() => CpuReader.Loop(stop.Token));
    protected override void OnStop() { stop.Cancel(); try { work.Wait(8000); } catch (AggregateException) { } }
    protected override void OnShutdown() => OnStop();
}

/// <summary>Turning the CPU temperature on and off. Nothing here happens unless the person clicks Turn on.</summary>
public static class CpuReader
{
    public const string Service = "ProjectTrackerCpu", Run = "--cpu-reader", Install = "--cpu-reader-install", Remove = "--cpu-reader-remove";
    // The driver's own installer, from its maker. Any other file is refused.
    const string DriverUrl = "https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe", DriverSha256 = "1f519a22e47187f70a1379a48ca604981c4fcf694f4e65b734aaa74a9fba3032";
    static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Project Tracker CPU Reader");
    static string Exe => Path.Combine(Folder, "ProjectTracker.exe");
    static string DriverSetup => Path.Combine(Folder, "PawnIO_setup.exe");
    static string Ours => Path.Combine(Folder, "driver-added-by-project-tracker.txt");
    const string ServiceKey = @"SYSTEM\CurrentControlSet\Services\" + Service;

    public static bool Installed { get { try { using var k = Registry.LocalMachine.OpenSubKey(ServiceKey); return k != null; } catch (Exception e) when (e is IOException or System.Security.SecurityException or UnauthorizedAccessException) { return false; } } }
    static bool DriverThere { get { using var r = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64); using var k = r.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"); return k != null; } }

    /// <summary>Handles the reader's own command lines. Null means the normal app should open.</summary>
    public static int? Handle(string[] args)
    {
        if (args.Contains(Run)) { ServiceBase.Run(new ReaderService()); return 0; }
        if (args.Contains(Install)) return Add(); if (args.Contains(Remove)) return TakeAway(); return null;
    }

    // Reading

    internal static void Loop(CancellationToken ct)
    {
        using var share = new CpuShare.Writer(); share.Set(null);
        var pc = new LibreHardwareMonitor.Hardware.Computer { IsCpuEnabled = true };
        try
        {
            pc.Open();
            while (!ct.IsCancellationRequested)
            {
                double? hot = null; foreach (var h in pc.Hardware) { h.Update(); if (Pick(h.Sensors.Where(s => s.SensorType == LibreHardwareMonitor.Hardware.SensorType.Temperature).Select(s => (s.Name, s.Value))) is { } t) hot = Math.Max(hot ?? 0, t); }
                share.Set(hot); ct.WaitHandle.WaitOne(2000);
            }
        }
        finally { pc.Close(); }
    }

    /// <summary>The whole processor's temperature, by the name Intel or AMD gives it.</summary>
    public static double? Pick(IEnumerable<(string Name, float? Value)> sensors)
    {
        var all = sensors.Where(s => s.Value is > 0 and < 130).ToList();
        foreach (var name in new[] { "CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "CPU Cores", "Core Max" }) if (all.FirstOrDefault(s => s.Name == name) is { Value: { } v }) return v;
        return all.Where(s => !s.Name.Contains("Distance")).Select(s => (double?)s.Value).Max();
    }

    // The app's side

    /// <summary>Starts this same program with administrator rights, which makes Windows ask. The answer is a plain sentence, or null when it worked.</summary>
    public static async Task<string?> Ask(string what)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, what) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden }); if (p == null) return "Windows wouldn't start it. Nothing was changed.";
            await p.WaitForExitAsync(); return Say(p.ExitCode);
        }
        catch (Win32Exception e) { return e.NativeErrorCode == 1223 ? "You said no to Windows, so nothing was changed." : "Windows wouldn't start it. Nothing was changed."; }
    }
    static string? Say(int code) => code switch
    {
        0 => null, 2 => "The driver couldn't be downloaded, so nothing was changed. Check your internet and try again.", 3 => "The downloaded driver wasn't the expected file, so it was thrown away. Nothing was changed.",
        4 => "The driver didn't install, so everything was put back.", 5 => "Restart Windows to finish.", 6 => "The reader didn't start, so everything was put back.", _ => "That didn't work. Try again.",
    };

    // With administrator rights

    static int Add()
    {
        try
        {
            Directory.CreateDirectory(Folder); var restart = false;
            if (!DriverThere)
            {
                if (Download() is var d and not 0) { Clean(); return d; }
                File.WriteAllText(Ours, "Project Tracker added the PawnIO driver, so removing the reader removes it too."); var code = Go(DriverSetup, "-install", "-silent"); restart = code is 3010 or 1641;
                if (code != 0 && !restart || !DriverThere) { Clean(); return 4; }
            }
            Sc("stop", Service); Gone();
            // Windows can hold the old copy for a moment after the reader stops.
            for (var i = 0; ; i++) try { File.Copy(Environment.ProcessPath!, Exe, true); break; } catch (Exception e) when (i < 40 && e is (IOException or UnauthorizedAccessException)) { Thread.Sleep(500); }
            if (!Installed && Sc("create", Service, "binPath=", $"\"{Exe}\" {Run}", "start=", "auto", "obj=", "LocalSystem", "DisplayName=", "Project Tracker CPU Reader") != 0) { Clean(); return 6; }
            Sc("description", Service, "Reads the processor temperature for Project Tracker. Turn it off in the app's Settings."); Sc("failure", Service, "reset=", "86400", "actions=", "restart/60000/restart/60000//0");
            // Windows unpacks parts of the program when it starts. They go in this protected folder, not in a shared temporary one.
            using (var k = Registry.LocalMachine.OpenSubKey(ServiceKey, true)!) k.SetValue("Environment", new[] { "DOTNET_BUNDLE_EXTRACT_BASE_DIR=" + Path.Combine(Folder, "parts") }, RegistryValueKind.MultiString);
            if (restart) return 5; if (Sc("start", Service) != 0) { Clean(); return 6; }
            for (var i = 0; i < 40; i++) { using var c = new ServiceController(Service); if (c.Status == ServiceControllerStatus.Running) return 0; Thread.Sleep(500); }
            Clean(); return 6;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or System.Security.SecurityException) { try { Clean(); } catch (Exception x) when (x is IOException or UnauthorizedAccessException or Win32Exception) { } return 1; }
    }

    static int TakeAway()
    {
        try { return Clean() ? 0 : 5; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException) { return 1; }
    }

    /// <summary>Removes the reader, its folder, and the driver if this app added it. False when Windows needs a restart to finish.</summary>
    static bool Clean()
    {
        Sc("stop", Service); Gone(); Sc("delete", Service); var done = true;
        if (File.Exists(Ours) && File.Exists(DriverSetup) && DriverThere) { var code = Go(DriverSetup, "-uninstall", "-silent"); done = code == 0; }
        for (var i = 0; i < 20 && Directory.Exists(Folder); i++) try { Directory.Delete(Folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(500); }
        return done && !Directory.Exists(Folder);
    }

    static int Download()
    {
        try
        {
            using var web = new HttpClient { Timeout = TimeSpan.FromMinutes(3) }; web.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectTracker/1.0"); var bytes = web.GetByteArrayAsync(DriverUrl).GetAwaiter().GetResult();
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != DriverSha256) return 3; File.WriteAllBytes(DriverSetup, bytes); return 0;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return 2; }
    }

    static void Gone() { for (var i = 0; i < 30; i++) { try { using var c = new ServiceController(Service); if (c.Status == ServiceControllerStatus.Stopped) break; } catch (InvalidOperationException) { break; } Thread.Sleep(300); } }
    static int Sc(params string[] args) => Go(Path.Combine(Environment.SystemDirectory, "sc.exe"), args);
    static int Go(string file, params string[] args)
    {
        var s = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory }; foreach (var a in args) s.ArgumentList.Add(a);
        using var p = Process.Start(s)!; if (!p.WaitForExit(180_000)) { p.Kill(); return -1; } return p.ExitCode;
    }
}

static class Start
{
    [STAThread]
    static int Main(string[] args)
    {
        if (CpuReader.Handle(args) is { } code) return code;
        var app = new App(); app.InitializeComponent(); return app.Run();
    }
}
