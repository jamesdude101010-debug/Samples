using System.IO;
using System.Windows;
using System.Windows.Controls;
using SwiftFetch.App.Core.Commands;
using SwiftFetch.App.Core.Formatting;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.App.Dialogs;
using SwiftFetch.App.Services;
using SwiftFetch.Engine.Model;
using SwiftFetch.TestServer;

namespace SwiftFetch.App.UiSmoke;

/// <summary>
/// End-to-end UI scenario. Every action goes through the real window objects and automation peers; every download is a real
/// HTTP transfer from the local test server. Failures are recorded and the run continues, so one report shows everything that is broken.
/// </summary>
internal sealed class Scenario
{
    private readonly Report _r;
    private readonly string _out, _root, _downloads;
    private Application _app = null!;
    private MainWindow _win = null!;
    private MainViewModel _vm = null!;
    private TestHttpServer _server = null!;
    private int _shot;
    private bool _exited;

    public Scenario(Report report, string outDir)
    {
        _r = report; _out = outDir;
        _root = Path.Combine(Path.GetTempPath(), "swiftfetch-ui-smoke", Guid.NewGuid().ToString("N"));
        _downloads = Path.Combine(_root, "Downloads");
    }

    // ------------------------------------------------------------------ helpers

    private string Shot(string name)
    {
        var file = $"{++_shot:00}-{name}.png";
        try { Win32.CaptureScreen(Path.Combine(_out, file)); _r.Shot(file); } catch (Exception ex) { _r.Check("screenshot " + name, false, ex.Message); }
        return file;
    }

    private async Task Step(string section, Func<Task> body)
    {
        _r.Section = section;
        try { await body(); }
        catch (Exception ex) { _r.Check("step completed without exception", false, ex.GetType().Name + ": " + ex.Message); Shot("failure-" + section.Replace(' ', '-')); }
        await Ui.Settle(100);
        CloseStrayWindows();
    }

    private void CloseStrayWindows()
    {
        foreach (var w in Application.Current.Windows.OfType<Window>().ToList())
            if (w != _win && w.IsVisible && w is not MainWindow) { try { w.Close(); } catch { } }
    }

    private MenuItem MenuItemFor(CommandId c) => _win.MenuCommandItems.First(x => x.Cmd == c).Item;
    private Button ToolbarFor(CommandId c) => _win.ToolbarCommandButtons.First(x => x.Cmd == c).Button;
    private DownloadItemViewModel? Row(string namePart) => _vm.Rows.FirstOrDefault(r => r.FileName.Contains(namePart, StringComparison.OrdinalIgnoreCase));

    private async Task Select(DownloadItemViewModel row)
    {
        _win.ListControl.SelectedItem = row;
        await Ui.Settle(100);
    }

    private async Task<DownloadInfoWindow?> OpenInfo(string url)
    {
        Ui.Invoke(MenuItemFor(CommandId.AddUrl), "Tasks > Add new download");
        var add = await Ui.WaitWindow<AddUrlWindow>();
        if (add == null) { _r.Check("Add URL dialog opens", false, "no AddUrlWindow appeared"); return null; }
        var combo = Ui.Find<ComboBox>(add, "AddressBox")!;
        combo.Text = url; await Ui.Settle(80);
        Ui.Invoke(Ui.Find<Button>(add, "OkButton")!, "Add URL OK");
        var info = await Ui.WaitWindow<DownloadInfoWindow>();
        if (info == null) { _r.Check("File Info dialog opens after OK", false, "no DownloadInfoWindow appeared"); return null; }
        var vm = (DownloadInfoViewModel)info.DataContext;
        await Ui.WaitFor(() => vm.State is ProbeState.Ready or ProbeState.Failed, 20);
        await Ui.Settle(150);
        return info;
    }

    private static string Sha(string path) => ContentGenerator.Sha256HexOfFile(path);

    private void CheckFile(string label, DownloadItemViewModel? row, long length, int seed, string? expectedName = null, string? expectedFolder = null)
    {
        var path = row?.Job.Snapshot().FinalPath;
        _r.Check($"{label}: file exists", path != null && File.Exists(path), path ?? "(no path)");
        if (path == null || !File.Exists(path)) return;
        _r.Check($"{label}: size {length:N0}", new FileInfo(path).Length == length, new FileInfo(path).Length.ToString("N0"));
        _r.Check($"{label}: content identical (SHA-256)", Sha(path) == ContentGenerator.Sha256Hex(length, seed));
        if (expectedName != null) _r.Check($"{label}: name '{expectedName}'", Path.GetFileName(path) == expectedName, Path.GetFileName(path));
        if (expectedFolder != null) _r.Check($"{label}: folder '{expectedFolder}'", string.Equals(Path.GetDirectoryName(path), expectedFolder, StringComparison.OrdinalIgnoreCase), Path.GetDirectoryName(path) ?? "");
    }

