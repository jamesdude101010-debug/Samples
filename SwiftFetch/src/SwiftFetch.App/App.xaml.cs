using System.Windows;
using SwiftFetch.App.Services;

namespace SwiftFetch.App;

public partial class App : Application
{
    public static AppHost Host { get; set; } = null!;

    /// <summary>
    /// When set (by the UI smoke-test project) this replaces the normal start-up: the callback builds its own isolated host and window,
    /// drives the UI and finally calls <see cref="Application.Shutdown(int)"/>. Production code never sets it.
    /// </summary>
    public static Func<App, Task>? TestStartup { get; set; }
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ThemeManager.Initialize();
        DispatcherUnhandledException += (_, ex) =>
        {
            Log.Error("Unhandled UI exception", ex.Exception);
            MessageBox.Show(ex.Exception.Message + "\n\nDetails were written to:\n" + Log.Path, "Velorin", MessageBoxButton.OK, MessageBoxImage.Error);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) => Log.Error("Unhandled exception", ex.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, ex) => { Log.Error("Unobserved task exception", ex.Exception); ex.SetObserved(); };

        if (TestStartup != null) { _ = RunTestStartupAsync(); return; }

        Log.Info("Starting Velorin");
        Host = AppHost.Create();
        var window = new MainWindow(Host.CreateMainViewModel(new WpfDialogService()));
        MainWindow = window;
        window.Show();
    }

    private async Task RunTestStartupAsync()
    {
        try { await TestStartup!(this); }
        catch (Exception ex) { Log.Error("Test start-up failed", ex); Console.Error.WriteLine(ex); Shutdown(2); }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Pauses running downloads and writes their progress, so the next start can resume them.
        try { Host?.ShutdownAsync().GetAwaiter().GetResult(); } catch (Exception ex) { Log.Error("Shutdown failed", ex); }
        base.OnExit(e);
    }
}
