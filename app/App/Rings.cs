using System.Windows;
using System.Windows.Media;
using ProjectTracker.Core;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Size = System.Windows.Size;

namespace ProjectTracker.Ui;

/// <summary>A ring with one segment for each step. The big one also shows time used on an inner ring.</summary>
public sealed class Ring : FrameworkElement
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(nameof(Row), typeof(JobRow), typeof(Ring),
        new FrameworkPropertyMetadata(null, (d, e) => ((Ring)d).NewRow((JobRow?)e.OldValue, (JobRow?)e.NewValue)));
    public JobRow? Row { get => (JobRow?)GetValue(RowProperty); set => SetValue(RowProperty, value); }
    public bool Big { get; set; }
    /// <summary>When true, fills move to their new place instead of jumping there.</summary>
    public bool Moves { get; set; }

    double[] shown = []; double shownUsed; double phase; bool settled = true;
    public bool Settled => settled;
    // The part that pulses is its own layer. A pulse only changes its strength, so nothing else is drawn again.
    readonly DrawingVisual still = new(), pulse = new();
    public Ring() { AddVisualChild(still); AddVisualChild(pulse); SizeChanged += (_, _) => Draw(); }
    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int i) => i == 0 ? still : pulse;

    void NewRow(JobRow? old, JobRow? now)
    {
        if (now != null)
        {
            var target = now.Segments.Select(s => s.Fill).ToArray();
            if (!Moves || !Big) { shown = target; shownUsed = now.Used ?? 0; settled = true; }
            else { if (old?.Key != now.Key || shown.Length != target.Length) { shown = new double[target.Length]; shownUsed = 0; } settled = false; }
        }
        Draw();
    }

    /// <summary>One small step of movement.</summary>
    public void Step(double seconds)
    {
        if (Row is not { } r) return;
        if (!settled)
        {
            settled = true; var k = 1 - Math.Exp(-seconds * 7);
            for (var i = 0; i < shown.Length && i < r.Segments.Count; i++) { var gap = r.Segments[i].Fill - shown[i]; if (Math.Abs(gap) > .004) { shown[i] += gap * k; settled = false; } else shown[i] = r.Segments[i].Fill; }
            var u = (r.Used ?? 0) - shownUsed; if (Math.Abs(u) > .002) { shownUsed += u * k; settled = false; } else shownUsed = r.Used ?? 0;
            Draw();
        }
        if (r.Status is JobStatus.Working or JobStatus.NeedsYou) { phase = (phase + seconds / 3.2) % 1; pulse.Opacity = .72 + .28 * Math.Cos(phase * 2 * Math.PI); } else pulse.Opacity = 1;
    }
    public void Still() { phase = 0; settled = true; pulse.Opacity = 1; if (Row is { } r) { shown = r.Segments.Select(s => s.Fill).ToArray(); shownUsed = r.Used ?? 0; } Draw(); }

    protected override Size MeasureOverride(Size s) { var n = Math.Min(double.IsInfinity(s.Width) ? 372 : s.Width, double.IsInfinity(s.Height) ? 372 : s.Height); return new(n, n); }

    void Draw()
    {
        using var dc = still.RenderOpen(); using var top = pulse.RenderOpen();
        var size = Math.Min(ActualWidth, ActualHeight); if (size < 12 || Row is not { Segments.Count: > 0 } row) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2); var color = Theme.For(row.Status);
        var w = Big ? size * 13 / 372 : size * 5 / 62; var r = size / 2 - w / 2 - (Big ? size * .026 : .5);
        var n = row.Segments.Count; var gap = n == 1 ? 0 : Math.Min(Big ? .006 : .014, .16 / n);
        for (var i = 0; i < n; i++)
        {
            double a = (double)i / n + gap, b = (double)(i + 1) / n - gap; var fill = i < shown.Length ? shown[i] : row.Segments[i].Fill; var on = row.Segments[i].Current && Big ? top : dc;
            Arc(dc, c, r, a, b, w, Theme.Dim, 1);
            if (row.Segments[i].Current && Big) Arc(top, c, r, a, b, w, color, .18);
            if (fill <= 0) continue;
            var end = a + (b - a) * fill;
            if (Big) for (var g = 9; g >= 1; g--) Arc(on, c, r, a, end, w + size * .0062 * g, color, .026);
            Arc(on, c, r, a, end, w, color, 1);
        }
        if (!Big) return;
        var inner = r - size * 27 / 372; Arc(dc, c, inner, 0, 1, 1, Theme.Edge, .7);
        for (var i = 0; i < 20; i++)
        {
            var t = i / 20.0; var from = On(c, inner - size * 5 / 372, t); var to = On(c, inner - size * (i % 5 == 0 ? 15 : 9) / 372, t);
            dc.DrawLine(P(row.Used != null && t <= shownUsed + .001 ? color : Theme.Tick, 1.2), from, to);
        }
        if (row.Used != null) Arc(dc, c, inner, 0, shownUsed, 2.5, color, 1);
    }

    static Pen P(System.Windows.Media.Brush b, double w) { var p = new Pen(b, w); p.Freeze(); return p; }
    static Point On(Point c, double r, double t) => new(c.X + r * Math.Sin(t * 2 * Math.PI), c.Y - r * Math.Cos(t * 2 * Math.PI));
    static void Arc(DrawingContext dc, Point c, double r, double a, double b, double w, SolidColorBrush color, double alpha)
    {
        if (b - a < .0004 || r <= 0) return;
        System.Windows.Media.Brush brush = color; if (alpha < .999) { var k = color.Color; brush = new SolidColorBrush(System.Windows.Media.Color.FromArgb((byte)Math.Clamp(alpha * 255, 0, 255), k.R, k.G, k.B)); brush.Freeze(); }
        if (b - a > .9995) { dc.DrawEllipse(null, P(brush, w), c, r, r); return; }
        var g = new StreamGeometry(); using (var x = g.Open()) { x.BeginFigure(On(c, r, a), false, false); x.ArcTo(On(c, r, b), new Size(r, r), 0, b - a > .5, SweepDirection.Clockwise, true, false); }
        g.Freeze(); dc.DrawGeometry(null, P(brush, w), g);
    }
}

/// <summary>The same steps as a flat bar, used in the list.</summary>
public sealed class StepBar : FrameworkElement
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(nameof(Row), typeof(JobRow), typeof(StepBar), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public JobRow? Row { get => (JobRow?)GetValue(RowProperty); set => SetValue(RowProperty, value); }
    protected override void OnRender(DrawingContext dc)
    {
        if (Row is not { Segments.Count: > 0 } r) return;
        var n = r.Segments.Count; var gap = n > 40 ? 0 : n > 20 ? 1 : 3; var w = Math.Max(.5, (ActualWidth - gap * (n - 1)) / n);
        for (var i = 0; i < n; i++)
        {
            var x = i * (w + gap); dc.DrawRectangle(Theme.Dim, null, new Rect(x, 0, w, ActualHeight));
            if (r.Segments[i].Fill > 0) dc.DrawRectangle(Theme.For(r.Status), null, new Rect(x, 0, w * r.Segments[i].Fill, ActualHeight));
        }
    }
}
