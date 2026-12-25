using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Net;
using System.Net.Http;
using System.Text;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.App.Core.Services;

public sealed record DownloadQueue(long Id, string Name, bool IsMain, int MaxConcurrent, bool Synchronized);

public sealed class QueueService
{
    private readonly ConcurrentDictionary<long, DownloadQueue> _queues = new();
    private long _nextId = 2;

    public QueueService(IEnumerable<DownloadQueue>? queues = null)
    {
        _queues[1] = new DownloadQueue(1, "Main download queue", true, 0, false);
        _queues[2] = new DownloadQueue(2, "Synchronization queue", true, 0, true);
        foreach (var queue in queues ?? Array.Empty<DownloadQueue>())
        {
            if (queue.Id <= 2) _queues[queue.Id] = queue;
            else _queues[queue.Id] = queue;
            _nextId = Math.Max(_nextId, queue.Id);
        }
    }

    public IReadOnlyCollection<DownloadQueue> Queues => _queues.Values.OrderBy(q => q.Id).ToArray();
    public event Action? Changed;

    public DownloadQueue Add(string name, int maxConcurrent = 0, bool synchronized = false)
    {
        var id = Interlocked.Increment(ref _nextId);
        var queue = new DownloadQueue(id, name, false, Math.Max(0, maxConcurrent), synchronized);
        _queues[id] = queue;
        Changed?.Invoke();
        return queue;
    }

    public bool Update(DownloadQueue queue)
    {
        if (!_queues.TryGetValue(queue.Id, out var current)) return false;
        var updated = _queues.TryUpdate(queue.Id, queue, current);
        if (updated) Changed?.Invoke();
        return updated;
    }
    public bool Remove(long id)
    {
        var removed = id > 2 && _queues.TryRemove(id, out _);
        if (removed) Changed?.Invoke();
        return removed;
    }
    public DownloadQueue? Get(long id) => _queues.TryGetValue(id, out var queue) ? queue : null;
}

public enum ScheduleFinishAction { None, ExitApp, HangUp, Sleep, Hibernate, Shutdown }

public sealed class Schedule
{
    public long Id { get; set; }
    public string Name { get; set; } = "Schedule";
    public long? QueueId { get; set; }
    public bool Enabled { get; set; } = true;
    public TimeSpan? StartTime { get; set; }
    public TimeSpan? StopTime { get; set; }
    public DayOfWeek[] Days { get; set; } = Enum.GetValues<DayOfWeek>();
    public DateTimeOffset? RunOnce { get; set; }
    public int MaxConcurrent { get; set; }
    public int SpeedLimitBytesPerSecond { get; set; }
    public ScheduleFinishAction OnFinish { get; set; }
    public bool ForceFinishAction { get; set; }
}

public sealed class SchedulerService
{
    private readonly object _gate = new();
    private readonly List<Schedule> _schedules = new();
    private readonly HashSet<long> _active = new();
    private readonly HashSet<long> _firedOnce = new();
    public IReadOnlyList<Schedule> Schedules { get { lock (_gate) return _schedules.ToArray(); } }

    public event Action<Schedule>? Started;
    public event Action<Schedule>? Stopped;
    public event Action? Changed;

    public void Add(Schedule schedule)
    {
        lock (_gate)
        {
            if (schedule.Id == 0) schedule.Id = _schedules.Count == 0 ? 1 : _schedules.Max(s => s.Id) + 1;
            _schedules.Add(schedule);
        }
        Changed?.Invoke();
    }

    public bool Remove(long id)
    {
        Schedule? removed;
        lock (_gate)
        {
            removed = _schedules.FirstOrDefault(s => s.Id == id);
            if (removed == null) return false;
            _schedules.Remove(removed);
            _active.Remove(id);
            _firedOnce.Remove(id);
        }
        Changed?.Invoke();
        if (removed.QueueId.HasValue) Stopped?.Invoke(removed);
        return true;
    }

    public Schedule? FindDue(DateTimeOffset now)
    {
        lock (_gate) return _schedules.FirstOrDefault(schedule => IsDue(schedule, now));
    }

    public void Tick(DateTimeOffset now)
    {
        List<Schedule> start = new();
        List<Schedule> stop = new();
        lock (_gate)
        {
            foreach (var schedule in _schedules)
            {
                bool due = IsDue(schedule, now);
                if (schedule.RunOnce.HasValue)
                {
                    if (due && _firedOnce.Add(schedule.Id))
                    {
                        _active.Add(schedule.Id);
                        start.Add(schedule);
                    }
                    continue;
                }
                if (due && _active.Add(schedule.Id)) start.Add(schedule);
                else if (!due && _active.Remove(schedule.Id)) stop.Add(schedule);
            }
        }
        foreach (var schedule in stop) Stopped?.Invoke(schedule);
        foreach (var schedule in start) Started?.Invoke(schedule);
    }

