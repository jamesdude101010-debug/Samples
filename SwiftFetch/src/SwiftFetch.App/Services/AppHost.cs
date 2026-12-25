using SwiftFetch.App.Core.Categories;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.App.Core.Services;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;
using SwiftFetch.Storage.Sqlite;
using System.IO;
using System.Net;
using System.Text.Json.Nodes;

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
    public BrowserBridgeServer? Bridge { get; private set; }
    public DpapiSecretProtector SecretProtector { get; } = new();
    public QueueService Queues { get; private set; } = new();
    public SchedulerService Scheduler { get; private set; } = new();
    public GrabberService Grabber { get; private set; } = new();
    private Timer? _schedulerTimer;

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
            UserAgent = settings.UserAgentForManualDownloads,
            UseSystemProxy = settings.Proxy.Mode == ProxyMode.System,
            Proxy = CreateProxy(settings.Proxy)
        });
        engine.LoadAsync().GetAwaiter().GetResult();
        var host = new AppHost
        {
            Store = store,
            SettingsService = svc,
            Settings = settings,
            Engine = engine,
            Categories = new CategoryService(),
            DataDirectory = data,
            Queues = new QueueService(settings.Queues),
            Scheduler = new SchedulerService(),
            Grabber = new GrabberService(engine, settings.GrabberProjects)
        };
        foreach (var schedule in settings.Schedules) host.Scheduler.Add(schedule);
        host.Scheduler.Changed += host.SaveConfiguration;
        host.Queues.Changed += () =>
        {
            host.Engine.SetQueueConcurrencyLimits(host.Queues.Queues.Select(q => new KeyValuePair<long, int>(q.Id, q.MaxConcurrent)));
            host.SaveConfiguration();
        };
        host.Grabber.Changed += host.SaveConfiguration;
        host.Scheduler.Started += schedule =>
        {
            if (schedule.QueueId is { } queueId) host.Engine.ResumeQueue(queueId);
            if (schedule.SpeedLimitBytesPerSecond > 0) host.Engine.SetGlobalSpeedLimit(schedule.SpeedLimitBytesPerSecond);
        };
        host.Scheduler.Stopped += schedule =>
        {
            if (schedule.QueueId is { } queueId) _ = host.Engine.PauseQueueAsync(queueId);
            _ = host.Scheduler.ExecuteFinishActionAsync(schedule.OnFinish, schedule.ForceFinishAction);
        };
        host.Engine.SetQueueConcurrencyLimits(host.Queues.Queues.Select(q => new KeyValuePair<long, int>(q.Id, q.MaxConcurrent)));
        host._schedulerTimer = new Timer(_ => host.Scheduler.Tick(DateTimeOffset.Now), null, TimeSpan.Zero, TimeSpan.FromSeconds(15));
        host.Bridge = new BrowserBridgeServer(async message =>
        {
            var type = message["type"]?.GetValue<string>() ?? "";
            var id = message["id"]?.GetValue<string>() ?? "";
            var reply = new System.Text.Json.Nodes.JsonObject
            {
                ["v"] = 1,
                ["id"] = id
            };
            if (type == "hello")
            {
                reply["type"] = "hello.ok";
                reply["hostVersion"] = "1.0";
                reply["appRunning"] = true;
            }
            else if (type == "download.add")
            {
                var url = message["url"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(url))
                {
                    reply["type"] = "error"; reply["code"] = "invalid_url";
                }
                else if (!Uri.TryCreate(url, UriKind.Absolute, out var captureUri)
                    || !CaptureFilter.ShouldAutoStart(captureUri, message["fileName"]?.GetValue<string>(), settings))
                {
                    reply["type"] = "download.ignored";
                    reply["ok"] = false;
                }
                else
                {
                    var job = await host.Engine.AddAsync(new DownloadRequest
                    {
                        Url = url,
                        Referrer = message["referrer"]?.GetValue<string>(),
                        UserAgent = message["userAgent"]?.GetValue<string>() ?? settings.UserAgentForManualDownloads,
                        Cookies = message["cookies"]?.GetValue<string>(),
                        DestinationDirectory = settings.DefaultDownloadDirectory,
                        FileName = message["fileName"]?.GetValue<string>(),
                        MaxConnections = Uri.TryCreate(url, UriKind.Absolute, out var uri)
                            ? settings.MaxConnectionsFor(uri) : settings.DefaultMaxConnections,
                        QueueId = 1
                    });
                    reply["type"] = "download.added";
                    reply["downloadId"] = job.Id;
                    reply["ok"] = true;
                }
            }
            else if (type == "download.query")
            {
                reply["type"] = "download.query";
                reply["downloads"] = new JsonArray(host.Engine.Jobs.Select(j =>
                {
                    var snapshot = j.Snapshot();
                    return JsonValue.Create(new { id = snapshot.Id, state = snapshot.State.ToString(), progress = j.GetProgress().Fraction });
                }).ToArray());
            }
            else
            {
                reply["type"] = "error"; reply["code"] = "unsupported_type";
            }
            return reply;
        });
        host.Bridge.Start();
        return host;
    }

    public MainViewModel CreateMainViewModel(IDialogService dialogs) =>
        new(Engine, Categories, Settings, dialogs, new WpfDispatcher());

    public void SaveConfiguration()
    {
        Settings.Queues = Queues.Queues.ToList();
        Settings.Schedules = Scheduler.Schedules.ToList();
        Settings.GrabberProjects = Grabber.Projects.ToList();
        SettingsService.Save(Settings);
    }

    private static IWebProxy? CreateProxy(ProxySettings settings)
    {
        if (settings.Mode != ProxyMode.Manual || string.IsNullOrWhiteSpace(settings.Host) || settings.Port is < 1 or > 65535)
            return null;
        var proxy = new WebProxy(new UriBuilder(Uri.UriSchemeHttp, settings.Host.Trim(), settings.Port).Uri);
        if (!string.IsNullOrEmpty(settings.UserName))
            proxy.Credentials = new NetworkCredential(settings.UserName, settings.Password);
        return proxy;
    }

    public async Task ShutdownAsync()
    {
        _schedulerTimer?.Dispose();
        SaveConfiguration();
        if (Bridge != null) await Bridge.DisposeAsync();
        Grabber.Dispose();
        await Engine.ShutdownAsync();
        Store.Dispose();
    }
}
