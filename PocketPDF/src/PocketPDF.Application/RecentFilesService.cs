using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Documents;

namespace PocketPDF.Application;

/// <summary>Recent documents: pinned first, then newest. The limit applies to unpinned entries.</summary>
public sealed class RecentFilesService(IRecentFilesStore store, SettingsService settings, IAppLog log, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private List<RecentFile> _files = [];

    public IReadOnlyList<RecentFile> Files => _files;

    public event EventHandler? Changed;
    public event EventHandler<string>? SaveFailed;

    public string? Load()
    {
        var result = store.Load();
        var unique = result.Value.OrderByDescending(f => f.LastOpenedUtc).DistinctBy(f => f.Path, PathRules.Comparer);
        _files = Arrange(unique);
        return result.Warning;
    }

    public void Record(DocumentFileInfo info)
    {
        var existing = Find(info.FullPath);
        var entry = new RecentFile(info.FullPath, info.SizeBytes, _clock.GetUtcNow(), existing?.IsPinned ?? false);
        Commit(_files.Where(f => !PathRules.Same(f.Path, info.FullPath)).Prepend(entry));
    }

    public void Remove(string path) => Commit(_files.Where(f => !PathRules.Same(f.Path, path)));

    public void SetPinned(string path, bool pinned) =>
        Commit(_files.Select(f => PathRules.Same(f.Path, path) ? f with { IsPinned = pinned } : f));

    public void ApplyLimit() => Commit(_files);

    /// <summary>Removes all entries, pinned included, and deletes stored copies.</summary>
    public void Clear()
    {
        _files = [];
        Persist(store.Purge);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private RecentFile? Find(string path) => _files.FirstOrDefault(f => PathRules.Same(f.Path, path));

    private List<RecentFile> Arrange(IEnumerable<RecentFile> files)
    {
        var all = files.ToList();
        var pinned = all.Where(f => f.IsPinned).OrderByDescending(f => f.LastOpenedUtc);
        var others = all.Where(f => !f.IsPinned).OrderByDescending(f => f.LastOpenedUtc).Take(settings.Current.RecentFileLimit);
        return [.. pinned, .. others];
    }

    private void Commit(IEnumerable<RecentFile> files)
    {
        var next = Arrange(files);
        if (next.SequenceEqual(_files)) return;
        // When entries disappear, purge first so no backup keeps them.
        var removed = _files.Any(old => !next.Any(n => PathRules.Same(n.Path, old.Path)));
        _files = next;
        Persist(() =>
        {
            if (removed) store.Purge();
            store.Save(_files);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Persist(Action write)
    {
        try { write(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Error("Saving recent files failed", ex);
            SaveFailed?.Invoke(this, "The recent files list could not be saved. Check free disk space and access to the data folder.");
        }
    }
}
