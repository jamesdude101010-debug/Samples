using System.Collections.ObjectModel;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.ViewModels;

public sealed partial class MainViewModel
{
    public ObservableCollection<RecentItemViewModel> RecentItems { get; } = [];
    public bool HasRecentItems => RecentItems.Count > 0;
    public string RecentEmptyText => "No recent documents. Files you open appear here and are stored only on this computer.";

    /// <summary>Completes when the latest "is the file still there?" check has finished.</summary>
    public Task MissingFileCheck { get; private set; } = Task.CompletedTask;

    private int _recentGeneration;

    /// <summary>Replaceable so tests can control and count the checks.</summary>
    public Func<string, bool> FileExists { get; set; } = File.Exists;

    private void RefreshRecent()
    {
        RecentItems.Clear();
        foreach (var file in _recent.Files)
        {
            RecentItems.Add(new RecentItemViewModel(file,
                new RelayCommand(() => OpenRecentCommand.Execute(file.Path)),
                new RelayCommand(() => _recent.SetPinned(file.Path, !file.IsPinned)),
                new RelayCommand(() => _recent.Remove(file.Path)),
                new RelayCommand(() => ShowInFolder(file.Path))));
        }
        OnPropertyChanged(nameof(HasRecentItems));
        RefreshContextPanel();
        MissingFileCheck = MarkMissingAsync([.. RecentItems], ++_recentGeneration);
    }

    private async Task MarkMissingAsync(RecentItemViewModel[] items, int generation)
    {
        // A disconnected network drive can make this slow, so each check runs off the UI thread.
        var fileExists = FileExists;
        foreach (var item in items)
        {
            // The list was rebuilt; a newer check has taken over.
            if (generation != _recentGeneration) return;
            var exists = await Task.Run(() => fileExists(item.FullPath));
            item.IsMissing = !exists;
        }
    }

    private void ClearHistory()
    {
        if (_recent.Files.Count == 0)
        {
            StatusText = "Recent history is already empty";
            return;
        }
        if (!_dialogs.Confirm("Clear recent history",
                "Remove every entry from the recent files list, including pinned files?\n\nYour documents are not deleted.")) return;
        _recent.Clear();
        StatusText = "Recent history cleared";
    }

    private void RefreshContextPanel()
    {
        if (CurrentContent is null) return;
        ContextPanel = CurrentContent switch
        {
            DocumentTabViewModel tab => new("Document", "Page tools will appear here in later phases.",
                [new("Name", tab.FileName), new("Size", tab.SizeText), new("PDF version", tab.Info.HeaderVersion)],
                [
                    new("Open file location", "Show this file in File Explorer.", Glyphs.Folder, ShowInFolderCommand),
                    new("Copy file path", "Copy the full path.", Glyphs.Copy, CopyPathCommand),
                    new("Close document", "Close this tab.", Glyphs.Close, CloseTabCommand),
                ]),
            ToolPageViewModel tool => new(tool.Tool.Title, "You can still open documents and view their file information.",
                [new("Status", "Not available yet"), new("Schedule", tool.Tool.Schedule)],
                [new("Open File", "Open one or more PDF files.", Glyphs.OpenFile, OpenFileCommand)]),
            SettingsViewModel => new("Settings", "Changes are saved as soon as you make them.",
                [new("Storage", _environment.IsPortable ? "Portable" : "User profile")],
                [new("Open data folder", "Show where settings are stored.", Glyphs.Folder, OpenDataFolderCommand)]),
            _ => new("Quick start", "Drag PDF files anywhere onto this window, or press Ctrl+O.",
                [new("Recent files", _recent.Files.Count.ToString()), new("Open documents", Tabs.Count.ToString())],
                [new("Open File", "Open one or more PDF files.", Glyphs.OpenFile, OpenFileCommand)]),
        };
    }

}
