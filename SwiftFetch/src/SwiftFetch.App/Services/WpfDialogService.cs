using System.Windows;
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
}
