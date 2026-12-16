using System.Windows;
using SwiftFetch.App.Core.ViewModels;

namespace SwiftFetch.App.Services;

public sealed class WpfDispatcher : IUiDispatcher
{
    public void Post(Action action)
    {
        var d = Application.Current?.Dispatcher;
        if (d == null) return;
        if (d.CheckAccess()) action(); else d.BeginInvoke(action);
    }
}
