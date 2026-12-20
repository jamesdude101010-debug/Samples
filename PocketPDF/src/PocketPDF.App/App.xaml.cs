using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using PocketPDF.Application;
using PocketPDF.Application.Launch;
using PocketPDF.Desktop.Diagnostics;
using PocketPDF.Desktop.Printing;
using PocketPDF.Desktop.Services;
using PocketPDF.Presentation.Printing;
using PocketPDF.Presentation.Services;
using PocketPDF.Presentation.ViewModels;
using PocketPDF.Storage;

namespace PocketPDF.Desktop;

/// <summary>Composition root: builds services, handles unexpected errors and shows the main window.</summary>
public partial class App : System.Windows.Application
{
    private FileLog? _log;
    private MainViewModel? _main;
    private MainWindow? _window;
    private Mutex? _instanceMutex;
    private SelfTestOptions? _selfTest;
    private bool _showingError;
    private LaunchCoordinator? _launch;
    private InstanceServer? _instanceServer;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            _startupArgs = e.Args;
            _selfTest = SelfTestOptions.Parse(e.Args);
            // A self-test always uses its own data folder and never touches the user's data.
            var paths = AppDataPaths.Resolve(AppContext.BaseDirectory, _selfTest?.DataFolder);
            if (!AcquireSingleInstance(paths.Root))
            {
                await HandleSecondLaunchAsync(paths.Root);
                return;
            }

            _log = new FileLog(paths.LogFolder);
            RegisterErrorHandlers();

            // Launch requests wait in this coordinator until the window can open documents. The pipe is started now, before the slow parts of startup,
            // so a second launch that arrives meanwhile is queued rather than lost.
            if (_selfTest is null)
            {
                _launch = new LaunchCoordinator(files => _main!.OpenPathsAsync(files), problems => _main!.ReportLaunchProblems(problems), ActivateMainWindow,
                    action => Dispatcher.BeginInvoke(action), _log);
                if (e.Args.Length > 0) _launch.Enqueue(new LaunchRequest(Environment.CurrentDirectory, e.Args));
                _instanceServer = new InstanceServer(InstanceNames.Pipe(paths.Root), _launch, _log);
                _instanceServer.Start();
            }

            var settings = new SettingsService(new JsonSettingsStore(paths, _log), _log);
            var settingsWarning = settings.Load();
            var recent = new RecentFilesService(new JsonRecentFilesStore(paths, _log), settings, _log);
            var recentWarning = recent.Load();

            var theme = new WpfThemeService(this);
            var version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
            // The worker (and PDFium inside it) is started lazily on the first document; with no engine files the tabs say so honestly.
            var pdf = PdfEngineFactory.TryCreate(AppContext.BaseDirectory, _log, out _);
            _main = new MainViewModel(settings, recent, new DocumentInspector(_log), new WpfFilePicker(), new WpfDialogService(),
                new WpfShellService(), theme, _log, new AppEnvironment(version, paths.Root, paths.LogFolder, paths.IsPortable), pdf);

            // Printing talks to Windows only through these three objects. Without a PDF engine there is no document to print, so Print stays disabled.
            if (pdf is not null) _main.ConfigurePrinting(new PrintingServices(new WindowsPrinterService(), new WindowsPrintJobService(_log), new WpfPrintDialogHost(), new WpfUiDispatcher(Dispatcher)));

            _window = new MainWindow(_main, theme, settings.Current);
            MainWindow = _window;

            // The synchronous part applies theme and layout before the window appears.
            var initialize = _main.InitializeAsync([settingsWarning, recentWarning]);
            _window.Show();
            _log.Info($"Started version {version}");

            if (_selfTest is not null)
            {
                var runner = new SelfTestRunner(_selfTest, _window, _main, settings);
                await runner.RunAsync(initialize);
            }
            else
            {
                await initialize;
                _launch?.MarkReady();   // command-line files open after the saved session has been restored
            }
        }
        catch (Exception ex)
        {
            _log?.Error("Startup failed", ex);
            if (_selfTest is null)
                MessageBox.Show($"PocketPDF could not start.\n\n{ex.Message}\n\nCheck that your user account can write to the data folder.",
                    "PocketPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            else _selfTest.WriteCrash(ex);
            Shutdown(1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        _window?.SaveSession();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Close documents and stop the worker, but never let a stuck worker keep the application alive.
        if (_main is not null)
        {
            try { Task.Run(_main.ShutdownAsync).Wait(TimeSpan.FromSeconds(8)); }
            catch (Exception ex) { _log?.Error("Shutting down the PDF engine failed", ex); }
        }
        _launch?.Close();
        _instanceServer?.Dispose();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    /// <summary>One instance per data folder, so two processes cannot overwrite each other's settings.</summary>
    private bool AcquireSingleInstance(string dataFolder)
    {
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceNames.Mutex(dataFolder), out var created);
        return created;
    }

    /// <summary>
    /// Another PocketPDF already owns this data folder. With file paths on the command line they are forwarded to it and confirmed; without, the old message appears.
    /// A failure is shown, never hidden: the files are only reported as sent when the running instance confirmed it received them.
    /// </summary>
    private async Task HandleSecondLaunchAsync(string dataFolder)
    {
        if (_selfTest is not null) { Shutdown(3); return; }
        if (StartupEventArgsHasPaths())
        {
            var result = await InstanceClient.ForwardAsync(InstanceNames.Pipe(dataFolder), new LaunchRequest(Environment.CurrentDirectory, _startupArgs),
                connectDeadline: TimeSpan.FromSeconds(10), replyTimeout: TimeSpan.FromSeconds(5), serverProcessKnown: ForegroundPermission.Allow);
            if (!result.Succeeded)
                MessageBox.Show(result.Message, "PocketPDF", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(result.Succeeded ? 0 : 2);
            return;
        }
        MessageBox.Show("PocketPDF is already running. Switch to the open window.", "PocketPDF", MessageBoxButton.OK, MessageBoxImage.Information);
        Shutdown(0);
    }

    private string[] _startupArgs = [];
    private bool StartupEventArgsHasPaths() => _startupArgs.Length > 0;

    /// <summary>Brings the main window to the front, restoring it if it is minimized.</summary>
    private void ActivateMainWindow()
    {
        if (_window is not { IsLoaded: true } window) return;
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
        window.Topmost = true; window.Topmost = false;   // the usual way to make Windows raise the window when Activate alone only flashes the taskbar
        window.Focus();
    }

    private void RegisterErrorHandlers()
    {
        DispatcherUnhandledException += OnDispatcherException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            _log?.Error("Fatal error", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _log?.Error("Background task failed", args.Exception);
            args.SetObserved();
        };
    }

    private void OnDispatcherException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _log?.Error("Unhandled UI error", e.Exception);
        e.Handled = true;
        if (_selfTest is not null)
        {
            _selfTest.UnhandledErrors.Add(e.Exception.ToString());
            return;
        }
        // Before the window exists there is nothing to continue with.
        if (_window is null || !_window.IsLoaded)
        {
            MessageBox.Show($"PocketPDF could not start.\n\n{e.Exception.Message}", "PocketPDF", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        // A repeating layout error must not open a stack of dialogs.
        if (_showingError) return;
        _showingError = true;
        MessageBox.Show(_window, "An unexpected error occurred. If PocketPDF behaves oddly, close and reopen it. Details were written to the log folder.",
            "PocketPDF", MessageBoxButton.OK, MessageBoxImage.Warning);
        _showingError = false;
    }
}
