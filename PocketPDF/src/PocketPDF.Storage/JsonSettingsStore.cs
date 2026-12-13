using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Settings;

namespace PocketPDF.Storage;

public sealed class JsonSettingsStore(AppDataPaths paths, IAppLog log) : ISettingsStore
{
    private readonly JsonFile<AppSettings> _file = new(paths.SettingsFile, log);

    private bool _storedDocumentPaths;

    public LoadResult<AppSettings> Load()
    {
        var result = _file.Load();
        var settings = (result.Value ?? new AppSettings()).Normalize();
        _storedDocumentPaths = (result.Value?.LastOpenDocuments?.Count ?? 0) > 0;
        return new(settings, result.Warning);
    }

    public void Save(AppSettings settings)
    {
        var clean = settings.Normalize();
        _file.Save(clean);
        // When document paths are removed, write twice so the backup does not keep them.
        if (_storedDocumentPaths && clean.LastOpenDocuments.Count == 0) _file.Save(clean);
        _storedDocumentPaths = clean.LastOpenDocuments.Count > 0;
    }
}
