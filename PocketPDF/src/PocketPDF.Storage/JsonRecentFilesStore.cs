using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Documents;

namespace PocketPDF.Storage;

public sealed class JsonRecentFilesStore(AppDataPaths paths, IAppLog log) : IRecentFilesStore
{
    private readonly JsonFile<List<RecentFile>> _file = new(paths.RecentFilesFile, log);

    public LoadResult<IReadOnlyList<RecentFile>> Load()
    {
        var result = _file.Load();
        var valid = (result.Value ?? []).Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Path)).ToArray();
        return new(valid, result.Warning);
    }

    public void Save(IReadOnlyList<RecentFile> files) => _file.Save([.. files]);

    public void Purge() => _file.Delete();
}