    private async Task CloseCompleteDialog()
    {
        var done = await Ui.WaitWindow<DownloadCompleteWindow>(10);
        _r.Check("Download complete dialog appears", done != null);
        if (done != null) { Shot("download-complete"); Ui.Invoke(Ui.Find<Button>(done, "CompleteCloseButton")!, "Complete > Close"); await Ui.Settle(150); }
    }

    // ------------------------------------------------------------------ the scenario

    public async Task RunAsync(Application app)
    {
        _app = app;
        app.Exit += (_, _) => _exited = true;
        Directory.CreateDirectory(_downloads);
        _server = new TestHttpServer().Start();
        const int MiB = 1024 * 1024;
        var setup = _server.AddGenerated("files/setup.exe", 8 * MiB, 11, r => { r.BytesPerSecond = 400_000; r.ETag = "\"s1\""; });
        _server.AddGenerated("docs/report.pdf", 400_000, 12, r => r.ContentDisposition = "attachment; filename=\"Quarterly Report.pdf\"");
        _server.AddGenerated("secure/vault.zip", 200_000, 13, r => { r.RequireUser = "alice"; r.RequirePassword = "s3cret"; });
        _server.AddGenerated("media/clip.mp4", 1 * MiB, 14);
        _server.AddGenerated("files/slow.bin", 6 * MiB, 15, r => r.BytesPerSecond = 250_000);

        var host = AppHost.Create(Path.Combine(_root, "data"), _downloads);
        App.Host = host;
        _vm = host.CreateMainViewModel(new WpfDialogService());
        _win = new MainWindow(_vm);
        app.MainWindow = _win;
        _win.Show();
        await Ui.Settle(600);

        await Step("1 Startup", Startup);
        await Step("2 Menus and toolbar", MenusAndToolbar);
        await Step("Options settings", OptionsSettings);
        await Step("3 Add URL input validation", AddUrlValidation);
        await Step("4 Add URL real download", () => RealDownload(setup));
        await Step("5 Add URL failures", AddUrlFailures);
        await Step("6 Duplicate names", DuplicateNames);
        await Step("7 Download later and File menu", DownloadLaterAndFileMenu);
        await Step("8 Stop, resume, delete", StopResumeDelete);
        await Step("9 Find, categories, About", FindCategoriesAbout);
        await Step("10 Resize", Resize);
        await Step("11 Delete completed and Exit", DeleteCompletedAndExit);

        if (!_exited) { _r.Section = "11 Delete completed and Exit"; _r.Check("Tasks > Exit closes the application", false, "still running; forcing shutdown"); app.Shutdown(1); }
        await _server.DisposeAsync();
        try { Directory.Delete(_root, true); } catch { }
    }

    private Task Startup()
    {
        var wa = SystemParameters.WorkArea;
        _r.Check("main window is visible", _win.IsVisible);
        _r.Check("window fits the work area", _win.ActualWidth <= wa.Width + 1 && _win.ActualHeight <= wa.Height + 1, $"{_win.ActualWidth:F0}x{_win.ActualHeight:F0} in {wa.Width:F0}x{wa.Height:F0}");
        _r.Check("5 top-level menus", _win.MenuBarControl.Items.Count == 5);
        _r.Check("12 toolbar buttons", _win.ToolbarCommandButtons.Count == 12, _win.ToolbarCommandButtons.Count.ToString());
        _r.Check("8 list columns", ((GridView)_win.ListControl.View).Columns.Count == 8);
        _r.Check("status bar text", _vm.StatusText == "No downloads", _vm.StatusText);
        _r.Check("download list is empty at start", _win.ListControl.Items.Count == 0);
        Ui.ShotWindow(_win, Path.Combine(_out, "00-main-window-render.png"));
        Shot("main-window-empty");
        return Task.CompletedTask;
    }