    private static bool IsDue(Schedule schedule, DateTimeOffset now)
    {
        if (!schedule.Enabled) return false;
        if (schedule.RunOnce is { } once) return now >= once;
        if (schedule.StartTime is not { } start || schedule.StopTime is not { } stop) return false;
        if (start <= stop)
            return schedule.Days.Contains(now.DayOfWeek) && now.TimeOfDay >= start && now.TimeOfDay < stop;
        var previousDay = now.DayOfWeek == DayOfWeek.Sunday ? DayOfWeek.Saturday : now.DayOfWeek - 1;
        return (schedule.Days.Contains(now.DayOfWeek) && now.TimeOfDay >= start)
            || (schedule.Days.Contains(previousDay) && now.TimeOfDay < stop);
    }

    public async Task ExecuteFinishActionAsync(ScheduleFinishAction action, bool force)
    {
        if (action == ScheduleFinishAction.None) return;
        await Task.Yield();
        switch (action)
        {
            case ScheduleFinishAction.ExitApp:
                Environment.Exit(0);
                break;
            case ScheduleFinishAction.Sleep:
                Process.Start("rundll32.exe", "powrprof.dll,SetSuspendState 0,1,0");
                break;
            case ScheduleFinishAction.Hibernate:
                Process.Start("shutdown.exe", "/h");
                break;
            case ScheduleFinishAction.Shutdown:
                Process.Start("shutdown.exe", force ? "/s /f /t 0" : "/s /t 30");
                break;
        }
    }
}

public sealed class GrabberProject
{
    public long Id { get; set; }
    public string Name { get; set; } = "New project";
    public string StartUrl { get; set; } = "";
    public int Depth { get; set; } = 3;
    public string FileTypes { get; set; } = "*";
    public long MaximumFileSize { get; set; } = -1;
    public string DestinationDirectory { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public long QueueId { get; set; } = 1;
}

public sealed class GrabberService : IDisposable
{
    private readonly ConcurrentDictionary<long, GrabberProject> _projects = new();
    private readonly HttpClient _httpClient;
    private readonly DownloadEngine? _engine;
    private long _nextId;
    private static readonly Regex LinkPattern = new(@"(?:href|src)\s*=\s*[""']([^""'#]+)[""']", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public GrabberService(DownloadEngine? engine = null, IEnumerable<GrabberProject>? projects = null)
    {
        _engine = engine;
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("SwiftFetch/1.0");
        foreach (var project in projects ?? Array.Empty<GrabberProject>())
        {
            _projects[project.Id] = project;
            _nextId = Math.Max(_nextId, project.Id);
        }
    }

    public IReadOnlyCollection<GrabberProject> Projects => _projects.Values.OrderBy(p => p.Id).ToArray();
    public event Action? Changed;

    public GrabberProject Add(GrabberProject project)
    {
        project.Id = Interlocked.Increment(ref _nextId);
        _projects[project.Id] = project;
        Changed?.Invoke();
        return project;
    }

    public bool Remove(long id)
    {
        var removed = _projects.TryRemove(id, out _);
        if (removed) Changed?.Invoke();
        return removed;
    }

    public async Task<int> CrawlAndQueueAsync(GrabberProject project, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (_engine == null) throw new InvalidOperationException("A download engine is required to crawl and queue files.");
        if (!Uri.TryCreate(project.StartUrl, UriKind.Absolute, out var start)
            || start.Scheme is not ("http" or "https"))
            throw new ArgumentException("The start URL must use HTTP or HTTPS.", nameof(project));

        var pages = new Queue<(Uri Uri, int Depth)>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        pages.Enqueue((start, 0));
        int queued = 0;
        while (pages.Count > 0 && visited.Count < 500)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (page, depth) = pages.Dequeue();
            if (!visited.Add(page.AbsoluteUri)) continue;
            progress?.Report($"Scanning {visited.Count} pages; queued {queued} files...");

            using var response = await _httpClient.GetAsync(page, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType is { } media && !media.Contains("html", StringComparison.OrdinalIgnoreCase))
                continue;
            if (response.Content.Headers.ContentLength is > 4 * 1024 * 1024) continue;
            var html = await ReadBoundedAsync(response.Content, 4 * 1024 * 1024, cancellationToken).ConfigureAwait(false);
            foreach (Match match in LinkPattern.Matches(WebUtility.HtmlDecode(html)))
            {
                if (!Uri.TryCreate(page, WebUtility.HtmlDecode(match.Groups[1].Value.Trim()), out var link)
                    || link.Scheme is not ("http" or "https")) continue;
                if (IsMatchingFile(link, project.FileTypes))
                {
                    if (!files.Add(link.AbsoluteUri)) continue;
                    if (project.MaximumFileSize >= 0 && !await IsWithinSizeLimitAsync(link, project.MaximumFileSize, cancellationToken).ConfigureAwait(false)) continue;
                    await _engine.AddAsync(new DownloadRequest
                    {
                        Url = link.AbsoluteUri,
                        DestinationDirectory = project.DestinationDirectory,
                        QueueId = project.QueueId,
                        StartImmediately = false
                    }).ConfigureAwait(false);
                    queued++;
                    if (queued >= 500) break;
                    continue;
                }
                if (depth < project.Depth && string.Equals(link.Host, start.Host, StringComparison.OrdinalIgnoreCase)
                    && IsNavigablePage(link) && !visited.Contains(link.AbsoluteUri))
                    pages.Enqueue((link, depth + 1));
            }
            if (queued >= 500) break;
        }
        progress?.Report($"Finished: scanned {visited.Count} pages and queued {queued} files.");
        return queued;
    }

