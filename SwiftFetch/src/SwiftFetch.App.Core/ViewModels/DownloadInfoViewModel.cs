using System.Collections.ObjectModel;
using SwiftFetch.App.Core.Categories;
using SwiftFetch.App.Core.Formatting;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Http;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.App.Core.ViewModels;

public enum ProbeState { Idle, Probing, Ready, Failed }

public sealed record DownloadInfoOutcome(DownloadJob? Job, bool StartedNow)
{
    public static DownloadInfoOutcome Cancelled { get; } = new(null, false);
}

/// <summary>
/// "Download File Info" step of the Add-URL workflow: asks the server what the file is, lets the user adjust file name, folder, category,
/// connections and description, validates, previews the final path (duplicate names get "(1)") and finally creates the real download.
/// </summary>
public sealed class DownloadInfoViewModel : ObservableObject
{
    private readonly DownloadEngine _engine;
    private readonly CategoryService _cats;
    private readonly AppSettings _settings;
    private CancellationTokenSource? _cts;

    private ProbeState _state;
    private string? _error;
    private RemoteFileInfo? _info;
    private string _fileName;
    private string _directory;
    private bool _directoryEdited, _categoryChosen, _nameEdited;
    private Category _category;
    private bool _useAuth;
    private string _user, _password, _description = "";
    private int _connections;

    public DownloadInfoViewModel(DownloadEngine engine, CategoryService cats, AppSettings settings, AddUrlResult input)
    {
        _engine = engine; _cats = cats; _settings = settings;
        Url = input.Url.Trim();
        _useAuth = !string.IsNullOrEmpty(input.User);
        _user = input.User ?? ""; _password = input.Password ?? "";
        _connections = Uri.TryCreate(Url, UriKind.Absolute, out var uri)
            ? settings.MaxConnectionsFor(uri) : Math.Clamp(settings.DefaultMaxConnections, 1, 64);
        Categories = new ObservableCollection<Category>(new[] { CategoryService.General }.Concat(cats.Categories));
        _fileName = FileNames.Sanitize(Uri.TryCreate(Url, UriKind.Absolute, out var u) ? FileNames.FromUri(u) : null);
        _category = cats.Classify(_fileName);
        _directory = cats.DefaultDirectory(_category, BaseDirectory);
    }

    public string Url { get; }
    public ObservableCollection<Category> Categories { get; }
    public string BaseDirectory => string.IsNullOrWhiteSpace(_settings.DefaultDownloadDirectory) ? _engine.Options.DefaultDirectory : _settings.DefaultDownloadDirectory;

    // ---- probe results
    public ProbeState State { get => _state; private set { if (Set(ref _state, value)) { Raise(nameof(CanStart)); Raise(nameof(StatusText)); } } }
    public string? Error { get => _error; private set { if (Set(ref _error, value)) Raise(nameof(StatusText)); } }
    public RemoteFileInfo? Info => _info;
    public string SizeText => _info is null ? "" : _info.Size >= 0 ? UiFormat.Size(_info.Size, 3) : "Unknown";
    public string ResumeText => _info is null ? "(unknown)" : _info.AcceptsRanges ? "Yes" : "No";
    public string ContentType => _info?.ContentType ?? "";
    public string StatusText => State switch
    {
        ProbeState.Probing => "Connecting to the server...",
        ProbeState.Ready => "Ready to download.",
        ProbeState.Failed => Error ?? "The server could not be reached.",
        _ => ""
    };

    // ---- editable fields
    public bool UseAuthorization { get => _useAuth; set => Set(ref _useAuth, value); }
    public string User { get => _user; set => Set(ref _user, value); }
    public string Password { get => _password; set => Set(ref _password, value); }
    public string Description { get => _description; set => Set(ref _description, value); }
    public int Connections { get => _connections; set => Set(ref _connections, Math.Clamp(value, 1, 32)); }

    public string FileName
    {
        get => _fileName;
        set
        {
            if (!Set(ref _fileName, value ?? "")) return;
            _nameEdited = true;
            AfterNameChanged();
        }
    }

    public string Directory
    {
        get => _directory;
        set { if (Set(ref _directory, value ?? "")) { _directoryEdited = true; RaiseDerived(); } }
    }

    public Category Category
    {
        get => _category;
        set
        {
            if (value == null || !Set(ref _category, value)) return;
            _categoryChosen = true;
            if (!_directoryEdited) { _directory = _cats.DefaultDirectory(value, BaseDirectory); Raise(nameof(Directory)); }
            RaiseDerived();
        }
    }

    private void AfterNameChanged()
    {
        if (!_categoryChosen)
        {
            var c = _cats.Classify(_fileName);
            if (c != _category) { _category = c; Raise(nameof(Category)); }
            if (!_directoryEdited) { _directory = _cats.DefaultDirectory(_category, BaseDirectory); Raise(nameof(Directory)); }
        }
        RaiseDerived();
    }

