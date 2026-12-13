using Microsoft.Win32;
using PocketPDF.Presentation.Services;

namespace PocketPDF.Desktop.Services;

public sealed class WpfFilePicker : IFilePicker
{
    public IReadOnlyList<string> PickPdfFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open PDF files",
            Filter = "PDF files (*.pdf)|*.pdf",
            Multiselect = true,
            CheckFileExists = true,
        };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileNames : [];
    }
}
