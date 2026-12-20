using System.Windows;
using PocketPDF.Presentation.Printing;

namespace PocketPDF.Desktop.Printing;

/// <summary>Shows the print dialog modally over the main window. The dialog is modal because a job belongs to one document, but the window stays responsive (a nested message loop) while printers load and pages are sent.</summary>
public sealed class WpfPrintDialogHost : IPrintDialogHost
{
    public async Task<bool> ShowAsync(PrintViewModel dialog)
    {
        var window = new PrintDialogWindow(dialog) { Owner = System.Windows.Application.Current?.MainWindow };
        var loading = dialog.InitializeAsync();   // continues on the UI thread while the window is open
        window.ShowDialog();
        try { await loading; } catch (OperationCanceledException) { }
        return window.Submitted;
    }
}