    private void RaiseDerived() { Raise(nameof(ValidationError)); Raise(nameof(TargetPreview)); Raise(nameof(CanStart)); }

    private static readonly char[] WindowsInvalidNameChars = "<>:\"/\\|?*".ToCharArray().Concat(Enumerable.Range(0, 32).Select(i => (char)i)).ToArray();
    private static readonly char[] WindowsInvalidPathChars = "<>\"|?*".ToCharArray().Concat(Enumerable.Range(0, 32).Select(i => (char)i)).ToArray();
    private static bool IsFullPath(string p) => Path.IsPathFullyQualified(p) || System.Text.RegularExpressions.Regex.IsMatch(p, @"^[A-Za-z]:[\\/]") || p.StartsWith(@"\\\\");

    // ---- validation + preview
    public string? ValidationError
    {
        get
        {
            var name = _fileName.Trim();
            if (name.Length == 0) return "Enter a file name.";
            if (name.IndexOfAny(WindowsInvalidNameChars) >= 0) return "The file name contains characters that Windows does not allow: \\ / : * ? \" < > |";
            if (name.EndsWith('.') || name.EndsWith(' ')) return "The file name cannot end with a dot or a space.";
            var dir = _directory.Trim();
            if (dir.Length == 0) return "Choose a folder to save the file in.";
            if (dir.IndexOfAny(WindowsInvalidPathChars) >= 0 || !IsFullPath(dir)) return "The save folder must be a full path such as C:\\Downloads.";
            return null;
        }
    }

    /// <summary>Where the file will really end up (shows "name (1).ext" when the name is taken).</summary>
    public string TargetPreview
    {
        get
        {
            if (ValidationError != null) return "";
            try { return _engine.PreviewPath(Url, _directory.Trim(), FileNames.Sanitize(_fileName.Trim()), DuplicatePolicyFromSettings()); }
            catch (Exception) { return ""; }
        }
    }

    public string? DuplicateWarning
    {
        get
        {
            var same = _engine.Jobs.Select(j => j.Snapshot()).FirstOrDefault(r => string.Equals(r.Url, Uri.TryCreate(Url, UriKind.Absolute, out var u) ? u.AbsoluteUri : Url, StringComparison.OrdinalIgnoreCase));
            return same == null ? null : $"This address is already in the list ({same.FileName}).";
        }
    }

    public bool CanStart => State != ProbeState.Probing && ValidationError == null;

    private DuplicatePolicy DuplicatePolicyFromSettings() =>
        _settings.DuplicateLink == DuplicateLinkAction.Overwrite ? DuplicatePolicy.Overwrite : DuplicatePolicy.AutoRename;

    // ---- actions
    /// <summary>Asks the server. Safe to call again (e.g. after entering a password). Cancellation leaves the state at Idle.</summary>
    public async Task ProbeAsync(CancellationToken external = default)
    {
        _cts?.Cancel();
        var cts = _cts = CancellationTokenSource.CreateLinkedTokenSource(external);
        State = ProbeState.Probing; Error = null;
        try
        {
            var info = await _engine.ProbeAsync(Url, _useAuth ? _user : null, _useAuth ? _password : null, null, _settings.UserAgentForManualDownloads, cts.Token);
            if (cts.IsCancellationRequested) return;
            _info = info;
            if (!_nameEdited) { _fileName = info.SuggestedFileName; Raise(nameof(FileName)); AfterNameChanged(); }
            Raise(nameof(Info)); Raise(nameof(SizeText)); Raise(nameof(ResumeText)); Raise(nameof(ContentType));
            State = ProbeState.Ready;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { if (_state == ProbeState.Probing) State = ProbeState.Idle; }
        catch (Exception ex)
        {
            _info = null;
            Error = ProbeErrors.Describe(ex);
            if (ex is Engine.Errors.AuthenticationRequiredException) UseAuthorization = true;   // show the login fields
            State = ProbeState.Failed;
        }
    }

    public void CancelProbe() => _cts?.Cancel();

    /// <summary>Creates the real download. <paramref name="startNow"/>=false is "Download Later" (added in the Paused state).</summary>
    public async Task<DownloadInfoOutcome> StartAsync(bool startNow)
    {
        if (ValidationError is { } v) throw new InvalidOperationException(v);
        CancelProbe();
        startNow &= !_settings.OnlyAddToQueueWithoutStarting;
        var job = await _engine.AddAsync(new DownloadRequest
        {
            Url = Url,
            Username = _useAuth ? _user : null,
            Password = _useAuth ? _password : null,
            FileName = FileNames.Sanitize(_fileName.Trim()),
            DestinationDirectory = _directory.Trim(),
            MaxConnections = _connections,
            QueueId = 1,
            Description = string.IsNullOrWhiteSpace(_description) ? null : _description.Trim(),
            UserAgent = _settings.UserAgentForManualDownloads,
            DuplicatePolicy = DuplicatePolicyFromSettings(),
            StartImmediately = startNow
        });
        return new DownloadInfoOutcome(job, startNow);
    }
}