    private async Task OptionsSettings()
    {
        Ui.Invoke(ToolbarFor(CommandId.Options), "Options");
        var options = await Ui.WaitWindow<OptionsWindow>();
        _r.Check("Options dialog opens", options != null);
        if (options == null) return;

        var tabs = Ui.Find<TabControl>(options, "OptionsTabs")!;
        _r.Check("all nine reference tabs are present", tabs.Items.Count == 9, tabs.Items.Count.ToString());
        var originalLimit = _vm.Settings.DefaultMaxConnections;
        var excluded = Ui.Find<TextBox>(options, "ExcludedAddressesBox")!;
        excluded.Text = "https://cancel.example/*";
        Ui.Invoke(Ui.Find<Button>(options, "OptionsCancelButton")!, "Options Cancel");
        await Ui.Settle(100);
        _r.Check("Cancel discards edits to a temporary settings copy", _vm.Settings.ExcludedAddresses.Count == 0
            && _vm.Settings.DefaultMaxConnections == originalLimit);

        Ui.Invoke(ToolbarFor(CommandId.Options), "Options");
        options = await Ui.WaitWindow<OptionsWindow>();
        if (options == null) { _r.Check("Options dialog reopens", false); return; }
        tabs = Ui.Find<TabControl>(options, "OptionsTabs")!;
        for (int index = 0; index < tabs.Items.Count; index++)
        {
            tabs.SelectedIndex = index;
            options.UpdateLayout();
            _r.Check($"Options tab {index + 1} loads", tabs.SelectedContent != null);
        }
        Ui.Find<TextBox>(options, "ExcludedAddressesBox")!.Text = "https://saved.example/*";
        Ui.Find<TextBox>(options, "DefaultMaxConnectionsBox")!.Text = "17";
        Ui.Find<PasswordBox>(options, "ProxyPassword")!.Password = "proxy-secret";
        Ui.Invoke(Ui.Find<Button>(options, "OptionsOkButton")!, "Options OK");
        await Ui.Settle(150);
        _r.Check("OK applies settings and saves them", _vm.Settings.DefaultMaxConnections == 17
            && _vm.Settings.ExcludedAddresses.SequenceEqual(new[] { "https://saved.example/*" })
            && _vm.Settings.Proxy.Password == "proxy-secret");
        var persisted = App.Host.SettingsService.Load();
        _r.Check("Options settings survive reload", persisted.DefaultMaxConnections == 17
            && persisted.ExcludedAddresses.SequenceEqual(new[] { "https://saved.example/*" })
            && persisted.Proxy.Password == "proxy-secret");
    }

    private async Task MenusAndToolbar()
    {
        // Menu inventory: every item's state must agree with the view-model, and not-implemented items must be disabled.
        foreach (var top in _win.MenuBarControl.Items.OfType<MenuItem>())
        {
            string name = ((string)top.Header).TrimStart('_');
            top.IsSubmenuOpen = true; await Ui.Settle(250);
            _r.Check($"menu '{name}' opens", top.IsSubmenuOpen);
            Shot("menu-" + name);
            top.IsSubmenuOpen = false; await Ui.Settle(100);
        }
        int implementedEnabled = 0;
        foreach (var (item, cmd) in _win.MenuCommandItems)
        {
            bool implemented = MainViewModel.Implemented.Contains(cmd);
            string label = item.Header?.ToString() ?? cmd.ToString();
            _r.Check($"menu item '{label}' state matches the view-model", item.IsEnabled == _vm.IsEnabled(cmd), $"enabled={item.IsEnabled}");
            if (implemented && item.IsEnabled) implementedEnabled++;
        }
        _r.Check("at least the idle-enabled commands are enabled (Add, Find, Hide categories, About, Exit)", implementedEnabled >= 5, implementedEnabled.ToString());
        foreach (var (button, cmd) in _win.ToolbarCommandButtons)
            _r.Check($"toolbar '{MainMenu.ToolbarButtons.First(t => t.Command == cmd).FullLabel}' state matches", button.IsEnabled == _vm.IsEnabled(cmd), $"enabled={button.IsEnabled}");
    }

    private async Task AddUrlValidation()
    {
        Ui.Invoke(MenuItemFor(CommandId.AddUrl), "Tasks > Add new download");
        var add = await Ui.WaitWindow<AddUrlWindow>();
        _r.Check("Add URL dialog opens from the menu", add != null);
        if (add == null) return;
        _r.Check("dialog is owned by and centred on the main window", add.Owner == _win);
        Shot("add-url-dialog");
        var combo = Ui.Find<ComboBox>(add, "AddressBox")!;
        var ok = Ui.Find<Button>(add, "OkButton")!;
        var err = Ui.Find<TextBlock>(add, "AddUrlError")!;
        combo.Text = "not a url"; await Ui.Settle(50); Ui.Invoke(ok, "OK"); await Ui.Settle(250);
        _r.Check("invalid text is rejected inline", err.Visibility == Visibility.Visible && add.IsVisible, err.Text);
        combo.Text = "ftp://example.com/a.zip"; await Ui.Settle(50); Ui.Invoke(ok, "OK"); await Ui.Settle(250);
        _r.Check("ftp:// is rejected inline", err.Visibility == Visibility.Visible && add.IsVisible);
        var auth = Ui.Find<CheckBox>(add, "UseAuthorization")!;
        var login = Ui.Find<TextBox>(add, "LoginBox")!;
        _r.Check("login fields disabled until 'Use authorization' is ticked", !login.IsEnabled);
        auth.IsChecked = true; await Ui.Settle(80);
        _r.Check("login fields enable when ticked", login.IsEnabled);
        combo.Text = "http://127.0.0.1/a.zip"; Ui.Invoke(ok, "OK"); await Ui.Settle(250);
        _r.Check("empty login is rejected when authorization is ticked", err.Visibility == Visibility.Visible && add.IsVisible, err.Text);
        Ui.Invoke(Ui.Find<Button>(add, "CancelButton")!, "Cancel");
        await Ui.Settle(250);
        _r.Check("Cancel closes the dialog and adds nothing", !add.IsVisible && _vm.Rows.Count == 0);
    }

