using System.Windows;
using SwiftFetch.App.Services;

namespace SwiftFetch.App;

public partial class App : Application
{
    public static AppHost Host { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show(ex.Exception.Message, "SwiftFetch", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };
        Host = AppHost.Create();
        var window = new MainWindow(Host.CreateMainViewModel(new WpfDialogService()));
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Pauses running downloads and writes their progress, so the next start can resume them.
        try { Host?.ShutdownAsync().GetAwaiter().GetResult(); } catch { }
        base.OnExit(e);
    }
}
