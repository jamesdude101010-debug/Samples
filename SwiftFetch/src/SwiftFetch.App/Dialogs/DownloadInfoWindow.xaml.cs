using System.Windows;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.App.Services;

namespace SwiftFetch.App.Dialogs;

/// <summary>Add-URL step 2: shows what the server reported and lets the user adjust name / folder / category before the real download is created.</summary>
public partial class DownloadInfoWindow : Window
{
    private readonly DownloadInfoViewModel _vm;
    public DownloadInfoOutcome Outcome { get; private set; } = DownloadInfoOutcome.Cancelled;

    public DownloadInfoWindow(DownloadInfoViewModel vm)
    {
        InitializeComponent();
        _vm = vm; DataContext = vm;
        ConnectionsBox.ItemsSource = new[] { 1, 2, 4, 6, 8, 12, 16, 24, 32 };
        InfoPassword.Password = vm.Password;
        Loaded += async (_, _) => await vm.ProbeAsync();      // errors are captured in the view-model (State/Error), never thrown
        Closed += (_, _) => vm.CancelProbe();
    }

    private void InfoPassword_Changed(object sender, RoutedEventArgs e) => _vm.Password = InfoPassword.Password;

    private async void Retry_Click(object sender, RoutedEventArgs e) => await _vm.ProbeAsync();

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = "Select the folder to save the file in", InitialDirectory = System.IO.Directory.Exists(_vm.Directory) ? _vm.Directory : null };
        if (dlg.ShowDialog(this) == true) _vm.Directory = dlg.FolderName;
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await Finish(startNow: true);
    private async void Later_Click(object sender, RoutedEventArgs e) => await Finish(startNow: false);

    private async Task Finish(bool startNow)
    {
        try
        {
            Outcome = await _vm.StartAsync(startNow);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Log.Error("Starting download failed", ex);
            MessageBox.Show(this, ex.Message, "Download File Info", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) { _vm.CancelProbe(); Outcome = DownloadInfoOutcome.Cancelled; }
}
