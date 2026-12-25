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
    /// Follows the Windows app theme at startup: Fluent controls plus the matching brand palette.
    private void ApplyTheme()
    {
        var dark = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
#pragma warning disable WPF0001
        ThemeMode = dark ? System.Windows.ThemeMode.Dark : System.Windows.ThemeMode.Light;
#pragma warning restore WPF0001
        if (!dark) return;
        foreach (var (key, hex) in new[] { ("Accent", "#818CF8"), ("Chrome", "#17171D"), ("Panel", "#202028"), ("Text", "#ECECF2"),
            ("MutedText", "#A1A1AD"), ("Error", "#FCA5A5"), ("RowAlt", "#25252E"), ("Selection", "#363469"), ("Hover", "#2C2C38"), ("Pressed", "#383848") })
            Resources[key + "Brush"] = new System.Windows.Media.SolidColorBrush((System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
        Resources["BorderBrushSoft"] = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x34, 0x34, 0x40));
    }


    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplyTheme();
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
