using System.Windows;
using System.IO;
using System.Net.Http;
using SwiftFetch.App.Core.Services;

namespace SwiftFetch.App.Dialogs;

public partial class GrabberWindow : Window
{
    private readonly GrabberService _service;
    private CancellationTokenSource? _crawlCancellation;

    public GrabberWindow(GrabberService service)
    {
        InitializeComponent();
        _service = service;
        Destination.Text = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + @"\Downloads";
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(StartUrl.Text.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            Status.Text = "Enter a valid HTTP or HTTPS start URL.";
            return;
        }
        if (!int.TryParse(Depth.Text, out var depth) || depth < 1 || depth > 10)
        {
            Status.Text = "Link depth must be from 1 to 10.";
            return;
        }
        var project = _service.Add(new GrabberProject
        {
            Name = uri.Host,
            StartUrl = uri.AbsoluteUri,
            Depth = depth,
            FileTypes = FileTypes.Text,
            DestinationDirectory = Destination.Text
        });
        StartButton.IsEnabled = false;
        CancelButton.IsEnabled = true;
        _crawlCancellation = new CancellationTokenSource();
        try
        {
            var progress = new Progress<string>(text => Status.Text = text);
            var count = await _service.CrawlAndQueueAsync(project, progress, _crawlCancellation.Token);
            Status.Text = $"Project '{project.Name}' finished: {count} files were added to the selected queue.";
        }
        catch (OperationCanceledException)
        {
            Status.Text = "The crawl was canceled.";
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or ArgumentException)
        {
            Status.Text = $"Crawl failed: {ex.Message}";
        }
        finally
        {
            _crawlCancellation.Dispose();
            _crawlCancellation = null;
            StartButton.IsEnabled = true;
            CancelButton.IsEnabled = false;
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => _crawlCancellation?.Cancel();
}
