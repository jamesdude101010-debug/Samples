using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using System.Windows.Forms;

namespace SwiftFetch.Setup;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new SetupForm());
    }
}

internal sealed class SetupForm : Form
{
    private readonly TextBox _chromeId = new();
    private readonly TextBox _edgeId = new();
    private readonly Label _status = new();
    private readonly Button _install = new();
    private readonly Button _launch = new();
    private readonly ProgressBar _progress = new();
    private readonly string _installDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "SwiftFetch");

    public SetupForm()
    {
        Text = "SwiftFetch Setup";
        Width = 560;
        Height = 350;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 2, RowCount = 7 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 165));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(layout);
        AddRow(layout, 0, "Install location", new Label { Text = _installDirectory, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft });
        AddRow(layout, 1, "Chrome extension ID", _chromeId);
        AddRow(layout, 2, "Edge extension ID", _edgeId);

        var instructions = new Label
        {
            Text = "Optional: install the matching extension ZIP first, then enter its 32-character ID to enable native messaging. Firefox registration is automatic.",
            Dock = DockStyle.Fill,
            AutoSize = false
        };
        layout.Controls.Add(instructions, 0, 3);
        layout.SetColumnSpan(instructions, 2);

        _progress.Dock = DockStyle.Fill;
        _progress.Style = ProgressBarStyle.Marquee;
        _progress.Visible = false;
        layout.Controls.Add(_progress, 0, 4);
        layout.SetColumnSpan(_progress, 2);

        _status.Text = "Ready to install.";
        _status.Dock = DockStyle.Fill;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        layout.Controls.Add(_status, 0, 5);
        layout.SetColumnSpan(_status, 2);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        _install.Text = "Install";
        _install.Width = 100;
        _install.Click += Install_Click;
        _launch.Text = "Launch";
        _launch.Width = 100;
        _launch.Enabled = false;
        _launch.Click += (_, _) => Process.Start(new ProcessStartInfo(Path.Combine(_installDirectory, "SwiftFetch.exe")) { UseShellExecute = true });
        buttons.Controls.Add(_install);
        buttons.Controls.Add(_launch);
        layout.Controls.Add(buttons, 0, 6);
        layout.SetColumnSpan(buttons, 2);
    }

    private static void AddRow(TableLayoutPanel layout, int row, string label, Control control)
    {
        layout.Controls.Add(new Label { Text = label, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
        control.Dock = DockStyle.Fill;
        layout.Controls.Add(control, 1, row);
    }

    private async void Install_Click(object? sender, EventArgs e)
    {
        var chromeId = _chromeId.Text.Trim();
        var edgeId = _edgeId.Text.Trim();
        if (!ValidOptionalId(chromeId) || !ValidOptionalId(edgeId))
        {
            MessageBox.Show(this, "Chrome and Edge extension IDs must be blank or exactly 32 characters using letters a through p.", "SwiftFetch Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _install.Enabled = false;
        _progress.Visible = true;
        _status.Text = "Installing SwiftFetch...";
        try
        {
            await Task.Run(() => Install(chromeId, edgeId));
            _status.Text = $"Installed successfully to {_installDirectory}.";
            _launch.Enabled = true;
        }
        catch (Exception ex)
        {
            _status.Text = "Installation failed.";
            MessageBox.Show(this, ex.Message, "SwiftFetch Setup", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _progress.Visible = false;
            _install.Enabled = true;
        }
    }

    private void Install(string chromeId, string edgeId)
    {
        var payload = Assembly.GetExecutingAssembly().GetManifestResourceStream("SwiftFetchPayload.zip")
            ?? throw new InvalidOperationException("The setup package does not contain its SwiftFetch payload.");
        var temp = Path.Combine(Path.GetTempPath(), "SwiftFetch-Setup-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            using (payload)
            using (var archive = new ZipArchive(payload, ZipArchiveMode.Read))
                archive.ExtractToDirectory(temp);
            Directory.CreateDirectory(_installDirectory);
            CopyFile(Path.Combine(temp, "app", "SwiftFetch.exe"), "SwiftFetch.exe");
            CopyFile(Path.Combine(temp, "native-host", "SwiftFetch.NativeHost.exe"), "SwiftFetch.NativeHost.exe");
            CopyFile(Path.Combine(temp, "uninstall.ps1"), "uninstall.ps1");
            var extensions = Path.Combine(_installDirectory, "Extensions");
            Directory.CreateDirectory(extensions);
            foreach (var file in Directory.EnumerateFiles(Path.Combine(temp, "extensions"), "*.zip"))
                File.Copy(file, Path.Combine(extensions, Path.GetFileName(file)), true);

            Directory.CreateDirectory(Path.Combine(_installDirectory, "NativeMessaging"));
            if (chromeId.Length > 0) RegisterNativeHost("chrome", chromeId);
            if (edgeId.Length > 0) RegisterNativeHost("edge", edgeId);
            RegisterFirefoxHost();
            CreateStartMenuShortcut();
        }
        finally
        {
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }

    private void CopyFile(string source, string name)
    {
        if (!File.Exists(source)) throw new FileNotFoundException("A required setup file is missing.", source);
        File.Copy(source, Path.Combine(_installDirectory, name), true);
    }

    private void RegisterNativeHost(string browser, string extensionId)
    {
        var manifestPath = Path.Combine(_installDirectory, "NativeMessaging", $"com.swiftfetch.{browser}.json");
        var origins = browser == "edge"
            ? new[] { $"chrome-extension://{extensionId}/", $"extension://{extensionId}/" }
            : new[] { $"chrome-extension://{extensionId}/" };
        WriteManifest(manifestPath, new
        {
            name = "com.swiftfetch.host",
            description = "SwiftFetch native messaging host",
            path = Path.Combine(_installDirectory, "SwiftFetch.NativeHost.exe"),
            type = "stdio",
            allowed_origins = origins
        });
        var key = browser == "chrome"
            ? @"Software\Google\Chrome\NativeMessagingHosts\com.swiftfetch.host"
            : @"Software\Microsoft\Edge\NativeMessagingHosts\com.swiftfetch.host";
        using var registry = Registry.CurrentUser.CreateSubKey(key) ?? throw new InvalidOperationException($"Could not register the {browser} native messaging host.");
        registry.SetValue(null, manifestPath, RegistryValueKind.String);
    }

    private void RegisterFirefoxHost()
    {
        var manifestPath = Path.Combine(_installDirectory, "NativeMessaging", "com.swiftfetch.firefox.json");
        WriteManifest(manifestPath, new
        {
            name = "com.swiftfetch.host",
            description = "SwiftFetch native messaging host",
            path = Path.Combine(_installDirectory, "SwiftFetch.NativeHost.exe"),
            type = "stdio",
            allowed_extensions = new[] { "swiftfetch@example.com" }
        });
        using var registry = Registry.CurrentUser.CreateSubKey(@"Software\Mozilla\NativeMessagingHosts\com.swiftfetch.host")
            ?? throw new InvalidOperationException("Could not register the Firefox native messaging host.");
        registry.SetValue(null, manifestPath, RegistryValueKind.String);
    }

    private static void WriteManifest(string path, object manifest) =>
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));

    private void CreateStartMenuShortcut()
    {
        var startMenu = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Windows", "Start Menu", "Programs");
        Directory.CreateDirectory(startMenu);
        var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType) ?? throw new InvalidOperationException("Could not create a Start menu shortcut.");
        dynamic shortcut = shell.CreateShortcut(Path.Combine(startMenu, "SwiftFetch.lnk"));
        shortcut.TargetPath = Path.Combine(_installDirectory, "SwiftFetch.exe");
        shortcut.WorkingDirectory = _installDirectory;
        shortcut.Save();
    }

    private static bool ValidOptionalId(string id) =>
        id.Length == 0 || Regex.IsMatch(id, "^[a-p]{32}$", RegexOptions.CultureInvariant);
}
