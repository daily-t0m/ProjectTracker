using System.Windows.Media;
using ProjectTracker.Core;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;

namespace ProjectTracker.Ui;

/// <summary>Colors and lettering from the approved design.</summary>
public static class Theme
{
    static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)System.Windows.Media.ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
    public static readonly FontFamily Font = new(new Uri("pack://application:,,,/ProjectTracker;component/"), "./Fonts/#Oxanium, Segoe UI");
    public static readonly SolidColorBrush Back = B("#060B0E"), Text = B("#E6F4F8"), Muted = B("#8FA8B1"), Line = B("#1D3038"), Dim = B("#24383F"), Edge = B("#3A5A65"),
        Picked = B("#0C171C"), Hover = B("#0A1317"), Press = B("#17303A"), Dark = B("#0B0F10"), QuietEdge = B("#6D8088"), Tick = B("#48626B"), Clear = B("#00000000"),
        Need = B("#FFB63D"), Stuck = B("#FF6B57"), Quiet = B("#9FB0B6"), Work = B("#6FE0F2"), Done = B("#7CE8B0");
    public static SolidColorBrush For(JobStatus s) => s switch { JobStatus.NeedsYou => Need, JobStatus.Stuck => Stuck, JobStatus.Working => Work, JobStatus.Done => Done, _ => Quiet };
}
