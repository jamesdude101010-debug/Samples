using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using SwiftFetch.App.Core.Rows;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.App.Dialogs;

/// <summary>
/// "Download status" window (reference D9): three tabs, overall bar, Hide details / Pause / Cancel, segment start/progress bar and the
/// per-connection list. All text comes from <see cref="StatusDialogFormatter"/> (unit-tested against the reference strings).
/// </summary>
public partial class DownloadStatusWindow : Window
{
    private readonly DownloadJob _job;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private DownloadStatusText? _last;
    private bool _detailsVisible = true;
    private bool _completionHandled;

    public DownloadStatusWindow(DownloadJob job, AppSettings settings, DownloadEngine engine)
    {
        InitializeComponent();
        _job = job; _settings = settings;
        ShowCompleteBox.IsChecked = settings.ShowDownloadCompleteDialog;
        ApplyCompletionEnablement();
        var rec = job.Snapshot();
        SaveToText.Text = rec.FinalPath ?? System.IO.Path.Combine(rec.Directory, rec.FileName);
        if (job.SpeedLimit > 0) { UseLimiter.IsChecked = true; LimitBox.Text = (job.SpeedLimit / 1024).ToString(); }
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();
        job.StateChanged += OnStateChanged;
        Closed += (_, _) => { _timer.Stop(); job.StateChanged -= OnStateChanged; };
        Refresh();
    }

    private void Refresh()
    {
        var rec = _job.Snapshot();
        var p = _job.GetProgress();
        var t = StatusDialogFormatter.Format(rec, p, resumeKnown: rec.NameResolved);
        _last = t;
        Title = t.Title;
        AddressText.Text = t.Address; StatusText.Text = t.Status; SizeText.Text = t.FileSize; DoneText.Text = t.Downloaded;
        RateText.Text = t.Rate; LeftText.Text = t.TimeLeft; ResumeText.Text = t.ResumeCapability; LimiterRateText.Text = t.Rate;
        Overall.Value = t.OverallFraction;
        ConnectionList.ItemsSource = t.Connections;
        PauseButton.IsEnabled = p.State is DownloadState.Connecting or DownloadState.Downloading;
        SaveToText.Text = rec.FinalPath ?? SaveToText.Text;
        DrawSegmentBar();
    }

    private void DrawSegmentBar()
    {
        SegmentBar.Children.Clear();
        if (_last == null || SegmentBar.ActualWidth <= 0) return;
        double w = SegmentBar.ActualWidth, h = SegmentBar.Height;
        foreach (var c in _last.Bar)
        {
            double x = c.Start * w;
            if (c.Written > 0)    // downloaded part of this segment
                SegmentBar.Children.Add(Rect(x, Math.Max(1, c.Written * w), h, c.Active ? (Brush)new BrushConverter().ConvertFromString("#2563EB")! : (Brush)new BrushConverter().ConvertFromString("#5B8DEF")!));
            SegmentBar.Children.Add(Rect(x, 1, h, Brushes.DimGray));          // start-position marker
        }
    }

    private static UIElement Rect(double x, double width, double height, Brush fill)
    {
        var r = new Rectangle { Width = width, Height = height, Fill = fill };
        Canvas.SetLeft(r, x); return r;
    }

    private void SegmentBar_SizeChanged(object sender, SizeChangedEventArgs e) => DrawSegmentBar();

    // ------------------------------------------------------------ buttons

    private async void Pause_Click(object sender, RoutedEventArgs e) => await App.Host.Engine.PauseAsync(_job.Id);

    private async void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_job.IsActive) await App.Host.Engine.PauseAsync(_job.Id);   // stays in the list, resumable (as in the reference)
        Close();
    }

    private void Details_Click(object sender, RoutedEventArgs e)
    {
        _detailsVisible = !_detailsVisible;
        Details.Visibility = _detailsVisible ? Visibility.Visible : Visibility.Collapsed;
        DetailsButton.Content = _detailsVisible ? "<< Hide details" : "Show details >>";
    }

    // ------------------------------------------------------------ speed limiter tab

    private void Limiter_Changed(object sender, RoutedEventArgs e) => ApplyLimit();
    private void Limiter_TextChanged(object sender, TextChangedEventArgs e) => ApplyLimit();

    private void ApplyLimit()
    {
        if (!IsLoaded && _job == null) return;
        long bps = 0;
        if (UseLimiter.IsChecked == true && long.TryParse(LimitBox.Text, out var kb) && kb > 0) bps = kb * 1024;
        _job.SpeedLimit = bps;
    }

    // ------------------------------------------------------------ completion tab + completion handling

    private void Completion_Changed(object sender, RoutedEventArgs e) => ApplyCompletionEnablement();

    private void ApplyCompletionEnablement()
    {
        bool dialogOn = ShowCompleteBox?.IsChecked == true;
        if (ExitBox == null) return;
        ExitBox.IsEnabled = !dialogOn;
        PowerBox.IsEnabled = !dialogOn;
        PowerAction.IsEnabled = !dialogOn && PowerBox.IsChecked == true;
        ForceBox.IsEnabled = !dialogOn && PowerBox.IsChecked == true;
    }

    private void OnStateChanged(DownloadJob job)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (job.State == DownloadState.Paused && RememberLimiter.IsChecked != true) { job.SpeedLimit = 0; UseLimiter.IsChecked = false; }
            if (job.State != DownloadState.Completed || _completionHandled) return;
            _completionHandled = true;
            Refresh();
            var path = job.Snapshot().FinalPath;
            if (ShowCompleteBox.IsChecked == true)
            {
                new DownloadCompleteWindow(path!) { Owner = Owner }.Show();
                Close();
            }
            else RunCompletionActions();
        }));
    }

    /// <summary>Runs only because the user ticked these boxes on this window (explicit configuration). Untested on real systems.</summary>
    private void RunCompletionActions()
    {
        if (PowerBox.IsChecked == true)
        {
            string flag = PowerAction.SelectedIndex switch { 1 => "/r", 2 => "/h", _ => "/s" };
            string force = ForceBox.IsChecked == true ? " /f" : "";
            string delay = PowerAction.SelectedIndex == 2 ? "" : " /t 30";      // 30 s grace; "shutdown /a" aborts
            Process.Start(new ProcessStartInfo("shutdown", $"{flag}{force}{delay}") { CreateNoWindow = true, UseShellExecute = false });
        }
        if (ExitBox.IsChecked == true || PowerBox.IsChecked == true) Application.Current.Shutdown();
    }
}
