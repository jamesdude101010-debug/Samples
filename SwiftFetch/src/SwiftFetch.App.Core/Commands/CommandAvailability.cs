using SwiftFetch.Engine.Model;

namespace SwiftFetch.App.Core.Commands;

/// <summary>What the enable/disable logic needs to know about the window.</summary>
public sealed record SelectionContext(IReadOnlyList<DownloadState> SelectedStates, int ActiveCount, int CompletedCount)
{
    public static SelectionContext Empty { get; } = new(Array.Empty<DownloadState>(), 0, 0);
    public bool HasSelection => SelectedStates.Count > 0;
}

/// <summary>
/// Enable rules. Observed in the reference: with nothing selected Resume/Stop/Stop All/Delete and the whole File menu are disabled and
/// Pause All/Stop All are disabled with no active download (D1, D3, D4); with one *completed* download selected Delete is enabled while
/// Resume/Stop stay disabled (D7). Rules for combinations that were not captured are marked UNVERIFIED.
/// </summary>
public static class CommandAvailability
{
    private static bool IsActive(DownloadState s) => s is DownloadState.Connecting or DownloadState.Downloading or DownloadState.Finalizing;
    private static bool Resumable(DownloadState s) => s is DownloadState.Paused or DownloadState.Failed;

    public static bool IsEnabled(CommandId c, SelectionContext x) => c switch
    {
        CommandId.Resume or CommandId.DownloadNow => x.SelectedStates.Any(Resumable),
        CommandId.Stop or CommandId.StopDownload => x.SelectedStates.Any(s => IsActive(s) || s == DownloadState.Queued),
        CommandId.Delete or CommandId.Remove => x.HasSelection,
        CommandId.Redownload => x.SelectedStates.Any(s => s is DownloadState.Completed or DownloadState.Failed),   // UNVERIFIED
        CommandId.StopAll or CommandId.PauseAll => x.ActiveCount > 0,
        CommandId.DeleteAllCompleted or CommandId.DeleteCompleted => x.CompletedCount > 0,                          // UNVERIFIED for 0 completed
        _ => true
    };
}
