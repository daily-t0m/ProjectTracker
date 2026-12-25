using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using ProjectTracker.Core;

namespace ProjectTracker.Ui;

public sealed class JobVm(JobRow row) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    bool picked; double height = 86;
    public JobRow Row { get => row; set { if (!Same(row, value)) { row = value; Tell(); } } }
    public bool Picked { get => picked; set { if (picked != value) { picked = value; Tell(); } } }
    public double Height { get => height; set { if (height != value) { height = value; Tell(); } } }
    void Tell() => PropertyChanged?.Invoke(this, new(null));

    bool Loud => row.Status is JobStatus.NeedsYou or JobStatus.Stuck;
    public SolidColorBrush Accent => Theme.For(row.Status);
    public SolidColorBrush TagBack => Loud ? Accent : Theme.Clear;
    public SolidColorBrush TagEdge => Loud ? Accent : row.Status == JobStatus.Quiet ? Theme.QuietEdge : Theme.Clear;
    public SolidColorBrush TagText => Loud ? Theme.Dark : Accent;
    public SolidColorBrush LineColor => Loud ? Accent : Theme.Muted;
    public SolidColorBrush RowBack => picked ? Theme.Picked : Theme.Clear;
    public Visibility PickedMark => picked ? Visibility.Visible : Visibility.Collapsed;
    public Visibility NameShown => row.Name.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string Short => row.Status is JobStatus.Working or JobStatus.Done ? row.Step : row.Line.Length > 0 ? row.Line : row.Step;
    public string StripLeft => row.Status == JobStatus.Quiet ? "May have stopped" : row.Left;
    public string StripHint => Loud && row.Line.Length > 0 ? row.Line : row.Finish;
    public SolidColorBrush StripColor => row.Status == JobStatus.NeedsYou ? Accent : Theme.Muted;

    static bool Same(JobRow a, JobRow b) => a with { Segments = b.Segments, Steps = b.Steps, Used = b.Used, MidMinutes = b.MidMinutes, Progress = b.Progress } == b
        && a.Segments.SequenceEqual(b.Segments) && a.Steps.SequenceEqual(b.Steps) && Math.Abs((a.Used ?? -1) - (b.Used ?? -1)) < .001;
}
