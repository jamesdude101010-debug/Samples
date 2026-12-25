using System.Text.Json;
using System.Text.Json.Serialization;
using SwiftFetch.App.Core.Services;

namespace SwiftFetch.App.Core.Settings;

public enum DuplicateLinkAction
{
    /// <summary>Observed default: "Show a dialog and ask what to do."</summary>
    AskWithDialog,
    // The other entries of the reference drop-down were not captured (UNVERIFIED); these are our equivalents.
    AddWithNumberedName,
    Overwrite,
    Skip
}

public enum ProxyMode { None, System, AutoConfigScript, Manual }

public sealed class ProxySettings
{
    public ProxyMode Mode { get; set; } = ProxyMode.None;          // observed default: "No proxy/socks"
    public bool UseBrowserProxyOnErrors { get; set; } = true;       // observed checked
    public string ScriptAddress { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public bool ForHttp { get; set; }
    public bool ForHttps { get; set; }
    public bool ForFtp { get; set; }
    public bool FtpPassiveMode { get; set; }
}

public sealed class ConnectionException { public string Server { get; set; } = ""; public int Connections { get; set; } }
public sealed class SiteLogin { public string Site { get; set; } = ""; public string User { get; set; } = ""; public string Password { get; set; } = ""; }
public sealed class SoundEvent { public bool Enabled { get; set; } public string File { get; set; } = ""; }

public sealed class DialUpSettings
{
    public bool UseWindowsDialUp { get; set; }
    public string Connection { get; set; } = "";
    public string UserName { get; set; } = "";
    public string Password { get; set; } = "";
    public bool SavePassword { get; set; }
    public int RedialAttempts { get; set; }          // 0 = endlessly (observed label)
    public int RedialSeconds { get; set; } = 30;
}

/// <summary>
/// Every option of the reference "Configuration" dialog with the defaults visible in the screenshots.
/// Persisted as one JSON document (settings table, key <see cref="AppSettingsService.Key"/>).
/// </summary>
public sealed class AppSettings
{
    // ---- General
    public bool LaunchOnStartup { get; set; } = true;
    public bool AutoStartClipboardUrls { get; set; }
    public List<string> CaptureBrowsers { get; set; } = new() { "Apple Safari", "Brave Browser", "Google Chrome", "Internet Explorer", "Microsoft Edge", "Microsoft Edge Legacy", "Mozilla Firefox" };
    public List<string> DisabledBrowsers { get; set; } = new();
    // ---- File types
    public string AutoStartFileTypes { get; set; } =
        "3GP 7Z AAC ACE AIF APK ARJ ASF AVI BIN BZ2 EXE GZ GZIP IMG ISO LZH M4A M4V MKV MOV MP3 MP4 MPA MPE MPEG MPG MSI MSU OGG OGV PDF PLJ PPS PPT QT R0* R1* RA RAR RM RMVB SEA SIT SITX TAR TIF TIFF WAV WMA WMV Z ZIP";
    public string ExcludedSites { get; set; } =
        "*.update.microsoft.com download.windowsupdate.com *.download.windowsupdate.com siteseal.thawte.com ecom.cimetz.com *.voice2page.com";
    public List<string> ExcludedAddresses { get; set; } = new();
    [JsonIgnore]
    public string ExcludedAddressesText
    {
        get => string.Join(Environment.NewLine, ExcludedAddresses);
        set => ExcludedAddresses = (value ?? "").Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
    }
    // ---- Save to
    public string DefaultDownloadDirectory { get; set; } = "";              // "" = <user>\Downloads
    public bool RememberLastFolderPerCategory { get; set; } = true;          // "Change folder for category on last selected"
    public bool SetFileDateFromServer { get; set; }
    public string TemporaryDirectory { get; set; } = "";                    // "" = %APPDATA%\SwiftFetch\Temp
    // ---- Downloads
    public bool ShowStartDownloadDialog { get; set; } = true;
    public bool OnlyAddToQueueWithoutStarting { get; set; }
    public bool ShowDownloadCompleteDialog { get; set; } = true;
    public bool StartImmediatelyWhileInfoDialogOpen { get; set; } = true;
    public bool ShowQueuePanelOnDownloadLater { get; set; } = true;
    public bool ShowQueuePanelOnClosingBatchDialogs { get; set; } = true;
    public bool IgnoreModificationTimeOnResume { get; set; }
    public DuplicateLinkAction DuplicateLink { get; set; } = DuplicateLinkAction.AskWithDialog;
    public string UserAgentForManualDownloads { get; set; } = "Mozilla/5.0 (Windows NT 6.1; Trident/7.0; rv:11.0) like Gecko";
    // ---- Connection
    public int DefaultMaxConnections { get; set; } = 16;                    // observed default
    public List<ConnectionException> ConnectionExceptions { get; set; } = new();
    public bool DownloadLimitsEnabled { get; set; }
    public int DownloadLimitMegabytes { get; set; } = 200;
    public int DownloadLimitHours { get; set; } = 5;
    public bool WarnBeforeStoppingOnLimit { get; set; } = true;
    // ---- Proxy / Socks, Sites logins, Dial-up, Sounds
    public ProxySettings Proxy { get; set; } = new();
    public List<SiteLogin> SiteLogins { get; set; } = new();
    public DialUpSettings DialUp { get; set; } = new();
    public SoundEvent SoundDownloadComplete { get; set; } = new();
    public SoundEvent SoundDownloadFailed { get; set; } = new();
    public SoundEvent SoundQueueStarted { get; set; } = new();
    public SoundEvent SoundQueueStopped { get; set; } = new();
    // ---- View menu
    public bool DarkMode { get; set; }                                       // reference default is ON; ours is OFF until a dark theme is implemented
    public bool CategoriesVisible { get; set; } = true;
    public string Language { get; set; } = "en";
    public List<DownloadQueue> Queues { get; set; } = new();
    public List<Schedule> Schedules { get; set; } = new();
    public List<GrabberProject> GrabberProjects { get; set; } = new();