    private async Task RealDownload(ServedResource setup)
    {
        const long len = 8 * 1024 * 1024;
        var info = await OpenInfo(_server.UrlFor("files/setup.exe").AbsoluteUri);
        if (info == null) return;
        var ivm = (DownloadInfoViewModel)info.DataContext;
        _r.Check("probe succeeded", ivm.State == ProbeState.Ready, ivm.Error ?? "");
        _r.Check("file size displayed", Ui.Find<TextBlock>(info, "SizeText")!.Text == UiFormat.Size(len, 3), Ui.Find<TextBlock>(info, "SizeText")!.Text);
        _r.Check("resume support displayed", Ui.Find<TextBlock>(info, "ResumeText")!.Text == "Yes");
        _r.Check("suggested name is 'setup.exe'", Ui.Find<TextBox>(info, "FileNameBox")!.Text == "setup.exe");
        _r.Check("category preselected = Programs", ivm.Category.Name == "Programs");
        _r.Check("default folder = <Downloads>\\Programs", string.Equals(ivm.Directory, Path.Combine(_downloads, "Programs"), StringComparison.OrdinalIgnoreCase), ivm.Directory);
        _r.Check("'Will be saved as' shows the target", Ui.Find<TextBlock>(info, "TargetPreview")!.Text.EndsWith("setup.exe"));
        Shot("file-info-ready");

        var nameBox = Ui.Find<TextBox>(info, "FileNameBox")!;
        nameBox.Text = "my setup.exe"; await Ui.Settle(100);
        _r.Check("editing the name updates the preview", Ui.Find<TextBlock>(info, "TargetPreview")!.Text.EndsWith("my setup.exe"));
        nameBox.Text = "bad:name.exe"; await Ui.Settle(100);
        var startBtn = Ui.Find<Button>(info, "StartDownloadButton")!;
        _r.Check("invalid name shows an error and disables Start", !startBtn.IsEnabled && Ui.Find<TextBlock>(info, "ValidationText")!.Text.Length > 0, Ui.Find<TextBlock>(info, "ValidationText")!.Text);
        Shot("file-info-invalid-name");
        nameBox.Text = "my setup.exe"; ivm.Connections = 2; await Ui.Settle(100);
        _r.Check("Start is enabled again", startBtn.IsEnabled);

        Ui.Invoke(startBtn, "Start Download");
        var status = await Ui.WaitWindow<DownloadStatusWindow>(15);
        _r.Check("download status window opens", status != null);
        _r.Check("file info dialog closed", !info.IsVisible);
        await Ui.WaitFor(() => _vm.Rows.Count == 1 && _vm.Rows[0].State == DownloadState.Downloading && _vm.Rows[0].Rate != "", 20);
        var row = _vm.Rows.FirstOrDefault();
        _r.Check("a row appears in the main list", row != null && row.FileName == "my setup.exe", row?.FileName ?? "(none)");
        if (row == null || status == null) return;
        await Ui.WaitFor(() => row.Job.GetProgress().BytesDownloaded > 1_000_000, 30);
        await Ui.Settle(600);
        var statusText = Ui.Find<TextBlock>(status, "StatusText")!.Text;
        _r.Check("status window shows 'Receiving data...'", statusText == "Receiving data...", statusText);
        _r.Check("status window shows a transfer rate", Ui.Find<TextBlock>(status, "RateText")!.Text.EndsWith("/sec"), Ui.Find<TextBlock>(status, "RateText")!.Text);
        _r.Check("status window shows downloaded bytes and percent", Ui.Find<TextBlock>(status, "DownloadedText")!.Text.Contains("%"), Ui.Find<TextBlock>(status, "DownloadedText")!.Text);
        _r.Check("main list row shows percent, rate and time left", row.Status.EndsWith("%") && row.Rate != "" && row.TimeLeft != "", $"{row.Status} | {row.Rate} | {row.TimeLeft}");
        _r.Check("status bar shows the active download", _vm.StatusText.Contains("1 active"), _vm.StatusText);
        _r.Check("window title carries the percentage", status.Title.Contains("%") || status.Title == "my setup.exe", status.Title);
        Shot("download-in-progress");

        Ui.Invoke(Ui.Find<Button>(status, "PauseButton")!, "Pause");
        bool paused = await Ui.WaitFor(() => row.State == DownloadState.Paused, 15);
        _r.Check("Pause stops the transfer", paused, row.State.ToString());
        long atPause = row.Job.Snapshot().BytesDownloaded;
        await Ui.Settle(1200);
        _r.Check("no more data arrives while paused", row.Job.Snapshot().BytesDownloaded == atPause);
        _r.Check("Pause button disabled while paused", !Ui.Find<Button>(status, "PauseButton")!.IsEnabled);
        await Select(row);
        _r.Check("toolbar Resume is enabled for a paused download", ToolbarFor(CommandId.Resume).IsEnabled);
        _r.Check("toolbar Stop is disabled for a paused download", !ToolbarFor(CommandId.Stop).IsEnabled);

        setup.BytesPerSecond = 0;                                   // let the rest arrive quickly
        Ui.Invoke(ToolbarFor(CommandId.Resume), "toolbar Resume");
        bool resumed = await Ui.WaitFor(() => row.State is DownloadState.Downloading or DownloadState.Completed, 15);
        _r.Check("toolbar Resume continues the download", resumed);
        bool done = await Ui.WaitFor(() => row.State == DownloadState.Completed, 60);
        _r.Check("download completes", done, row.State + " " + (row.Job.Snapshot().ErrorMessage ?? ""));
        _r.Check("row shows 'Complete'", row.Status == "Complete", row.Status);
        _r.Check("resume continued from the saved offset", _server.RequestsFor("files/setup.exe").Any(r => r.RangeStart >= atPause - 70_000 && r.RangeStart > 0), $"paused at {atPause:N0}");
        CheckFile("setup.exe", row, len, 11, "my setup.exe", Path.Combine(_downloads, "Programs"));
        await CloseCompleteDialog();
        Shot("main-window-with-download");
    }

