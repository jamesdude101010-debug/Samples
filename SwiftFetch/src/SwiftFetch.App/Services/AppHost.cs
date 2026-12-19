using SwiftFetch.App.Core.Categories;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;
using SwiftFetch.Storage.Sqlite;
using System.IO;

namespace SwiftFetch.App.Services;

/// <summary>Composition root: database, settings, engine, categories.</summary>
public sealed class AppHost
{
    public required SqliteDownloadStore Store { get; init; }
    public required AppSettingsService SettingsService { get; init; }
    public required AppSettings Settings { get; init; }
    public required DownloadEngine Engine { get; init; }
    public required CategoryService Categories { get; init; }
    public required string DataDirectory { get; init; }

    private sealed class Backend : ISettingsBackend
    {
        private readonly SqliteDownloadStore _s; public Backend(SqliteDownloadStore s) => _s = s;
        public string? Get(string key) => _s.GetSetting(key);
        public void Set(string key, string value) => _s.SetSetting(key, value);
    }

    public static AppHost Create(string? dataDirectory = null, string? downloadsDirectory = null)
    {
        var data = dataDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SwiftFetch");
        Directory.CreateDirectory(data);
        var store = new SqliteDownloadStore(Path.Combine(data, "swiftfetch.db"));
        var svc = new AppSettingsService(new Backend(store));
        var settings = svc.Load();
        var downloads = downloadsDirectory ?? (string.IsNullOrWhiteSpace(settings.DefaultDownloadDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
            : settings.DefaultDownloadDirectory);
        var engine = new DownloadEngine(store, new EngineOptions
        {
            DefaultDirectory = downloads,
            DefaultMaxConnections = settings.DefaultMaxConnections,
            SetFileTimeFromServer = settings.SetFileDateFromServer,
            UserAgent = settings.UserAgentForManualDownloads
        });
        engine.LoadAsync().GetAwaiter().GetResult();
        return new AppHost { Store = store, SettingsService = svc, Settings = settings, Engine = engine, Categories = new CategoryService(), DataDirectory = data };
    }

    public MainViewModel CreateMainViewModel(IDialogService dialogs) =>
        new(Engine, Categories, Settings, dialogs, new WpfDispatcher());

    public async Task ShutdownAsync()
    {
        SettingsService.Save(Settings);
        await Engine.ShutdownAsync();
        Store.Dispose();
    }
}
