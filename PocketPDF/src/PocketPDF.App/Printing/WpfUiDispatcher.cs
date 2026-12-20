using System.Windows.Threading;
using PocketPDF.Presentation.Printing;

namespace PocketPDF.Desktop.Printing;

/// <summary>Runs actions on the WPF UI thread. The print job thread reports progress from its own STA thread; this is what moves the property updates onto the dispatcher.</summary>
public sealed class WpfUiDispatcher(Dispatcher dispatcher) : IUiDispatcher
{
    public void Post(Action action)
    {
        if (dispatcher.HasShutdownStarted) return;
        dispatcher.BeginInvoke(DispatcherPriority.Background, action);
    }
}