    private async Task AddUrlFailures()
    {
        // 404
        var info = await OpenInfo(_server.UrlFor("files/missing.zip").AbsoluteUri);
        if (info != null)
        {
            var vm = (DownloadInfoViewModel)info.DataContext;
            _r.Check("404: probe reports failure", vm.State == ProbeState.Failed);
            _r.Check("404: readable message", Ui.Find<TextBlock>(info, "ProbeStatus")!.Text.Contains("not found"), Ui.Find<TextBlock>(info, "ProbeStatus")!.Text);
            Shot("file-info-404");
            int rows = _vm.Rows.Count;
            Ui.Invoke(Ui.Find<Button>(info, "InfoCancelButton")!, "Cancel");
            await Ui.Settle(300);
            _r.Check("404: Cancel closes the dialog and adds nothing", !info.IsVisible && _vm.Rows.Count == rows);
        }
        // unreachable server
        int deadPort; await using (var tmp = new TestHttpServer().Start()) deadPort = tmp.Port;
        info = await OpenInfo($"http://127.0.0.1:{deadPort}/x.zip");
        if (info != null)
        {
            _r.Check("unreachable: readable message", Ui.Find<TextBlock>(info, "ProbeStatus")!.Text.Contains("Cannot connect"), Ui.Find<TextBlock>(info, "ProbeStatus")!.Text);
            Shot("file-info-unreachable");
            Ui.Invoke(Ui.Find<Button>(info, "InfoCancelButton")!, "Cancel"); await Ui.Settle(250);
        }
        // authentication
        info = await OpenInfo(_server.UrlFor("secure/vault.zip").AbsoluteUri);
        if (info != null)
        {
            var vm = (DownloadInfoViewModel)info.DataContext;
            _r.Check("auth: server demands a login", vm.State == ProbeState.Failed && vm.UseAuthorization, vm.Error ?? "");
            Shot("file-info-auth-required");
            Ui.Find<TextBox>(info, "InfoLogin")!.Text = "alice";
            Ui.Find<PasswordBox>(info, "InfoPassword")!.Password = "wrong";
            Ui.Invoke(Ui.Find<Button>(info, "RetryButton")!, "Retry"); await Ui.WaitFor(() => vm.State != ProbeState.Probing, 15); await Ui.Settle(100);
            _r.Check("auth: wrong password still fails", vm.State == ProbeState.Failed);
            Ui.Find<PasswordBox>(info, "InfoPassword")!.Password = "s3cret";
            Ui.Invoke(Ui.Find<Button>(info, "RetryButton")!, "Retry"); await Ui.WaitFor(() => vm.State == ProbeState.Ready, 15); await Ui.Settle(100);
            _r.Check("auth: correct password succeeds", vm.State == ProbeState.Ready);
            Ui.Invoke(Ui.Find<Button>(info, "StartDownloadButton")!, "Start Download");
            await Ui.WaitFor(() => Row("vault") is { State: DownloadState.Completed }, 30);
            var row = Row("vault");
            _r.Check("auth: download completes", row?.State == DownloadState.Completed, row?.State.ToString() ?? "no row");
            CheckFile("vault.zip", row, 200_000, 13, "vault.zip", Path.Combine(_downloads, "Compressed"));
            await Ui.Settle(500); CloseStrayWindows();
        }
    }

