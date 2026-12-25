using System.Windows;
using Microsoft.Win32;
using System.IO;
using System.Text;
using SwiftFetch.App.Core.Services;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.App.Dialogs;
using SwiftFetch.Engine.Core;

namespace SwiftFetch.App.Services;

public sealed class WpfDialogService : IDialogService
{
    private static Window? Owner => Application.Current?.MainWindow;

    public Task<AddUrlResult?> ShowAddUrlAsync()
    {
        var w = new AddUrlWindow { Owner = Owner };
        return Task.FromResult(w.ShowDialog() == true ? w.Result : null);
    }

    public Task<DownloadInfoOutcome> ShowDownloadInfoAsync(DownloadInfoViewModel vm)
    {
        var w = new DownloadInfoWindow(vm) { Owner = Owner };
        w.ShowDialog();
        return Task.FromResult(w.Outcome);
    }

    public void ShowDownloadStatus(DownloadJob job) => new DownloadStatusWindow(job, App.Host.Settings, App.Host.Engine) { Owner = Owner }.Show();

    public DeleteChoice AskDelete(int count, bool anyUnfinished, bool anyCompleted)
    {
        var w = new ChoiceWindow(
            "Delete",
            count == 1 ? "Remove the selected download from the list?" : $"Remove the {count} selected downloads from the list?",
            anyUnfinished ? "Partial data of unfinished downloads is always deleted." : "",
            offerFileDeletion: anyCompleted) { Owner = Owner };
        w.ShowDialog();
        return w.Choice;
    }

    public Task<string?> PromptFindAsync(string? previous)
    {
        var w = new InputWindow("Find", "Find what:", previous ?? "") { Owner = Owner };
        return Task.FromResult(w.ShowDialog() == true ? w.Value : null);
    }

    public void ShowMessage(string title, string text) => MessageBox.Show(Owner, text, title, MessageBoxButton.OK, MessageBoxImage.Information);

    public void RequestExit() => Application.Current.Shutdown();
    public void ShowOptions()
    {
        var window = new OptionsWindow(App.Host.Settings) { Owner = Owner };
        if (window.ShowDialog() == true)
        {
            App.Host.Settings.CopyFrom(window.EditedSettings);
            App.Host.Engine.Options.DefaultDirectory = string.IsNullOrWhiteSpace(App.Host.Settings.DefaultDownloadDirectory)
                ? App.Host.Engine.Options.DefaultDirectory
                : App.Host.Settings.DefaultDownloadDirectory;
            App.Host.Engine.Options.DefaultMaxConnections = App.Host.Settings.DefaultMaxConnections;
            App.Host.Engine.Options.SetFileTimeFromServer = App.Host.Settings.SetFileDateFromServer;
            App.Host.Engine.Options.UserAgent = App.Host.Settings.UserAgentForManualDownloads;
            App.Host.SaveConfiguration();
        }
    }
    public void ShowScheduler()
    {
        var window = new SchedulerWindow(App.Host.Scheduler, App.Host.Queues, App.Host.Engine) { Owner = Owner };
        window.ShowDialog();
    }

    public Task<string?> PromptBatchAsync(string? previous)
    {
        var window = new InputWindow("Add Batch Download",
            "URL pattern (for example file[001-100].jpg):", previous ?? "");
        window.Owner = Owner;
        return Task.FromResult(window.ShowDialog() == true ? window.Value : null);
    }

    public Task<string?> PromptClipboardBatchAsync()
    {
        var text = Clipboard.GetText(TextDataFormat.Text)?.Trim();
        if (string.IsNullOrWhiteSpace(text)) return Task.FromResult<string?>(null);
        return Task.FromResult<string?>(text);
    }

    public void ShowGrabber()
    {
        var window = new GrabberWindow(App.Host.Grabber) { Owner = Owner };
        window.ShowDialog();
    }

    public void ShowSpeedLimiter()
    {
        var window = new InputWindow("Speed Limiter", "Global speed limit (KB/sec, 0 = unlimited):",
            App.Host.Settings.DownloadLimitMegabytes > 0 ? "" : "0");
        window.Owner = Owner;
        if (window.ShowDialog() != true) return;
        if (int.TryParse(window.Value, out var kbps) && kbps >= 0)
            App.Host.Engine.SetGlobalSpeedLimit(kbps * 1024L);
    }

    public void ExportDownloads()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export SwiftFetch Downloads",
            Filter = "JSON download list (*.json)|*.json",
            FileName = "swiftfetch-downloads.json"
        };
        if (dialog.ShowDialog(Owner) != true) return;
        var entries = App.Host.Engine.Jobs.Select(job =>
        {
            var record = job.Snapshot();
            return new DownloadExportEntry
            {
                Url = record.Url,
                FileName = record.FileName,
                Directory = record.Directory,
                Description = record.Description
            };
        });
        File.WriteAllText(dialog.FileName, DownloadImportExport.Export(entries), new UTF8Encoding(false));
    }

    public Task<string?> PromptImportAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import SwiftFetch Downloads",
            Filter = "JSON download list (*.json)|*.json"
        };
        return Task.FromResult(dialog.ShowDialog(Owner) == true
            ? File.ReadAllText(dialog.FileName)
            : null);
    }

    public void ShowQueueStart(bool start)
    {
        if (start) App.Host.Engine.ResumeQueue(1);
        else _ = App.Host.Engine.PauseQueueAsync(1);
    }

    public void ShowHelp(string topic) =>
        ShowMessage("SwiftFetch Help", topic switch
        {
            "scheduler" => "Use Scheduler to start or stop download queues at configured times.",
            "grabber" => "Site Grabber crawls a start page up to the configured depth and file filters.",
            "tutorials" => "Add a URL, review file information, then start or schedule the download.",
            _ => "SwiftFetch Help — use the Tasks, File, Downloads, View and Help menus."
        });

    public void StartDropTarget() => ShowMessage("Drop Target", "Drag URLs onto the SwiftFetch window to add them.");
    public void ToggleTray(bool visible) => ShowMessage("Tray Icon", visible
        ? "SwiftFetch tray integration is enabled." : "SwiftFetch tray integration is disabled.");
    public void ToggleDarkMode(bool enabled) => ShowMessage("Dark Mode", enabled
        ? "Dark mode will be applied at the next application start." : "Light mode will be applied at the next application start.");
    public void CheckForUpdates() => ShowMessage("Check for Updates", "This build does not connect to an update service.");
}