    public int MaxConnectionsFor(Uri uri)
    {
        foreach (var exception in ConnectionExceptions)
        {
            var server = exception.Server.Trim();
            if (server.StartsWith("*.", StringComparison.Ordinal))
            {
                var suffix = server[1..];
                if (uri.Host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return Math.Clamp(exception.Connections, 1, 64);
            }
            else if (string.Equals(uri.Host, server, StringComparison.OrdinalIgnoreCase))
                return Math.Clamp(exception.Connections, 1, 64);
        }
        return Math.Clamp(DefaultMaxConnections, 1, 64);
    }

    public void CopyFrom(AppSettings source)
    {
        LaunchOnStartup = source.LaunchOnStartup;
        AutoStartClipboardUrls = source.AutoStartClipboardUrls;
        CaptureBrowsers = new(source.CaptureBrowsers);
        DisabledBrowsers = new(source.DisabledBrowsers);
        AutoStartFileTypes = source.AutoStartFileTypes;
        ExcludedSites = source.ExcludedSites;
        ExcludedAddresses = new(source.ExcludedAddresses);
        DefaultDownloadDirectory = source.DefaultDownloadDirectory;
        RememberLastFolderPerCategory = source.RememberLastFolderPerCategory;
        SetFileDateFromServer = source.SetFileDateFromServer;
        TemporaryDirectory = source.TemporaryDirectory;
        ShowStartDownloadDialog = source.ShowStartDownloadDialog;
        OnlyAddToQueueWithoutStarting = source.OnlyAddToQueueWithoutStarting;
        ShowDownloadCompleteDialog = source.ShowDownloadCompleteDialog;
        StartImmediatelyWhileInfoDialogOpen = source.StartImmediatelyWhileInfoDialogOpen;
        ShowQueuePanelOnDownloadLater = source.ShowQueuePanelOnDownloadLater;
        ShowQueuePanelOnClosingBatchDialogs = source.ShowQueuePanelOnClosingBatchDialogs;
        IgnoreModificationTimeOnResume = source.IgnoreModificationTimeOnResume;
        DuplicateLink = source.DuplicateLink;
        UserAgentForManualDownloads = source.UserAgentForManualDownloads;
        DefaultMaxConnections = source.DefaultMaxConnections;
        ConnectionExceptions = source.ConnectionExceptions.Select(x => new ConnectionException { Server = x.Server, Connections = x.Connections }).ToList();
        DownloadLimitsEnabled = source.DownloadLimitsEnabled;
        DownloadLimitMegabytes = source.DownloadLimitMegabytes;
        DownloadLimitHours = source.DownloadLimitHours;
        WarnBeforeStoppingOnLimit = source.WarnBeforeStoppingOnLimit;
        Proxy = new ProxySettings
        {
            Mode = source.Proxy.Mode,
            UseBrowserProxyOnErrors = source.Proxy.UseBrowserProxyOnErrors,
            ScriptAddress = source.Proxy.ScriptAddress,
            Host = source.Proxy.Host,
            Port = source.Proxy.Port,
            UserName = source.Proxy.UserName,
            Password = source.Proxy.Password,
            ForHttp = source.Proxy.ForHttp,
            ForHttps = source.Proxy.ForHttps,
            ForFtp = source.Proxy.ForFtp,
            FtpPassiveMode = source.Proxy.FtpPassiveMode
        };
        SiteLogins = source.SiteLogins.Select(x => new SiteLogin { Site = x.Site, User = x.User, Password = x.Password }).ToList();
        DialUp = new DialUpSettings
        {
            UseWindowsDialUp = source.DialUp.UseWindowsDialUp,
            Connection = source.DialUp.Connection,
            UserName = source.DialUp.UserName,
            Password = source.DialUp.Password,
            SavePassword = source.DialUp.SavePassword,
            RedialAttempts = source.DialUp.RedialAttempts,
            RedialSeconds = source.DialUp.RedialSeconds
        };
        SoundDownloadComplete = new SoundEvent { Enabled = source.SoundDownloadComplete.Enabled, File = source.SoundDownloadComplete.File };
        SoundDownloadFailed = new SoundEvent { Enabled = source.SoundDownloadFailed.Enabled, File = source.SoundDownloadFailed.File };
        SoundQueueStarted = new SoundEvent { Enabled = source.SoundQueueStarted.Enabled, File = source.SoundQueueStarted.File };
        SoundQueueStopped = new SoundEvent { Enabled = source.SoundQueueStopped.Enabled, File = source.SoundQueueStopped.File };
        DarkMode = source.DarkMode;
        CategoriesVisible = source.CategoriesVisible;
        Language = source.Language;
        Queues = source.Queues.Select(x => x with { }).ToList();
        Schedules = source.Schedules.Select(x => new Schedule
        {
            Id = x.Id,
            Name = x.Name,
            QueueId = x.QueueId,
            Enabled = x.Enabled,
            StartTime = x.StartTime,
            StopTime = x.StopTime,
            Days = x.Days.ToArray(),
            RunOnce = x.RunOnce,
            MaxConcurrent = x.MaxConcurrent,
            SpeedLimitBytesPerSecond = x.SpeedLimitBytesPerSecond,
            OnFinish = x.OnFinish,
            ForceFinishAction = x.ForceFinishAction
        }).ToList();
        GrabberProjects = source.GrabberProjects.Select(x => new GrabberProject
        {
            Id = x.Id,
            Name = x.Name,
            StartUrl = x.StartUrl,
            Depth = x.Depth,
            FileTypes = x.FileTypes,
            MaximumFileSize = x.MaximumFileSize,
            DestinationDirectory = x.DestinationDirectory,
            Enabled = x.Enabled,
            QueueId = x.QueueId
        }).ToList();
    }
}

public interface ISettingsBackend
{
    string? Get(string key);
    void Set(string key, string value);
}

public sealed class InMemorySettingsBackend : ISettingsBackend
{
    private readonly Dictionary<string, string> _d = new();
    public string? Get(string key) => _d.GetValueOrDefault(key);
    public void Set(string key, string value) => _d[key] = value;
}

public sealed class AppSettingsService
{
    public const string Key = "app.settings.v1";
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ISettingsBackend _backend;
    public AppSettingsService(ISettingsBackend backend) => _backend = backend;

    /// <summary>True when stored JSON existed but could not be read (defaults were returned instead).</summary>
    public bool LastLoadWasCorrupt { get; private set; }
    public event Action<AppSettings>? Saved;

    public AppSettings Load()
    {
        LastLoadWasCorrupt = false;
        var raw = _backend.Get(Key);
        if (string.IsNullOrWhiteSpace(raw)) return new AppSettings();
        try { return JsonSerializer.Deserialize<AppSettings>(raw, Json) ?? new AppSettings(); }
        catch (JsonException) { LastLoadWasCorrupt = true; return new AppSettings(); }
    }

    public void Save(AppSettings s)
    {
        _backend.Set(Key, JsonSerializer.Serialize(s, Json));
        Saved?.Invoke(s);
    }
}