    private static bool IsNavigablePage(Uri uri) =>
        Path.GetExtension(uri.AbsolutePath) is "" or ".html" or ".htm" or ".php" or ".aspx" or ".xhtml";

    private static async Task<string> ReadBoundedAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        await using var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        while (buffer.Length <= maxBytes)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false);
            if (read == 0) return Encoding.UTF8.GetString(buffer.ToArray());
            if (buffer.Length + read > maxBytes) return "";
            buffer.Write(chunk, 0, read);
        }
        return "";
    }

    private async Task<bool> IsWithinSizeLimitAsync(Uri url, long limit, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, url);
        using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        return response.IsSuccessStatusCode && response.Content.Headers.ContentLength is { } size && size <= limit;
    }

    private static bool IsMatchingFile(Uri uri, string patterns)
    {
        var file = Path.GetFileName(uri.AbsolutePath);
        var extension = Path.GetExtension(file);
        foreach (var pattern in patterns.Split(new[] { ';', ',', ' ', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (pattern == "*" || pattern == "*.*") return true;
            var wanted = pattern.StartsWith("*.", StringComparison.Ordinal) ? pattern[1..] : pattern;
            if (string.Equals(extension, wanted, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public void Dispose() => _httpClient.Dispose();
}

public sealed class DownloadExportEntry
{
    public string Url { get; set; } = "";
    public string FileName { get; set; } = "";
    public string Directory { get; set; } = "";
    public string? Description { get; set; }
}

public static class DownloadImportExport
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    public static string Export(IEnumerable<DownloadExportEntry> downloads) => JsonSerializer.Serialize(downloads, Json);
    public static IReadOnlyList<DownloadExportEntry> Import(string json) =>
        JsonSerializer.Deserialize<List<DownloadExportEntry>>(json, Json) ?? new List<DownloadExportEntry>();
}

public sealed record CapturedUrl(string Url, DateTimeOffset CapturedAt);

public sealed class ClipboardMonitor
{
    private readonly Func<string?> _readText;
    private readonly Func<Uri, bool> _shouldCapture;
    private string? _lastText;

    public ClipboardMonitor(Func<string?> readText, Func<Uri, bool> shouldCapture)
    {
        _readText = readText;
        _shouldCapture = shouldCapture;
    }

    public CapturedUrl? Poll()
    {
        var text = _readText()?.Trim();
        if (string.IsNullOrWhiteSpace(text) || text == _lastText) return null;
        _lastText = text;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return null;
        return _shouldCapture(uri) ? new CapturedUrl(text, DateTimeOffset.Now) : null;
    }
}

public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string ciphertext);
}

public sealed class LocalSecretProtector : ISecretProtector
{
    public string Protect(string plaintext) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(plaintext));
    public string Unprotect(string ciphertext) => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(ciphertext));
}

public interface ILogSink
{
    void Write(string level, string message, Exception? exception = null);
}

public sealed class RollingFileLogSink : ILogSink
{
    private readonly string _directory;
    private readonly object _gate = new();

    public RollingFileLogSink(string directory) { _directory = directory; Directory.CreateDirectory(directory); }

    public void Write(string level, string message, Exception? exception = null)
    {
        var line = $"{DateTimeOffset.Now:O}\t{level}\t{message}";
        if (exception != null) line += "\t" + exception;
        lock (_gate) File.AppendAllText(Path.Combine(_directory, $"swiftfetch-{DateTimeOffset.Now:yyyyMMdd}.log"), line + Environment.NewLine);
    }
}

public sealed class SwiftFetchLogger
{
    private readonly ILogSink _sink;
    public SwiftFetchLogger(ILogSink sink) => _sink = sink;
    public void Info(string message) => _sink.Write("INFO", message);
    public void Warn(string message) => _sink.Write("WARN", message);
    public void Error(string message, Exception? exception = null) => _sink.Write("ERROR", message, exception);
}

public static class BatchUrlExpander
{
    private static readonly Regex Pattern = new(@"\[(\d+)-(\d+)(?::(\d+))?\]", RegexOptions.Compiled);

    public static IReadOnlyList<string> Expand(string pattern)
    {
        var match = Pattern.Match(pattern);
        if (!match.Success) return new[] { pattern };
        var start = int.Parse(match.Groups[1].Value);
        var end = int.Parse(match.Groups[2].Value);
        var step = match.Groups[3].Success ? int.Parse(match.Groups[3].Value) : 1;
        if (step <= 0) step = 1;
        var width = Math.Max(match.Groups[1].Length, match.Groups[2].Length);
        var increment = start <= end ? step : -step;
        var list = new List<string>();
        for (var value = start; (increment > 0 ? value <= end : value >= end); value += increment)
            list.Add(pattern.Remove(match.Index, match.Length).Insert(match.Index, value.ToString($"D{width}", System.Globalization.CultureInfo.InvariantCulture)));
        return list;
    }
}
