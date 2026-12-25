using System.Collections.ObjectModel;
using SwiftFetch.App.Core.Categories;
using SwiftFetch.App.Core.Commands;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.App.Core.Services;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;
using System.Diagnostics;

namespace SwiftFetch.App.Core.ViewModels;

public enum NodeKind { All, Category, Unfinished, Finished, GrabberProjects, Queues }

/// <summary>Left-hand "Categories" tree (reference D1): All Downloads▸{categories}, Unfinished▸, Finished▸, Grabber projects, Queues▸.</summary>
public sealed record CategoryNode(string Name, NodeKind Kind, string? Category, IReadOnlyList<CategoryNode> Children);

public sealed class MainViewModel : ObservableObject
{
    /// <summary>Commands that have a real implementation. Everything else stays disabled (never a dead-but-clickable control).</summary>
    public static readonly IReadOnlySet<CommandId> Implemented = new HashSet<CommandId>
    {
        CommandId.AddUrl, CommandId.Resume, CommandId.Stop, CommandId.StopAll, CommandId.Delete, CommandId.DeleteCompleted,
        CommandId.DeleteAllCompleted, CommandId.Remove, CommandId.StopDownload, CommandId.DownloadNow, CommandId.Redownload,
        CommandId.PauseAll, CommandId.Find, CommandId.FindNext, CommandId.HideCategories, CommandId.Exit, CommandId.About,
        CommandId.Options, CommandId.Scheduler, CommandId.AddBatch, CommandId.AddBatchFromClipboard,
        CommandId.RunSiteGrabber, CommandId.Grabber, CommandId.ShowDropTarget, CommandId.Export, CommandId.Import,
        CommandId.StartQueue, CommandId.StopQueue, CommandId.SpeedLimiter, CommandId.HelpContents,
        CommandId.Tutorials, CommandId.SchedulerHelp, CommandId.GrabberHelp, CommandId.TipOfTheDay,
        CommandId.HomePage, CommandId.ContactSupport, CommandId.CheckForUpdates, CommandId.TellFriend,
        CommandId.ArrangeFiles, CommandId.Toolbar, CommandId.TrayIcon, CommandId.CustomizeUrlList,
        CommandId.DarkMode, CommandId.Font, CommandId.Language
    };

    private readonly DownloadEngine _engine;
    private readonly CategoryService _categories;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _ui;
    private readonly Dictionary<long, DownloadItemViewModel> _all = new();
    private IReadOnlyList<DownloadItemViewModel> _selection = Array.Empty<DownloadItemViewModel>();
    private CategoryNode _selectedNode;
    private bool _categoriesVisible;
    private string? _findText;

    public MainViewModel(DownloadEngine engine, CategoryService categories, AppSettings settings, IDialogService dialogs, IUiDispatcher ui)
    {
        _engine = engine; _categories = categories; _dialogs = dialogs; _ui = ui; Settings = settings;
        _categoriesVisible = settings.CategoriesVisible;
        CategoryTree = BuildTree(categories);
        _selectedNode = CategoryTree[0];
        foreach (var j in engine.Jobs) AddItem(j);
        Rebuild();
        UpdateStatusText();
        engine.JobAdded += j => _ui.Post(() => { AddItem(j); Rebuild(); UpdateStatusText(); });
        engine.JobRemoved += j => _ui.Post(() => { _all.Remove(j.Id); Rebuild(); NotifyCommands(); UpdateStatusText(); });
        engine.JobStateChanged += j => _ui.Post(() => OnStateChanged(j));
        engine.JobProgress += (j, p) => _ui.Post(() => { if (_all.TryGetValue(j.Id, out var vm)) { vm.Refresh(p); UpdateStatusText(); } });
    }

    public AppSettings Settings { get; }
    public IReadOnlyList<CategoryNode> CategoryTree { get; }
    public ObservableCollection<DownloadItemViewModel> Rows { get; } = new();
    public event Action? CommandStatesChanged;

