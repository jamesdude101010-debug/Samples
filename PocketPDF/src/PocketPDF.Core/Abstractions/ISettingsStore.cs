using PocketPDF.Core.Settings;

namespace PocketPDF.Core.Abstractions;

public interface ISettingsStore
{
    LoadResult<AppSettings> Load();
    void Save(AppSettings settings);
}
