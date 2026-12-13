namespace PocketPDF.Storage;

/// <summary>Resolves where local data lives. A "portable.flag" file beside the app selects portable mode.</summary>
public sealed class AppDataPaths
{
    public AppDataPaths(string root, bool isPortable = false)
    {
        Root = Path.GetFullPath(root);
        IsPortable = isPortable;
    }

    public string Root { get; }
    public bool IsPortable { get; }
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string RecentFilesFile => Path.Combine(Root, "recent-files.json");
    public string LogFolder => Path.Combine(Root, "logs");

    public static AppDataPaths Resolve(string appFolder, string? overrideRoot = null)
    {
        if (overrideRoot is not null) return new AppDataPaths(overrideRoot);
        if (File.Exists(Path.Combine(appFolder, "portable.flag")))
            return new AppDataPaths(Path.Combine(appFolder, "Data"), isPortable: true);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create);
        return new AppDataPaths(Path.Combine(local, "PocketPDF"));
    }
}
