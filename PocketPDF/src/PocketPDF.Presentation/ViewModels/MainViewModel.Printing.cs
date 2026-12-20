using PocketPDF.Presentation.Printing;

namespace PocketPDF.Presentation.ViewModels;

public sealed partial class MainViewModel
{
    private PrintingServices? _printing;
    private bool _printDialogOpen;

    /// <summary>Supplies the printer, job and dialog services. Without them (a build or a test that has no printing) Print stays disabled rather than doing nothing when clicked.</summary>
    public void ConfigurePrinting(PrintingServices? services)
    {
        _printing = services;
        PrintCommand.RaiseCanExecuteChanged();
    }

    public bool PrintingAvailable => _printing is not null;

    private bool CanPrintSelected() => _printing is not null && _pdf is not null && !_printDialogOpen && SelectedTab?.Viewer is { IsReady: true, Handle: not null };

    /// <summary>Opens the print dialog for the document in the selected tab. One dialog at a time; the dialog is modal, so the tab cannot change under it.</summary>
    public async Task PrintSelectedAsync()
    {
        if (!CanPrintSelected() || _printing is null || _pdf is null || SelectedTab is not { Viewer: { } viewer } tab) return;
        if (viewer.Handle is not { } handle) return;
        _printDialogOpen = true; PrintCommand.RaiseCanExecuteChanged();
        PrintViewModel? dialog = null;
        try
        {
            dialog = new PrintViewModel(_pdf, handle, tab.FileName, viewer.PageCount, viewer.CurrentPage, _printing.Printers, _printing.Jobs, _printing.Ui);
            var submitted = await _printing.Host.ShowAsync(dialog);
            if (submitted) Notification = $"Sent \"{tab.FileName}\" to the printer.";
        }
        catch (Exception ex)
        {
            _log.Error("The print dialog failed", ex);
            Notification = "Printing could not be started. The document is unchanged.";
        }
        finally
        {
            dialog?.Dispose();
            _printDialogOpen = false; PrintCommand.RaiseCanExecuteChanged();
        }
    }
}