    private string _statusText = "";
    /// <summary>Status-bar text: "3 downloads · 1 active · 1.140  MB/sec".</summary>
    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }

    private void UpdateStatusText()
    {
        int total = _all.Count, active = _all.Values.Count(v => v.Job.IsActive);
        double rate = _all.Values.Sum(v => v.BytesPerSecond);
        var text = total == 0 ? "No downloads" : total == 1 ? "1 download" : $"{total} downloads";
        if (active > 0) text += $"  ·  {active} active" + (rate > 0 ? "  ·  " + Formatting.UiFormat.Rate(rate) : "");
        StatusText = text;
    }

    public bool CategoriesVisible { get => _categoriesVisible; private set { if (Set(ref _categoriesVisible, value)) Settings.CategoriesVisible = value; } }
    public CategoryNode SelectedNode { get => _selectedNode; set { if (Set(ref _selectedNode, value)) Rebuild(); } }
    public IReadOnlyList<DownloadItemViewModel> Selection => _selection;

    public static IReadOnlyList<CategoryNode> BuildTree(CategoryService cats)
    {
        CategoryNode[] Kids(NodeKind k) => cats.Categories.Select(c => new CategoryNode(c.Name, NodeKind.Category, c.Name, Array.Empty<CategoryNode>())).ToArray();
        return new[]
        {
            new CategoryNode("All Downloads", NodeKind.All, null, Kids(NodeKind.All)),
            new CategoryNode("Unfinished", NodeKind.Unfinished, null, Kids(NodeKind.Unfinished)),   // children UNVERIFIED (assumed same categories)
            new CategoryNode("Finished", NodeKind.Finished, null, Kids(NodeKind.Finished)),
            new CategoryNode("Grabber projects", NodeKind.GrabberProjects, null, Array.Empty<CategoryNode>()),
            new CategoryNode("Queues", NodeKind.Queues, null, Array.Empty<CategoryNode>()),
        };
    }

    // ------------------------------------------------------------------ list maintenance

    private void AddItem(DownloadJob j)
    {
        if (_all.ContainsKey(j.Id)) return;
        var rec = j.Snapshot();
        _all[j.Id] = new DownloadItemViewModel(j, _categories.Classify(rec.FileName).Name);
    }

    private void OnStateChanged(DownloadJob j)
    {
        if (!_all.TryGetValue(j.Id, out var vm)) return;
        var before = Matches(vm, _selectedNode);
        vm.Category = _categories.Classify(j.Snapshot().FileName).Name;      // name may change after the server answered
        vm.Refresh();
        if (before != Matches(vm, _selectedNode) || !Rows.Contains(vm) && Matches(vm, _selectedNode)) Rebuild();
        NotifyCommands();
        UpdateStatusText();
    }

    private bool Matches(DownloadItemViewModel vm, CategoryNode node) => node.Kind switch
    {
        NodeKind.All => true,
        NodeKind.Category => vm.Category == node.Category,
        NodeKind.Unfinished => vm.State != DownloadState.Completed,
        NodeKind.Finished => vm.State == DownloadState.Completed,
        NodeKind.Queues => vm.Job.Snapshot().QueueId.HasValue,
        _ => false
    };

    private void Rebuild()
    {
        var wanted = _all.Values.Where(v => Matches(v, _selectedNode)).OrderBy(v => v.Id).ToList();
        Rows.Clear();
        foreach (var v in wanted) Rows.Add(v);
        var keep = _selection.Where(wanted.Contains).ToList();
        if (keep.Count != _selection.Count) SetSelection(keep);
    }

    public void SetSelection(IEnumerable<DownloadItemViewModel> items)
    {
        _selection = items.ToList();
        NotifyCommands();
    }

    private void NotifyCommands() => CommandStatesChanged?.Invoke();

    // ------------------------------------------------------------------ commands

    public SelectionContext Context()
    {
        var all = _engine.Jobs;
        return new SelectionContext(_selection.Select(s => s.State).ToList(), all.Count(j => j.IsActive), all.Count(j => j.State == DownloadState.Completed));
    }

    public bool IsEnabled(CommandId c) => Implemented.Contains(c) && CommandAvailability.IsEnabled(c, Context());

    public async Task ExecuteAsync(CommandId c)
    {
        if (!IsEnabled(c)) return;
        switch (c)
        {
            case CommandId.AddUrl: await AddUrlAsync(); break;
            case CommandId.Resume:
            case CommandId.DownloadNow:
                foreach (var s in _selection.ToList()) _engine.Resume(s.Id);
                break;
            case CommandId.Stop:
            case CommandId.StopDownload:
                await Task.WhenAll(_selection.ToList().Select(s => _engine.PauseAsync(s.Id)));
                break;
            case CommandId.StopAll:
            case CommandId.PauseAll:
                await _engine.PauseAllAsync(); break;
            case CommandId.Delete:
            case CommandId.Remove:
                await DeleteSelectionAsync(); break;
            case CommandId.DeleteCompleted:
            case CommandId.DeleteAllCompleted:
                await _engine.RemoveCompletedAsync();
                Rebuild();
                NotifyCommands();
                UpdateStatusText();
                break;
            case CommandId.Redownload:
                await RedownloadSelectionAsync(); break;
            case CommandId.Find:
                _findText = await _dialogs.PromptFindAsync(_findText);
                if (!string.IsNullOrWhiteSpace(_findText)) FindFrom(-1);
                break;
            case CommandId.FindNext:
                if (string.IsNullOrWhiteSpace(_findText)) await ExecuteAsync(CommandId.Find);
                else FindFrom(_selection.Count > 0 ? Rows.IndexOf(_selection[^1]) : -1);
                break;
            case CommandId.HideCategories: CategoriesVisible = !CategoriesVisible; break;
            case CommandId.Exit: _dialogs.RequestExit(); break;
            case CommandId.About: _dialogs.ShowMessage("About SwiftFetch", "SwiftFetch — engine phase 1 build. Not affiliated with Tonec / Internet Download Manager."); break;
            case CommandId.Options: _dialogs.ShowOptions(); break;
            case CommandId.Scheduler: _dialogs.ShowScheduler(); break;
            case CommandId.AddBatch:
            case CommandId.AddBatchFromClipboard:
                await AddBatchAsync(c == CommandId.AddBatchFromClipboard); break;
            case CommandId.RunSiteGrabber:
            case CommandId.Grabber:
                _dialogs.ShowGrabber(); break;
            case CommandId.ShowDropTarget: _dialogs.StartDropTarget(); break;
            case CommandId.Export: _dialogs.ExportDownloads(); break;
            case CommandId.Import: await ImportAsync(); break;
            case CommandId.StartQueue: _dialogs.ShowQueueStart(true); break;
            case CommandId.StopQueue: _dialogs.ShowQueueStart(false); break;
            case CommandId.SpeedLimiter: _dialogs.ShowSpeedLimiter(); break;
            case CommandId.HelpContents: _dialogs.ShowHelp("contents"); break;
            case CommandId.Tutorials: _dialogs.ShowHelp("tutorials"); break;
            case CommandId.SchedulerHelp: _dialogs.ShowHelp("scheduler"); break;
            case CommandId.GrabberHelp: _dialogs.ShowHelp("grabber"); break;
            case CommandId.TipOfTheDay: _dialogs.ShowMessage("Tip of the Day", "Use the category folders to keep downloaded files organized."); break;
            case CommandId.HomePage: OpenBrowser("https://example.invalid/swiftfetch"); break;
            case CommandId.ContactSupport: OpenBrowser("mailto:support@swiftfetch.local"); break;
            case CommandId.CheckForUpdates: _dialogs.CheckForUpdates(); break;
            case CommandId.TellFriend: OpenBrowser("mailto:?subject=SwiftFetch&body=Try%20SwiftFetch"); break;
            case CommandId.ArrangeFiles: Rebuild(); break;
            case CommandId.Toolbar: _dialogs.ShowMessage("Toolbar", "Toolbar layout is controlled by the SwiftFetch main window."); break;
            case CommandId.TrayIcon: _dialogs.ToggleTray(true); break;
            case CommandId.CustomizeUrlList: _dialogs.ShowMessage("URL List", "The download URL list uses the main downloads table."); break;
            case CommandId.DarkMode:
                Settings.DarkMode = !Settings.DarkMode;
                _dialogs.ToggleDarkMode(Settings.DarkMode);
                break;
            case CommandId.Font: _dialogs.ShowMessage("Font", "Desktop font settings are managed by Windows display scaling."); break;
            case CommandId.Language: _dialogs.ShowMessage("Language", "SwiftFetch uses the system language."); break;
        }
    }

    /// <summary>Menu label for the "Hide categories" item flips with state (reference shows "Hide categories" while visible).</summary>
    public string HideCategoriesLabel => CategoriesVisible ? "Hide categories" : "Show categories";

    private async Task AddUrlAsync()
    {
        var r = await _dialogs.ShowAddUrlAsync();
        if (r == null) return;
        DownloadJob? job;
        if (Settings.ShowStartDownloadDialog)
        {
            // Add URL -> "Download File Info" (probe, edit name/folder, Start / Download Later / Cancel)
            var outcome = await _dialogs.ShowDownloadInfoAsync(new DownloadInfoViewModel(_engine, _categories, Settings, r));
            if (outcome.Job == null || !outcome.StartedNow) return;
            job = outcome.Job;
        }
        else
        {
            var uri = new Uri(r.Url.Trim());                                   // validated by the dialog; engine re-validates
            string guess = Engine.Http.FileNames.FromUri(uri) ?? "download";
            var cat = _categories.Classify(guess);
            string baseDir = string.IsNullOrWhiteSpace(Settings.DefaultDownloadDirectory) ? _engine.Options.DefaultDirectory : Settings.DefaultDownloadDirectory;
            job = await _engine.AddAsync(new DownloadRequest
            {
                Url = r.Url.Trim(), Username = r.User, Password = r.Password,
                MaxConnections = Settings.MaxConnectionsFor(uri),
                QueueId = 1,
                DestinationDirectory = _categories.DefaultDirectory(cat, baseDir),
                UserAgent = Settings.UserAgentForManualDownloads,
                DuplicatePolicy = Settings.DuplicateLink == DuplicateLinkAction.Overwrite ? DuplicatePolicy.Overwrite : DuplicatePolicy.AutoRename
            });
        }
        _dialogs.ShowDownloadStatus(job);
    }

    private async Task DeleteSelectionAsync()
    {
        var sel = _selection.ToList();
        if (sel.Count == 0) return;
        var choice = _dialogs.AskDelete(sel.Count, sel.Any(s => s.State != DownloadState.Completed), sel.Any(s => s.State == DownloadState.Completed));
        if (choice == DeleteChoice.Cancel) return;
        foreach (var s in sel) await _engine.RemoveAsync(s.Id, deleteFinishedFile: choice == DeleteChoice.ListAndFiles);
    }

    private async Task RedownloadSelectionAsync()
    {
        foreach (var s in _selection.ToList())
        {
            var rec = s.Job.Snapshot();
            await _engine.RemoveAsync(s.Id, deleteFinishedFile: false);
            await _engine.AddAsync(new DownloadRequest
            {
                Url = rec.Url, Referrer = rec.Referrer, Cookies = rec.Cookies, Username = rec.Username, Password = rec.Password,
                DestinationDirectory = rec.Directory, FileName = rec.FileName, MaxConnections = rec.MaxConnections,
                DuplicatePolicy = DuplicatePolicy.Overwrite, Description = rec.Description
            });
        }
    }

    private async Task AddBatchAsync(bool fromClipboard)
    {
        var pattern = fromClipboard
            ? await _dialogs.PromptClipboardBatchAsync()
            : await _dialogs.PromptBatchAsync(null);
        if (string.IsNullOrWhiteSpace(pattern)) return;

        foreach (var url in BatchUrlExpander.Expand(pattern))
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) continue;
            var category = _categories.Classify(Engine.Http.FileNames.FromUri(uri) ?? "download");
            var baseDir = string.IsNullOrWhiteSpace(Settings.DefaultDownloadDirectory)
                ? _engine.Options.DefaultDirectory : Settings.DefaultDownloadDirectory;
            await _engine.AddAsync(new DownloadRequest
            {
                Url = uri.AbsoluteUri,
                DestinationDirectory = _categories.DefaultDirectory(category, baseDir),
                MaxConnections = Settings.MaxConnectionsFor(uri),
                QueueId = 1,
                UserAgent = Settings.UserAgentForManualDownloads
            });
        }
    }

    public async Task AddCapturedUrlAsync(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || !CaptureFilter.ShouldAutoStart(uri, null, Settings)) return;
        var fileName = Engine.Http.FileNames.FromUri(uri) ?? "download";
        var category = _categories.Classify(fileName);
        var baseDirectory = string.IsNullOrWhiteSpace(Settings.DefaultDownloadDirectory)
            ? _engine.Options.DefaultDirectory : Settings.DefaultDownloadDirectory;
        await _engine.AddAsync(new DownloadRequest
        {
            Url = uri.AbsoluteUri,
            DestinationDirectory = _categories.DefaultDirectory(category, baseDirectory),
            MaxConnections = Settings.MaxConnectionsFor(uri),
            UserAgent = Settings.UserAgentForManualDownloads,
            QueueId = 1,
            StartImmediately = true
        });
    }

    private async Task ImportAsync()
    {
        var json = await _dialogs.PromptImportAsync();
        if (string.IsNullOrWhiteSpace(json)) return;
        foreach (var entry in DownloadImportExport.Import(json))
        {
            await _engine.AddAsync(new DownloadRequest
            {
                Url = entry.Url,
                FileName = entry.FileName,
                DestinationDirectory = entry.Directory,
                Description = entry.Description,
                MaxConnections = Uri.TryCreate(entry.Url, UriKind.Absolute, out var uri)
                    ? Settings.MaxConnectionsFor(uri) : Settings.DefaultMaxConnections,
                QueueId = 1
            });
        }
    }

    private static void OpenBrowser(string uri)
    {
        try { Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true }); }
        catch { }
    }

    private void FindFrom(int startIndex)
    {
        if (string.IsNullOrWhiteSpace(_findText) || Rows.Count == 0) return;
        for (int step = 1; step <= Rows.Count; step++)
        {
            int i = (startIndex + step) % Rows.Count;
            var r = Rows[i];
            if (r.FileName.Contains(_findText, StringComparison.OrdinalIgnoreCase) || r.Description.Contains(_findText, StringComparison.OrdinalIgnoreCase))
            { SetSelection(new[] { r }); Raise(nameof(Selection)); return; }
        }
        _dialogs.ShowMessage("Find", $"\"{_findText}\" was not found.");
    }
}
