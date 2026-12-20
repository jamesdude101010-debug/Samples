using PocketPDF.Core.Documents;
using PocketPDF.Core.Navigation;
using PocketPDF.Core.Pdf;
using PocketPDF.Core.Settings;
using PocketPDF.Presentation.Viewer;

namespace PocketPDF.Presentation.ViewModels;

public sealed partial class MainViewModel
{
    private readonly SemaphoreSlim _openGate = new(1, 1);
    private bool _restoring;

    /// <summary>How long one file check may take. A disconnected network drive must not block later opens.</summary>
    public TimeSpan FileCheckTimeout { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Applies loaded settings and performs the chosen startup behaviour.</summary>
    public async Task InitializeAsync(IEnumerable<string?> loadWarnings)
    {
        var current = _settings.Current;
        if (current.RememberWindowLayout)
            (_sidebarWidth, _rightPanelWidth) = (current.SidebarWidth, current.RightPanelWidth);

        var documents = current.StartupBehavior == StartupBehavior.ReopenLastDocuments ? current.LastOpenDocuments : [];
        // Set before the first settings notification, so the saved session is not overwritten by an empty one.
        _restoring = true;
        try
        {
            OnSettingsChanged();
            RefreshRecent();
            Navigate(current.DefaultLandingPage);
            var warnings = loadWarnings.Where(w => w is not null).ToArray();
            if (warnings.Length > 0) Notification = string.Join(Environment.NewLine, warnings);
            if (documents.Count > 0) await OpenCoreAsync(documents, keepWarnings: warnings.Length > 0);
        }
        finally { _restoring = false; }
        RememberOpenDocuments();
    }

    /// <summary>Single entry point for the file picker, drag and drop and recent files.</summary>
    public Task OpenPathsAsync(IReadOnlyList<string> paths) => OpenCoreAsync(paths, keepWarnings: false);

    /// <summary>
    /// Stores window layout and the open-document list. May be called more than once: Windows can ask to end the
    /// session and then cancel, after which work continues.
    /// </summary>
    public void EndSession(WindowPlacement? placement)
    {
        RememberOpenDocuments();
        _settings.Update(s => s with { Window = s.RememberWindowLayout ? placement : null });
    }

    private async Task PickAndOpenAsync()
    {
        var paths = _filePicker.PickPdfFiles();
        if (paths.Count > 0) await OpenPathsAsync(paths);
    }

    private async Task OpenCoreAsync(IReadOnlyList<string> paths, bool keepWarnings)
    {
        await _openGate.WaitAsync();
        try
        {
            StatusText = paths.Count == 1 ? "Checking file…" : $"Checking {paths.Count} files…";
            // Clear the previous message now, so that messages raised while opening (such as a failed save) stay visible.
            if (!keepWarnings) Notification = null;
            var failures = new List<string>();
            DocumentTabViewModel? last = null;
            var opened = 0;
            foreach (var path in paths.Distinct(PathRules.Comparer).ToArray())
            {
                var result = await InspectSafelyAsync(path);
                if (!result.IsOk)
                {
                    var name = Path.GetFileName(path?.TrimEnd('\\', '/'));
                    failures.Add($"{(string.IsNullOrEmpty(name) ? path : name)}: {result.Message}");
                    continue;
                }
                last = AddOrUpdateTab(result.Info!);
                _recent.Record(result.Info!);
                opened++;
            }
            if (last is not null) Select(last);
            StatusText = opened == 0 ? "No file was opened" : opened == 1 ? $"Opened {last!.FileName}" : $"Opened {opened} files";
            if (failures.Count > 0)
            {
                var shown = failures.Take(5).ToList();
                if (failures.Count > shown.Count) shown.Add($"…and {failures.Count - shown.Count} more.");
                var text = string.Join(Environment.NewLine, shown);
                Notification = Notification is null ? text : Notification + Environment.NewLine + text;
            }
        }
        finally { _openGate.Release(); }
    }

    private async Task<FileCheckResult> InspectSafelyAsync(string path)
    {
        try { return await _inspector.InspectAsync(path).WaitAsync(FileCheckTimeout); }
        catch (TimeoutException)
        {
            _log.Warn("A file check timed out");
            return new(path, FileCheckStatus.TimedOut);
        }
        catch (Exception ex)
        {
            _log.Error("A file check failed unexpectedly", ex);
            return new(path, FileCheckStatus.Unreadable);
        }
    }

    private DocumentTabViewModel AddOrUpdateTab(DocumentFileInfo info)
    {
        var tab = Tabs.FirstOrDefault(t => PathRules.Same(t.FullPath, info.FullPath));
        if (tab is not null)
        {
            tab.Info = info;
            return tab;
        }
        // With a PDF service each tab gets its own viewer, which opens the document in the worker and renders pages on demand.
        // Without one (no engine in this build) the tab shows file information and says why.
        var viewer = _pdf is null ? null : new PdfViewerViewModel(_pdf, info.FullPath, _log);
        tab = new DocumentTabViewModel(info, Select, Close, t => ShowInFolder(t.FullPath), t => CopyPath(t.FullPath), viewer);
        Tabs.Add(tab);
        if (viewer is not null)
        {
            var owner = tab;
            viewer.CloseRequested += _ => Close(owner);   // the "Close tab" button on a failure or password card
            viewer.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(PdfViewerViewModel.IsReady)) PrintCommand.RaiseCanExecuteChanged(); };
            _ = StartViewerAsync(viewer);
        }
        return tab;
    }

    private async Task StartViewerAsync(PdfViewerViewModel viewer)
    {
        try { await viewer.OpenAsync(); }
        catch (Exception ex) { _log.Error("A viewer failed to open a document", ex); }
    }

    private async Task DisposeViewerAsync(PdfViewerViewModel? viewer)
    {
        if (viewer is null) return;
        try { await viewer.DisposeAsync(); }
        catch (Exception ex) { _log.Error("A viewer failed to close a document", ex); }
    }

    /// <summary>Stops the worker process (which closes every document with it). Called once when the application exits, from a thread that is not the UI thread.</summary>
    public async Task ShutdownAsync()
    {
        if (_pdf is not null)
        {
            try { await _pdf.DisposeAsync(); }
            catch (Exception ex) { _log.Error("The PDF engine did not shut down cleanly", ex); }
        }
    }

    private void Select(DocumentTabViewModel tab)
    {
        SetSelectedTab(tab);
        CurrentPage = null;
        CurrentContent = tab;
        UpdateNavSelection();
        StatusText = tab.FullPath;
        RefreshContextPanel();
    }

    private void SetSelectedTab(DocumentTabViewModel? tab)
    {
        foreach (var t in Tabs) t.IsSelected = ReferenceEquals(t, tab);
        SelectedTab = tab;
        RaiseDocumentCommands();
    }

    private void Close(DocumentTabViewModel tab)
    {
        var index = Tabs.IndexOf(tab);
        if (index < 0) return;
        var wasSelected = ReferenceEquals(tab, SelectedTab);
        Tabs.RemoveAt(index);
        _ = DisposeViewerAsync(tab.Viewer);
        if (!wasSelected) return;
        if (Tabs.Count > 0) Select(Tabs[Math.Min(index, Tabs.Count - 1)]);
        else Navigate(NavPageId.Home);
    }

    private void CloseAll()
    {
        var showingDocument = SelectedTab is not null;
        SetSelectedTab(null);
        var viewers = Tabs.Select(t => t.Viewer).OfType<PdfViewerViewModel>().ToArray();
        Tabs.Clear();
        foreach (var v in viewers) _ = DisposeViewerAsync(v);
        if (showingDocument) Navigate(NavPageId.Home);
    }

    private void CycleTab(int step)
    {
        if (Tabs.Count == 0) return;
        var index = SelectedTab is null ? (step > 0 ? 0 : Tabs.Count - 1) : (Tabs.IndexOf(SelectedTab) + step + Tabs.Count) % Tabs.Count;
        Select(Tabs[index]);
    }

    private void OnTabsChanged()
    {
        OnPropertyChanged(nameof(HasTabs));
        OnPropertyChanged(nameof(DocumentCountText));
        RaiseDocumentCommands();
        // A page's context panel can show the document count.
        if (CurrentContent is not DocumentTabViewModel) RefreshContextPanel();
        RememberOpenDocuments();
    }

    private void RememberOpenDocuments()
    {
        // While restoring, including a close during restore, keep the stored list.
        if (_restoring) return;
        if (_settings.Current.StartupBehavior != StartupBehavior.ReopenLastDocuments) return;
        var paths = Tabs.Select(t => t.FullPath).ToArray();
        _settings.Update(s => s with { LastOpenDocuments = paths });
    }

    private void RaiseDocumentCommands()
    {
        foreach (var command in new[] { CloseTabCommand, CloseAllCommand, NextTabCommand, PreviousTabCommand, ShowInFolderCommand, CopyPathCommand, PrintCommand })
            command.RaiseCanExecuteChanged();
    }

    private void ShowInFolder(string path)
    {
        if (!File.Exists(path))
        {
            Notification = "The file is no longer at that location, so its folder cannot be shown.";
            return;
        }
        RunShell(() => _shell.ShowInFolder(path), "The file location could not be opened.");
    }

    private void CopyPath(string path)
    {
        if (RunShell(() => _shell.CopyText(path), "The path could not be copied. Another program may be using the clipboard."))
            StatusText = "File path copied";
    }
}
