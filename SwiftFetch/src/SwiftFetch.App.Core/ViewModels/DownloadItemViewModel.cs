using SwiftFetch.App.Core.Rows;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.App.Core.ViewModels;

/// <summary>One row of the main list. Text properties mirror <see cref="ListColumns"/>.</summary>
public sealed class DownloadItemViewModel : ObservableObject
{
    private DownloadRowText _text;
    private DownloadState _state;
    private string _category = "";

    public DownloadItemViewModel(DownloadJob job, string category)
    {
        Job = job; _category = category;
        var rec = job.Snapshot();
        _state = rec.State;
        _text = RowFormatter.Format(rec, null);
        Fraction = rec.State == DownloadState.Completed ? 1 : job.GetProgress().Fraction ?? 0;
    }

    public DownloadJob Job { get; }
    public long Id => Job.Id;
    public DownloadState State { get => _state; private set => Set(ref _state, value); }
    public double BytesPerSecond { get; private set; }
    public string Category { get => _category; set => Set(ref _category, value); }

    /// 0..1 of the bytes received; 0 while the total size is unknown.
    public double Fraction { get; private set; }

    public string FileName => _text.FileName;
    public string Queue => _text.Queue;
    public string Size => _text.Size;
    public string Status => _text.Status;
    public string TimeLeft => _text.TimeLeft;
    public string Rate => _text.Rate;
    public string LastTry => _text.LastTry;
    public string Description => _text.Description;

    public void Refresh(DownloadProgress? progress = null)
    {
        var rec = Job.Snapshot();
        var t = RowFormatter.Format(rec, progress ?? (rec.State == DownloadState.Downloading ? Job.GetProgress() : null));
        State = rec.State;
        var fraction = rec.State == DownloadState.Completed ? 1 : (progress ?? Job.GetProgress()).Fraction ?? 0;
        if (fraction != Fraction) { Fraction = fraction; Raise(nameof(Fraction)); }
        BytesPerSecond = rec.State == DownloadState.Downloading ? (progress ?? Job.GetProgress()).BytesPerSecond : 0;
        var old = _text; _text = t;
        if (old.FileName != t.FileName) Raise(nameof(FileName));
        if (old.Queue != t.Queue) Raise(nameof(Queue));
        if (old.Size != t.Size) Raise(nameof(Size));
        if (old.Status != t.Status) Raise(nameof(Status));
        if (old.TimeLeft != t.TimeLeft) Raise(nameof(TimeLeft));
        if (old.Rate != t.Rate) Raise(nameof(Rate));
        if (old.LastTry != t.LastTry) Raise(nameof(LastTry));
        if (old.Description != t.Description) Raise(nameof(Description));
    }
}
