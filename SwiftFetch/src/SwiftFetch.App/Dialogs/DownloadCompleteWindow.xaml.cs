using System.Diagnostics;
using System.Windows;

namespace SwiftFetch.App.Dialogs;

public partial class DownloadCompleteWindow : Window
{
    private readonly string _path;
    public DownloadCompleteWindow(string path) { InitializeComponent(); _path = path; PathText.Text = path; }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(_path) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, Title); }
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
        => Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{_path}\"") { UseShellExecute = true });
}
