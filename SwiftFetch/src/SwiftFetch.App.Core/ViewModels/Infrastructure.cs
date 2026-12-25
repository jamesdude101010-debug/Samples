using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace SwiftFetch.App.Core.ViewModels;

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value; Raise(name); return true;
    }
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute; private readonly Func<bool>? _can;
    public RelayCommand(Action execute, Func<bool>? can = null) { _execute = execute; _can = can; }
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => _can?.Invoke() ?? true;
    public void Execute(object? parameter) => _execute();
    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

/// <summary>Marshals engine-thread callbacks onto the UI thread (WPF: Dispatcher.BeginInvoke).</summary>
public interface IUiDispatcher { void Post(Action action); }
/// <summary>Runs callbacks inline but one at a time, like a UI thread would (used by tests and tools).</summary>
public sealed class ImmediateDispatcher : IUiDispatcher
{
    private static readonly object Gate = new();
    public void Post(Action action) { lock (Gate) action(); }
}

public sealed record AddUrlResult(string Url, string? User, string? Password);
public enum DeleteChoice { Cancel, ListOnly, ListAndFiles }

/// <summary>Everything the view-model needs from the windowing layer. WPF implements it; tests use a fake.</summary>
public interface IDialogService
{
    Task<AddUrlResult?> ShowAddUrlAsync();
    /// <summary>Shows the "Download File Info" step; the window drives <see cref="DownloadInfoViewModel"/> and returns what the user chose.</summary>
    Task<DownloadInfoOutcome> ShowDownloadInfoAsync(DownloadInfoViewModel vm);
    void ShowDownloadStatus(SwiftFetch.Engine.Core.DownloadJob job);
    DeleteChoice AskDelete(int count, bool anyUnfinished, bool anyCompleted);
    Task<string?> PromptFindAsync(string? previous);
    void ShowMessage(string title, string text);
    void RequestExit();
    void ShowOptions() { }
    void ShowScheduler() { }
    Task<string?> PromptBatchAsync(string? previous) => Task.FromResult<string?>(null);
    Task<string?> PromptClipboardBatchAsync() => Task.FromResult<string?>(null);
    void ShowGrabber() { }
    void ShowSpeedLimiter() { }
    void ExportDownloads() { }
    Task<string?> PromptImportAsync() => Task.FromResult<string?>(null);
    void ShowQueueStart(bool start) { }
    void ShowHelp(string topic) { }
    void StartDropTarget() { }
    void ToggleTray(bool visible) { }
    void ToggleDarkMode(bool enabled) { }
    void CheckForUpdates() { }
}