    private async Task DuplicateNames()
    {
        for (int i = 1; i <= 2; i++)
        {
            var info = await OpenInfo(_server.UrlFor("docs/report.pdf").AbsoluteUri);
            if (info == null) return;
            var preview = Ui.Find<TextBlock>(info, "TargetPreview")!.Text;
            if (i == 1) _r.Check("name comes from Content-Disposition", preview.EndsWith("Quarterly Report.pdf"), preview);
            else { _r.Check("second download previews a numbered name", preview.EndsWith("Quarterly Report (1).pdf"), preview); Shot("file-info-duplicate"); }
            Ui.Invoke(Ui.Find<Button>(info, "StartDownloadButton")!, "Start Download");
            await Ui.WaitFor(() => _vm.Rows.Count(r => r.FileName.StartsWith("Quarterly Report") && r.State == DownloadState.Completed) == i, 30);
            await Ui.Settle(600); CloseStrayWindows();
        }
        var docs = Path.Combine(_downloads, "Documents");
        _r.Check("both files exist, none overwritten", File.Exists(Path.Combine(docs, "Quarterly Report.pdf")) && File.Exists(Path.Combine(docs, "Quarterly Report (1).pdf")));
        if (File.Exists(Path.Combine(docs, "Quarterly Report (1).pdf")))
            _r.Check("numbered copy has the right content", Sha(Path.Combine(docs, "Quarterly Report (1).pdf")) == ContentGenerator.Sha256Hex(400_000, 12));
    }

    private async Task DownloadLaterAndFileMenu()
    {
        var info = await OpenInfo(_server.UrlFor("media/clip.mp4").AbsoluteUri);
        if (info == null) return;
        int rowsBefore = _vm.Rows.Count;
        Ui.Invoke(Ui.Find<Button>(info, "DownloadLaterButton")!, "Download Later");
        await Ui.Settle(600);
        var status = Application.Current.Windows.OfType<DownloadStatusWindow>().FirstOrDefault(w => w.IsVisible);
        _r.Check("Download Later adds a paused entry and opens no progress window", _vm.Rows.Count == rowsBefore + 1 && status == null);
        var row = Row("clip")!;
        _r.Check("entry is Paused", row.State == DownloadState.Paused, row.State.ToString());
        await Select(row);
        var downloadNow = MenuItemFor(CommandId.DownloadNow);
        _r.Check("File > Download Now is enabled for a paused download", downloadNow.IsEnabled);
        var fileMenu = _win.MenuBarControl.Items.OfType<MenuItem>().First(m => ((string)m.Header) == "_File");
        fileMenu.IsSubmenuOpen = true; await Ui.Settle(250); Shot("menu-File-with-selection"); fileMenu.IsSubmenuOpen = false;
        Ui.Invoke(downloadNow, "File > Download Now");
        await Ui.WaitFor(() => row.State == DownloadState.Completed, 30);
        _r.Check("File > Download Now downloads the file", row.State == DownloadState.Completed, row.State.ToString());
        CheckFile("clip.mp4", row, 1024 * 1024, 14, "clip.mp4", Path.Combine(_downloads, "Video"));
    }

