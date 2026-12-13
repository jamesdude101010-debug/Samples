using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PocketPDF.Presentation.ViewModels;

namespace PocketPDF.Desktop.Views;

public partial class HomeView : UserControl
{
    private MainViewModel? _main;

    public HomeView()
    {
        InitializeComponent();
        Loaded += (_, _) => Subscribe();
        Unloaded += (_, _) => Unsubscribe();
    }

    private void Subscribe()
    {
        Unsubscribe();
        _main = (DataContext as HomeViewModel)?.Main;
        if (_main is not null) _main.FocusRecentRequested += OnFocusRecent;
    }

    private void Unsubscribe()
    {
        if (_main is not null) _main.FocusRecentRequested -= OnFocusRecent;
        _main = null;
    }

    private void OnFocusRecent(object? sender, EventArgs e)
    {
        RecentHeader.BringIntoView();
        Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            // Focus the first row, or stay on the section when the list is empty.
            if (_main?.HasRecentItems == true) RecentList.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
        });
    }
}
