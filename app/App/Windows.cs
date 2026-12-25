using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ProjectTracker.Core;

namespace ProjectTracker.Ui;

/// <summary>Keeps the GitHub key in Windows Credential Manager and nowhere else.</summary>
public static class KeyVault
{
    public const string Name = "Project Tracker GitHub key";
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct CREDENTIAL { public uint Flags, Type; public string TargetName; public string? Comment; public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten; public uint BlobSize; public IntPtr Blob; public uint Persist, AttributeCount; public IntPtr Attributes; public string? TargetAlias, UserName; }
    [DllImport("advapi32", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredWrite(ref CREDENTIAL c, uint flags);
    [DllImport("advapi32", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredRead(string name, uint type, uint flags, out IntPtr c);
    [DllImport("advapi32", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredDelete(string name, uint type, uint flags);
    [DllImport("advapi32")] static extern void CredFree(IntPtr c);

    public static bool Save(string key, string name = Name)
    {
        var bytes = Encoding.Unicode.GetBytes(key.Trim()); var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var c = new CREDENTIAL { Type = 1, TargetName = name, UserName = "GitHub", Blob = blob, BlobSize = (uint)bytes.Length, Persist = 2 };
            return CredWrite(ref c, 0);
        }
        finally { for (var i = 0; i < bytes.Length; i++) Marshal.WriteByte(blob, i, 0); Marshal.FreeHGlobal(blob); Array.Clear(bytes); }
    }
    public static string? Load(string name = Name)
    {
        if (!CredRead(name, 1, 0, out var p)) return null;
        try { var c = Marshal.PtrToStructure<CREDENTIAL>(p); return c.BlobSize == 0 ? null : Marshal.PtrToStringUni(c.Blob, (int)c.BlobSize / 2); }
        finally { CredFree(p); }
    }
    public static void Remove(string name = Name) => CredDelete(name, 1, 0);
}

public sealed record PcState(bool Blender, bool Ffmpeg, bool ClaudeCode, int? Cpu, int? Gpu, int? GpuTemp, int? CpuTemp = null);

/// <summary>Reads load and running programs. Needs no administrator rights.</summary>
public sealed class PcStats
{
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref int size);
    [DllImport("ntdll")] static extern int NtQueryInformationProcess(IntPtr h, int what, IntPtr buffer, int size, out int needed);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvInit();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvDevice(uint index, out IntPtr device);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvTemp(IntPtr device, int sensor, out uint temp);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvLoadRaw(IntPtr device, IntPtr load);

    long idle0, total0; IntPtr card; NvLoadRaw? load; NvTemp? temp;

    public PcStats()
    {
        GetSystemTimes(out idle0, out var k, out var u); total0 = k + u;
        try
        {
            var path = Path.Combine(Environment.SystemDirectory, "nvml.dll");
            if (!File.Exists(path) || !NativeLibrary.TryLoad(path, out var lib)) return;
            T Get<T>(string n) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>(NativeLibrary.GetExport(lib, n));
            if (Get<NvInit>("nvmlInit_v2")() != 0 || Get<NvDevice>("nvmlDeviceGetHandleByIndex_v2")(0, out card) != 0) { card = 0; return; }
            load = Get<NvLoadRaw>("nvmlDeviceGetUtilizationRates"); temp = Get<NvTemp>("nvmlDeviceGetTemperature");
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException or BadImageFormatException) { card = 0; }
    }

    public PcState Read()
    {
        int? cpu = null, gpu = null, heat = null;
        if (GetSystemTimes(out var idle, out var k, out var u))
        { var total = k + u - total0; if (total > 0) cpu = (int)Math.Clamp(100 - 100.0 * (idle - idle0) / total, 0, 100); idle0 = idle; total0 = k + u; }
        if (card != 0)
        {
            var box = Marshal.AllocHGlobal(8);
            try { if (load!(card, box) == 0) gpu = Marshal.ReadInt32(box); if (temp!(card, 0, out var t) == 0) heat = (int)t; } finally { Marshal.FreeHGlobal(box); }
        }
        return new(Running("blender"), Running("ffmpeg"), ClaudeCode(), cpu, gpu, heat, CpuHeat.Read());
    }

    /// <summary>Background renders and conversions, with what they were asked to do. Also says whether Claude Code is open.</summary>
    public static (List<RunningProgram> Programs, bool ClaudeCode) Look()
    {
        var list = new List<RunningProgram>();
        foreach (var name in new[] { "blender", "ffmpeg" }) foreach (var p in Process.GetProcessesByName(name)) using (p)
                try { if (Ask(p.Id, true) is { } line) list.Add(new(p.Id, name, new DateTimeOffset(p.StartTime.ToUniversalTime()), line)); }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
        return (list, ClaudeCode());
    }

    static bool Running(string name) { var all = Process.GetProcessesByName(name); foreach (var p in all) p.Dispose(); return all.Length > 0; }

    /// <summary>The Claude desktop app is also called claude.exe, so the program's folder decides.</summary>
    static bool ClaudeCode()
    {
        foreach (var p in Process.GetProcessesByName("claude")) using (p) { var path = Ask(p.Id, false); if (path != null && IsClaudeCode(path)) return true; }
        foreach (var p in Process.GetProcessesByName("node")) using (p) { var line = Ask(p.Id, true); if (line != null && line.Contains("claude-code", StringComparison.OrdinalIgnoreCase)) return true; }
        return false;
    }
    public static bool IsClaudeCode(string path)
    {
        bool Has(string s) => path.Contains(s, StringComparison.OrdinalIgnoreCase);
        return Has("claude-code") || Has(@"\.local\") || Has(@"\.claude\") || !(Has("AnthropicClaude") || Has("WindowsApps") || Has(@"\Programs\Claude"));
    }
    static string? Ask(int id, bool commandLine)
    {
        var h = OpenProcess(0x1000, false, id); if (h == 0) return null;
        try
        {
            if (!commandLine) { var b = new StringBuilder(1024); var n = b.Capacity; return QueryFullProcessImageName(h, 0, b, ref n) ? b.ToString() : null; }
            NtQueryInformationProcess(h, 60, 0, 0, out var need); if (need is <= 0 or > 200_000) return null;
            var m = Marshal.AllocHGlobal(need);
            try { if (NtQueryInformationProcess(h, 60, m, need, out _) != 0) return null; int len = (ushort)Marshal.ReadInt16(m); var text = Marshal.ReadIntPtr(m, 8); return text == 0 ? null : Marshal.PtrToStringUni(text, len / 2); }
            finally { Marshal.FreeHGlobal(m); }
        }
        finally { CloseHandle(h); }
    }
}

/// <summary>
/// Processor temperature. Windows doesn't give it without administrator rights, so this reads what Core Temp
/// or HWiNFO already shares while one of them is running. Without either, there is no number rather than a guess.
/// </summary>
public static class CpuHeat
{
    public static int? Read() { var t = CpuShare.Read() is { } own && !double.IsNaN(own) ? own : CoreTemp("CoreTempMappingObject") ?? HwInfo(@"Global\HWiNFO_SENS_SM2"); return t is > 0 and < 130 ? (int)Math.Round(t.Value) : null; }

    static T? Shared<T>(string name, Func<System.IO.MemoryMappedFiles.MemoryMappedViewAccessor, T?> read) where T : struct
    {
        try { using var m = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(name, System.IO.MemoryMappedFiles.MemoryMappedFileRights.Read); using var v = m.CreateViewAccessor(0, 0, System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read); return read(v); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }

    /// <summary>The hottest core, as Core Temp shares it.</summary>
    public static double? CoreTemp(string name) => Shared<double>(name, v =>
    {
        if (v.Capacity < 2686) return null; var cores = (long)v.ReadUInt32(1536) * Math.Max(1, v.ReadUInt32(1540)); if (cores is < 1 or > 256) return null; double hot = double.MinValue; bool fahrenheit = v.ReadByte(2684) != 0, below = v.ReadByte(2685) != 0;
        for (var i = 0; i < cores; i++) { double t = v.ReadSingle(1544 + i * 4); if (below) t = v.ReadUInt32(1024) - t; hot = Math.Max(hot, t); }
        return fahrenheit ? (hot - 32) / 1.8 : hot;
    });

    /// <summary>"CPU Package" as HWiNFO shares it.</summary>
    public static double? HwInfo(string name) => Shared<double>(name, v =>
    {
        if (v.Capacity < 44 || v.ReadUInt32(0) != 0x53695748) return null; long from = v.ReadUInt32(32), size = v.ReadUInt32(36), n = v.ReadUInt32(40); if (size < 292 || n > 20_000) return null;
        var text = new byte[128]; double? other = null;
        for (long i = 0; i < n && from + (i + 1) * size <= v.Capacity; i++)
        {
            var at = from + i * size; if (v.ReadUInt32(at) != 1) continue; v.ReadArray(at + 12, text, 0, 128); var label = Encoding.ASCII.GetString(text).Split('\0')[0];
            if (label == "CPU Package") return v.ReadDouble(at + 284); if (label is "Core Max" or "CPU (Tctl/Tdie)") other ??= v.ReadDouble(at + 284);
        }
        return other;
    });
}

public static class Shell
{
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Entry = "ProjectTracker";
    [DllImport("dwmapi")] static extern int DwmSetWindowAttribute(IntPtr w, int what, ref int value, int size);

    /// <summary>Dark title bar, square corners. Older Windows simply ignores this.</summary>
    public static void Dress(IntPtr window) { void Set(int what, int v) => DwmSetWindowAttribute(window, what, ref v, 4); Set(20, 1); Set(33, 1); Set(35, 0x0E0B06); Set(36, 0xB1A88F); Set(34, 0x4F462C); }

    public static bool StartWithWindows(bool on)
    {
        try
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Run);
            if (on) k.SetValue(Entry, $"\"{Environment.ProcessPath}\" --tray"); else k.DeleteValue(Entry, false);
            return true;
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or System.Security.SecurityException) { return false; }
    }
    public static void Browse(string? link) { if (link != null && link.StartsWith("https://github.com/", StringComparison.Ordinal)) Open(link); }
    public static void Folder(string? path) { if (path != null && Directory.Exists(path)) Open(path); }
    /// <summary>Starts the app's own checked installer, which closes, replaces and reopens the app.</summary>
    public static bool Install(string path) { try { using var p = Process.Start(new ProcessStartInfo(path, "/SILENT /SP- /NOCANCEL /SUPPRESSMSGBOXES") { UseShellExecute = false }); return p != null; } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; } }
    static void Open(string what) { try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose(); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { } }
}

/// <summary>Two soft tones made here from plain sine waves.</summary>
public static class Tones
{
    public static byte[] NeedsYou() => Wave([(523.25, 0, .5), (698.46, .16, .6)]);
    public static byte[] Finished() => Wave([(392, 0, .4), (587.33, .12, .8), (293.66, .12, .8)]);
    static System.Media.SoundPlayer? playing;
    public static void Play(byte[] wav) { try { playing = new System.Media.SoundPlayer(new MemoryStream(wav)); playing.Play(); } catch (InvalidOperationException) { } }
    static byte[] Wave((double Hz, double At, double Long)[] notes)
    {
        const int rate = 44100; var n = (int)(rate * notes.Max(x => x.At + x.Long)); var m = new MemoryStream(); var w = new BinaryWriter(m);
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(n * 2);
        for (var i = 0; i < n; i++) { var t = (double)i / rate; var v = 0.0; foreach (var (hz, at, len) in notes) { var x = t - at; if (x > 0 && x < len) v += Math.Sin(2 * Math.PI * hz * x) * Math.Min(1, x / .02) * Math.Exp(-4.5 * x / len) * Math.Min(1, (len - x) / .05); } w.Write((short)(v * 5200)); }
        return m.ToArray();
    }
}