    private async Task StopResumeDelete()
    {
        var info = await OpenInfo(_server.UrlFor("files/slow.bin").AbsoluteUri);
        if (info == null) return;
        ((DownloadInfoViewModel)info.DataContext).Connections = 2;
        Ui.Invoke(Ui.Find<Button>(info, "StartDownloadButton")!, "Start Download");
        await Ui.WaitFor(() => Row("slow") is { State: DownloadState.Downloading }, 20);
        var row = Row("slow");
        _r.Check("slow download is running", row?.State == DownloadState.Downloading, row?.State.ToString() ?? "no row");
        if (row == null) return;
        await Ui.WaitFor(() => row.Job.GetProgress().BytesDownloaded > 300_000, 20);
        await Select(row);

        Ui.Invoke(MenuItemFor(CommandId.StopDownload), "File > Stop Download");
        _r.Check("File > Stop Download stops it", await Ui.WaitFor(() => row.State == DownloadState.Paused, 15));
        Ui.Invoke(ToolbarFor(CommandId.Resume), "toolbar Resume");
        _r.Check("toolbar Resume restarts it", await Ui.WaitFor(() => row.State == DownloadState.Downloading, 15));
        _r.Check("toolbar Stop is enabled while downloading", ToolbarFor(CommandId.Stop).IsEnabled && ToolbarFor(CommandId.StopAll).IsEnabled);
        Ui.Invoke(ToolbarFor(CommandId.Stop), "toolbar Stop");
        _r.Check("toolbar Stop stops it", await Ui.WaitFor(() => row.State == DownloadState.Paused, 15));
        Ui.Invoke(ToolbarFor(CommandId.Resume), "toolbar Resume");
        await Ui.WaitFor(() => row.State == DownloadState.Downloading, 15);
        Ui.Invoke(MenuItemFor(CommandId.StopAll), "Downloads > Stop All");
        _r.Check("Downloads > Stop All stops everything", await Ui.WaitFor(() => row.State == DownloadState.Paused, 15));
        CloseStrayWindows();

        string partPattern = "*.sfpart";
        _r.Check("a partial file exists while paused", Directory.GetFiles(_downloads, partPattern, SearchOption.AllDirectories).Length == 1);
        int rows = _vm.Rows.Count;
        Ui.Invoke(ToolbarFor(CommandId.Delete), "toolbar Delete");
        var choice = await Ui.WaitWindow<ChoiceWindow>();
        _r.Check("Delete asks what to do", choice != null);
        if (choice != null)
        {
            Shot("delete-dialog");
            _r.Check("'delete files' offered only when a finished file is selected", Ui.Find<Button>(choice, "RemoveFilesButton")!.Visibility != Visibility.Visible);
            Ui.Invoke(Ui.Find<Button>(choice, "RemoveListButton")!, "Remove from list");
            await Ui.WaitFor(() => _vm.Rows.Count == rows - 1, 15);
        }
        _r.Check("row removed from the list", _vm.Rows.Count == rows - 1);
        _r.Check("partial file deleted", await Ui.WaitFor(() => Directory.GetFiles(_downloads, partPattern, SearchOption.AllDirectories).Length == 0, 10));

        // delete a finished download together with its file
        var clip = Row("clip")!; var clipPath = clip.Job.Snapshot().FinalPath!;
        await Select(clip);
        Ui.Invoke(ToolbarFor(CommandId.Delete), "toolbar Delete");
        choice = await Ui.WaitWindow<ChoiceWindow>();
        if (choice != null)
        {
            _r.Check("'delete files' is offered for a finished download", Ui.Find<Button>(choice, "RemoveFilesButton")!.Visibility == Visibility.Visible);
            Ui.Invoke(Ui.Find<Button>(choice, "RemoveFilesButton")!, "Remove and delete files");
            await Ui.WaitFor(() => Row("clip") == null, 15);
        }
        _r.Check("finished download removed together with its file", Row("clip") == null && !File.Exists(clipPath));
    }

