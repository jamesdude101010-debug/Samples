using PocketPDF.Core.Documents;

namespace PocketPDF.Core.Abstractions;

public interface IRecentFilesStore
{
    LoadResult<IReadOnlyList<RecentFile>> Load();
    void Save(IReadOnlyList<RecentFile> files);

    /// <summary>Removes every stored copy, including backups, so cleared history does not linger.</summary>
    void Purge();
}
