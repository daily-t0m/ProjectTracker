using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using ProjectTracker.Core;
using WF = System.Windows.Forms;

namespace ProjectTracker.Ui;

/// <summary>The tray icon and the Windows notifications that come from it.</summary>
public sealed class Tray : IDisposable
{
    [DllImport("user32")] static extern bool DestroyIcon(IntPtr h);
    readonly WF.NotifyIcon icon = new() { Text = "Project Tracker" }; readonly DispatcherTimer hide;
    IntPtr handle; (int, bool, int)? drawn; bool wanted; string? about;
    public event Action<string?>? Open; public event Action? Quit;

    public Tray()
    {
        var menu = new WF.ContextMenuStrip(); menu.Items.Add("Open", null, (_, _) => Open?.Invoke(null)); menu.Items.Add("Quit", null, (_, _) => Quit?.Invoke());
        icon.ContextMenuStrip = menu; icon.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) Open?.Invoke(null); };
        icon.BalloonTipClicked += (_, _) => Open?.Invoke(about);
        hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) }; hide.Tick += (_, _) => { hide.Stop(); icon.Visible = wanted; };
    }
    public bool Shown { get => wanted; set { wanted = value; icon.Visible = value; } }

    public void Update(Snapshot now)
    {
        var need = now.Jobs.FirstOrDefault(j => j.Status is JobStatus.NeedsYou); var next = now.Next;
        var part = need?.Progress ?? next?.Progress ?? 0; var size = WF.SystemInformation.SmallIconSize.Width; var look = ((int)Math.Round(part * 40), need != null, size);
        var text = need != null ? $"{now.Count(JobStatus.NeedsYou)} need{(now.Count(JobStatus.NeedsYou) == 1 ? "s" : "")} you" : next != null ? $"Next: {next.Project}, {next.Left}" : now.Jobs.Any(j => j.Status == JobStatus.Working) ? "Working, no estimate yet" : "No jobs running";
        icon.Text = ("Project Tracker\n" + text) is { Length: > 120 } t ? t[..120] : "Project Tracker\n" + text;
        if (drawn == look) return; drawn = look;
        using var b = Draw(size, part, need != null); var h = b.GetHicon(); icon.Icon = Icon.FromHandle(h); if (handle != 0) DestroyIcon(handle); handle = h;
    }

    public static Bitmap Draw(int n, double part, bool need)
    {
        var b = new Bitmap(n, n); using var g = Graphics.FromImage(b); g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float w = n * .2f, p = w / 2 + n * .045f; var box = new RectangleF(p, p, n - 2 * p, n - 2 * p); var color = ColorTranslator.FromHtml(need ? "#FFB63D" : "#6FE0F2");
        using var back = new SolidBrush(ColorTranslator.FromHtml("#071014")); g.FillEllipse(back, 0, 0, n, n);
        using var dim = new Pen(ColorTranslator.FromHtml(need ? "#8A5A12" : "#35525C"), w); g.DrawEllipse(dim, box);
        using var lit = new Pen(color, w); if (part > .01) g.DrawArc(lit, box, -90, (float)Math.Min(359.9, part * 360));
        if (need) { using var dot = new SolidBrush(color); g.FillEllipse(dot, n * .35f, n * .35f, n * .3f, n * .3f); }
        return b;
    }

    public void Say(string title, string text, string? key)
    {
        about = key; if (!icon.Visible) { icon.Visible = true; hide.Stop(); hide.Start(); }
        icon.ShowBalloonTip(8000, title.Length > 62 ? title[..61] + "…" : title, text.Length == 0 ? " " : text.Length > 250 ? text[..249] + "…" : text, WF.ToolTipIcon.None);
    }
    public void Dispose() { icon.Visible = false; icon.Dispose(); if (handle != 0) DestroyIcon(handle); }
}
