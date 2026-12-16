using PocketPDF.Application;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Settings;
using PocketPDF.Presentation.Services;
using PocketPDF.Presentation.ViewModels;
using PocketPDF.Storage;

namespace PocketPDF.Tests;

public sealed class TempFolder : IDisposable
{
    // GetFullPath expands short Windows names such as RUNNER~1, as the application does.
    public string Root { get; } = Path.GetFullPath(Directory.CreateTempSubdirectory("pocketpdf-test-").FullName);
    public string File(string name, string content = "%PDF-1.7\n%test fixture\n")
    {
        var path = Path.Combine(Root, name);
        System.IO.File.WriteAllText(path, content);
        return path;
    }
    public void Dispose()
    {
        // A virus scanner may hold a file briefly. A leftover temporary folder is not a test failure.
        try { Directory.Delete(Root, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.WriteLine($"      note: temp folder not removed: {ex.Message}"); }
    }
}

public sealed class FakeLog : IAppLog
{
    public List<string> Errors { get; } = [];
    public void Info(string message) { }
    public void Warn(string message) { }
    public void Error(string message, Exception? exception = null) => Errors.Add(message);
}

public sealed class FakeUi : IFilePicker, IDialogService, IShellService, IThemeService
{
    public IReadOnlyList<string> NextPick { get; set; } = [];
    public bool ConfirmAnswer { get; set; } = true;
    public bool ShellFails { get; set; }
    public List<ThemePreference> Themes { get; } = [];
    public List<string> Shell { get; } = [];
    public int Confirmations { get; private set; }
    public IReadOnlyList<string> PickPdfFiles() => NextPick;
    public bool Confirm(string title, string message) { Confirmations++; return ConfirmAnswer; }
    public void ShowInformation(string title, string message) => Shell.Add("info:" + title);
    public void ShowInFolder(string filePath) => Record("show:" + filePath);
    public void OpenFolder(string folderPath) => Record("folder:" + folderPath);
    public void CopyText(string text) => Record("copy:" + text);
    public void Apply(ThemePreference preference) => Themes.Add(preference);
    private void Record(string entry)
    {
        if (ShellFails) throw new InvalidOperationException("shell failure");
        Shell.Add(entry);
    }
}

/// <summary>One "launch" of the application's non-visual layers against a data folder.</summary>
public sealed class Session
{
    public FakeLog Log { get; } = new();
    public FakeUi Ui { get; } = new();
    public SettingsService Settings { get; }
    public RecentFilesService Recent { get; }
    public MainViewModel Main { get; }
    public Task Started { get; }

    public Session(string dataFolder, IDocumentInspector? inspector = null, PocketPDF.Core.Pdf.IPdfDocumentService? pdf = null)
    {
        var paths = new AppDataPaths(dataFolder);
        Settings = new SettingsService(new JsonSettingsStore(paths, Log), Log);
        var warning1 = Settings.Load();
        Recent = new RecentFilesService(new JsonRecentFilesStore(paths, Log), Settings, Log);
        var warning2 = Recent.Load();
        Main = new MainViewModel(Settings, Recent, inspector ?? new DocumentInspector(Log), Ui, Ui, Ui, Ui, Log,
            new AppEnvironment("test", paths.Root, paths.LogFolder, false), pdf);
        Started = Main.InitializeAsync([warning1, warning2]);
    }
}

public sealed class StubInspector(Func<string, Task<PocketPDF.Core.Documents.FileCheckResult>> inspect) : IDocumentInspector
{
    public Task<PocketPDF.Core.Documents.FileCheckResult> InspectAsync(string path, CancellationToken cancellationToken = default) => inspect(path);
}