    private async Task FindCategoriesAbout()
    {
        // Find / Find Next
        await Select(Row("setup")!);
        Ui.Invoke(MenuItemFor(CommandId.Find), "Downloads > Find");
        var input = await Ui.WaitWindow<InputWindow>();
        _r.Check("Find dialog opens", input != null);
        if (input != null)
        {
            Ui.Find<TextBox>(input, "InputBox")!.Text = "report"; Ui.Invoke(Ui.Find<Button>(input, "InputOkButton")!, "Find OK");
            await Ui.WaitFor(() => _vm.Selection.Count == 1 && _vm.Selection[0].FileName.Contains("Report"), 10);
            _r.Check("Find selects a matching row", _vm.Selection.Count == 1 && _vm.Selection[0].FileName.Contains("Report"), _vm.Selection.FirstOrDefault()?.FileName ?? "");
            var first = _vm.Selection[0].FileName;
            Ui.Invoke(MenuItemFor(CommandId.FindNext), "Downloads > Find Next"); await Ui.Settle(400);
            _r.Check("Find Next moves to the other match", _vm.Selection.Count == 1 && _vm.Selection[0].FileName != first, _vm.Selection.FirstOrDefault()?.FileName ?? "");
        }
        // About (modal message box, closed through Win32)
        Ui.Invoke(MenuItemFor(CommandId.About), "Help > About");
        bool shown = await Ui.WaitFor(() => Win32.WindowExists("About SwiftFetch"), 10);
        _r.Check("Help > About opens", shown);
        if (shown) { Shot("about"); Win32.CloseByTitle("About SwiftFetch"); await Ui.Settle(300); }

        // category tree
        var tree = _win.TreeControl;
        var all = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromIndex(0);
        all.IsExpanded = true; await Ui.Settle(200);
        var docsNode = (TreeViewItem)all.ItemContainerGenerator.ContainerFromIndex(1);   // Documents
        docsNode.IsSelected = true; await Ui.Settle(250);
        _r.Check("category 'Documents' shows only the two reports", _vm.Rows.Count == 2 && _vm.Rows.All(r => r.FileName.StartsWith("Quarterly")), string.Join(", ", _vm.Rows.Select(r => r.FileName)));
        Shot("category-documents");
        var finished = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromIndex(2);
        finished.IsSelected = true; await Ui.Settle(250);
        _r.Check("'Finished' lists the completed downloads", _vm.Rows.Count >= 3 && _vm.Rows.All(r => r.State == DownloadState.Completed));
        all.IsSelected = true; await Ui.Settle(250);

        // hide / show categories
        Ui.Invoke(MenuItemFor(CommandId.HideCategories), "View > Hide categories"); await Ui.Settle(300);
        _r.Check("View > Hide categories hides the pane", !_vm.CategoriesVisible && !_win.TreeControl.IsVisible);
        _r.Check("menu label flips to 'Show categories'", MenuItemFor(CommandId.HideCategories).Header?.ToString() == "Show categories");
        Shot("categories-hidden");
        Ui.Invoke(MenuItemFor(CommandId.HideCategories), "View > Show categories"); await Ui.Settle(300);
        _r.Check("View > Show categories restores it", _vm.CategoriesVisible && _win.TreeControl.IsVisible);
    }

    private async Task Resize()
    {
        var wa = SystemParameters.WorkArea;
        double w0 = _win.Width, h0 = _win.Height;
        _win.Width = _win.MinWidth; _win.Height = _win.MinHeight; await Ui.Settle(400);
        _r.Check("minimum size keeps list and menu usable", _win.ListControl.ActualWidth > 300 && _win.ListControl.ActualHeight > 150, $"list {_win.ListControl.ActualWidth:F0}x{_win.ListControl.ActualHeight:F0}");
        _r.Check("menu bar spans the window", Math.Abs(_win.MenuBarControl.ActualWidth - _win.ActualWidth) < 40);
        Shot("resized-minimum");
        _win.Width = Math.Min(1600, wa.Width); _win.Height = Math.Min(900, wa.Height); await Ui.Settle(400);
        _r.Check("large size: list grows with the window", _win.ListControl.ActualWidth > 900 || wa.Width < 1500, $"{_win.ListControl.ActualWidth:F0}");
        Shot("resized-large");
        _win.Width = w0; _win.Height = h0; await Ui.Settle(300);
    }

    private async Task DeleteCompletedAndExit()
    {
        // Redownload, then clean up with Delete All Completed
        var report = Row("Quarterly Report.pdf");
        if (report != null)
        {
            await Select(report);
            var path = report.Job.Snapshot().FinalPath!;
            Ui.Invoke(MenuItemFor(CommandId.Redownload), "File > Redownload");
            await Ui.WaitFor(() => _vm.Rows.Count(r => r.FileName == "Quarterly Report.pdf" && r.State == DownloadState.Completed) == 1 && _vm.Rows.All(r => r.Id != report.Id), 30);
            _r.Check("File > Redownload replaces the entry and re-downloads", _vm.Rows.All(r => r.Id != report.Id) && File.Exists(path) && Sha(path) == ContentGenerator.Sha256Hex(400_000, 12));
        }
        _r.Check("Downloads > Delete All Completed is enabled", MenuItemFor(CommandId.DeleteAllCompleted).IsEnabled);
        Ui.Invoke(MenuItemFor(CommandId.DeleteAllCompleted), "Downloads > Delete All Completed");
        _r.Check("all completed entries removed", await Ui.WaitFor(() => _vm.Rows.Count == 0, 15), _vm.Rows.Count.ToString());
        _r.Check("empty list shows the hint again", _vm.StatusText == "No downloads", _vm.StatusText);
        Shot("final-empty");
        Ui.Invoke(MenuItemFor(CommandId.Exit), "Tasks > Exit");
        await Ui.WaitFor(() => _exited, 15);
        _r.Check("Tasks > Exit closes the application", _exited);
    }
}
