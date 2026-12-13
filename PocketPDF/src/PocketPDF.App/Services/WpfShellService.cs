using System.Windows;
using PocketPDF.Platform.Windows;
using PocketPDF.Presentation.Services;

namespace PocketPDF.Desktop.Services;

public sealed class WpfShellService : IShellService
{
    public void ShowInFolder(string filePath) => ExplorerLauncher.ShowInFolder(filePath);
    public void OpenFolder(string folderPath) => ExplorerLauncher.OpenFolder(folderPath);
    public void CopyText(string text) => Clipboard.SetText(text);
}
