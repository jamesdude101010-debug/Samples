using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Settings;

namespace PocketPDF.Application;

/// <summary>Holds the current settings. Changes apply immediately and are saved straight away.</summary>
public sealed class SettingsService(ISettingsStore store, IAppLog log)
{
    private readonly Lock _gate = new();

    public AppSettings Current { get; private set; } = new();

    public event EventHandler? Changed;

    /// <summary>Raised when a change could not be written to disk.</summary>
    public event EventHandler<string>? SaveFailed;

    public string? Load()
    {
        var result = store.Load();
        Current = result.Value;
        return result.Warning;
    }

    public void Update(Func<AppSettings, AppSettings> change)
    {
        string? failure = null;
        lock (_gate)
        {
            var next = change(Current).Normalize();
            if (Equivalent(next, Current)) return;
            Current = next;
            try { store.Save(next); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.Error("Saving settings failed", ex);
                failure = "Settings could not be saved. Check free disk space and access to the data folder.";
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
        if (failure is not null) SaveFailed?.Invoke(this, failure);
    }

    private static bool Equivalent(AppSettings a, AppSettings b) =>
        a with { LastOpenDocuments = [] } == b with { LastOpenDocuments = [] }
        && a.LastOpenDocuments.SequenceEqual(b.LastOpenDocuments);
}
