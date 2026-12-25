using SwiftFetch.Engine.Errors;
using SwiftFetch.Engine.Http;
using SwiftFetch.Engine.Model;
using SwiftFetch.Engine.Persistence;
using SwiftFetch.Engine.Speed;

namespace SwiftFetch.Engine.Core;

/// <summary>
/// Owns all downloads: persistence, slot-limited scheduling, file-name reservation, shared HTTP client and
/// global bandwidth limit. UI layers talk only to this class and to <see cref="DownloadJob"/>.
/// </summary>
public sealed class DownloadEngine : IAsyncDisposable
{
    private readonly object _lock = new();
    private readonly Dictionary<long, DownloadJob> _jobs = new();
    private readonly Dictionary<long, int> _queueConcurrencyLimits = new();
    private readonly HashSet<string> _reserved;
    private bool _shuttingDown;

    public DownloadEngine(IDownloadStore store, EngineOptions? options = null)
    {
        Store = store;
        Options = options ?? new EngineOptions();
        Fetcher = new HttpFetcher(Options);
        _reserved = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
    }

    public EngineOptions Options { get; }
    internal IDownloadStore Store { get; }
    internal HttpFetcher Fetcher { get; }
    public RateLimiter GlobalLimiter { get; } = new();

    public event Action<DownloadJob>? JobAdded;
    public event Action<DownloadJob>? JobRemoved;
    public event Action<DownloadJob>? JobStateChanged;
    public event Action<DownloadJob, DownloadProgress>? JobProgress;

    public IReadOnlyList<DownloadJob> Jobs { get { lock (_lock) return _jobs.Values.OrderBy(j => j.Id).ToList(); } }
    public DownloadJob? Get(long id) { lock (_lock) return _jobs.GetValueOrDefault(id); }

    public void SetGlobalSpeedLimit(long bytesPerSecond) => GlobalLimiter.BytesPerSecond = bytesPerSecond;

    public void SetQueueConcurrencyLimits(IEnumerable<KeyValuePair<long, int>> limits)
    {
        lock (_lock)
        {
            _queueConcurrencyLimits.Clear();
            foreach (var pair in limits.Where(x => x.Value > 0)) _queueConcurrencyLimits[pair.Key] = pair.Value;
        }
        Pump();
    }

    public void ResumeQueue(long queueId)
    {
        foreach (var job in Jobs.Where(job => (job.Snapshot().QueueId ?? 1) == queueId)) Resume(job.Id);
    }

    public Task PauseQueueAsync(long queueId) =>
        Task.WhenAll(Jobs.Where(job => (job.Snapshot().QueueId ?? 1) == queueId).Select(job => PauseAsync(job.Id)));

    public async Task<bool> MoveToQueueAsync(long id, long queueId)
    {
        var job = Get(id);
        if (job == null) return false;
        if (job.IsActive || job.State == DownloadState.Queued) await PauseAsync(id).ConfigureAwait(false);
        job.SetQueueId(queueId);
        Pump();
        return true;
    }

    // ------------------------------------------------------------------ startup / shutdown

    /// <summary>Loads persisted downloads. Anything that was mid-flight when the process died becomes Paused (or is resumed if configured).</summary>
    public Task LoadAsync()
    {
        var interrupted = new List<DownloadJob>();
        foreach (var rec in Store.LoadAll())
        {
            var job = new DownloadJob(this, rec);
            bool wasRunning = rec.State is DownloadState.Connecting or DownloadState.Downloading or DownloadState.Finalizing or DownloadState.Queued;
            if (wasRunning) job.ForceStateForRecovery(DownloadState.Paused);
            if (rec.State != DownloadState.Completed && rec.FinalPath != null)
                lock (_lock) _reserved.Add(rec.FinalPath);
            Hook(job);
            lock (_lock) _jobs[rec.Id] = job;
            SafeInvoke(() => JobAdded?.Invoke(job));
            if (wasRunning) interrupted.Add(job);
        }
        if (Options.AutoResumeInterruptedOnLoad)
            foreach (var j in interrupted) Resume(j.Id);
        return Task.CompletedTask;
    }

    /// <summary>Stops every running download (progress is checkpointed) and waits for them. Safe to call more than once.</summary>
    public async Task ShutdownAsync()
    {
        List<DownloadJob> jobs;
        lock (_lock) { _shuttingDown = true; jobs = _jobs.Values.ToList(); }
        foreach (var j in jobs) j.MarkPausedIfQueued();
        await Task.WhenAll(jobs.Select(j => j.RequestStop(StopReason.Shutdown))).ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        await ShutdownAsync().ConfigureAwait(false);
        Fetcher.Dispose();
    }

    // ------------------------------------------------------------------ remote file info

    /// <summary>
    /// Asks the server about a URL (size, range support, real file name) without downloading it.
    /// Single attempt, bounded by the header timeout: this runs while a dialog is open, so it must fail fast.
    /// Throws the same exceptions as a download (see <see cref="ProbeErrors.Describe"/>).
    /// </summary>
    public async Task<RemoteFileInfo> ProbeAsync(string url, string? user = null, string? password = null,
        string? referrer = null, string? userAgent = null, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(url?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Only absolute http:// and https:// URLs are supported", nameof(url));
        var ctx = new RequestContext { Url = uri, Username = user, Password = password, Referrer = referrer, UserAgent = userAgent };
        var p = await Fetcher.ProbeAsync(ctx, ct).ConfigureAwait(false);
        var name = FileNames.Sanitize(p.ContentDispositionFileName ?? FileNames.FromUri(p.FinalUri));
        return new RemoteFileInfo(p.FinalUri, p.TotalSize, p.AcceptsRanges, p.ContentType, name, p.ETag, p.LastModified);
    }

    // ------------------------------------------------------------------ commands

    public Task<DownloadJob> AddAsync(DownloadRequest request)
    {
        if (!Uri.TryCreate(request.Url?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("Only absolute http:// and https:// URLs are supported", nameof(request));

        string dir = string.IsNullOrWhiteSpace(request.DestinationDirectory) ? Options.DefaultDirectory : request.DestinationDirectory!;
        dir = Path.GetFullPath(dir);
        string guess = FileNames.Sanitize(!string.IsNullOrWhiteSpace(request.FileName) ? request.FileName : FileNames.FromUri(uri));
        string finalPath = ReserveUniquePath(dir, guess, request.DuplicatePolicy);

        var rec = new DownloadRecord
        {
            Url = uri.AbsoluteUri,
            Referrer = request.Referrer,
            UserAgent = request.UserAgent,
            Cookies = request.Cookies,
            Headers = request.Headers?.ToDictionary(k => k.Key, v => v.Value),
            Username = request.Username,
            Password = request.Password,
            Directory = dir,
            FileName = Path.GetFileName(finalPath),
            FileNameLocked = !string.IsNullOrWhiteSpace(request.FileName),
            FinalPath = finalPath,
            State = DownloadState.Paused,
            MaxConnections = request.MaxConnections,
            SpeedLimit = request.SpeedLimitBytesPerSecond,
            DuplicatePolicy = request.DuplicatePolicy,
            ExpectedSha256 = request.ExpectedSha256,
            Description = request.Description,
            CategoryId = request.CategoryId,
            QueueId = request.QueueId,
            Priority = request.Priority,
            CreatedUtc = DateTime.UtcNow
        };
        rec.Id = Store.Insert(rec);

        var job = new DownloadJob(this, rec);
        Hook(job);
        lock (_lock) _jobs[rec.Id] = job;
        SafeInvoke(() => JobAdded?.Invoke(job));
        if (request.StartImmediately) Resume(rec.Id);
        return Task.FromResult(job);
    }

    /// <summary>Queue a Paused/Failed download (this is also "Retry").</summary>
    public void Resume(long id)
    {
        DownloadJob? j;
        lock (_lock) { if (_shuttingDown) return; j = _jobs.GetValueOrDefault(id); }
        if (j != null && j.TryQueue()) Pump();
    }

    public void ResumeAll()
    {
        foreach (var j in Jobs) Resume(j.Id);
    }

    /// <summary>Stops a download; the returned task completes when its connections are closed and progress is saved.</summary>
    public Task PauseAsync(long id)
    {
        var j = Get(id);
        if (j == null) return Task.CompletedTask;
        if (j.MarkPausedIfQueued()) return Task.CompletedTask;
        return j.RequestStop(StopReason.Pause);
    }

    public Task PauseAllAsync() => Task.WhenAll(Jobs.Select(j => PauseAsync(j.Id)));

    /// <summary>Removes a download from the list. Partial data is always deleted; the finished file only if <paramref name="deleteFinishedFile"/>.</summary>
    public async Task RemoveAsync(long id, bool deleteFinishedFile = false)
    {
        DownloadJob? j;
        lock (_lock) j = _jobs.GetValueOrDefault(id);
        if (j == null) return;
        j.MarkPausedIfQueued();
        await j.RequestStop(StopReason.Remove).ConfigureAwait(false);

        lock (_lock) _jobs.Remove(id);
        var snap = j.Snapshot();
        Store.Delete(id);
        if (snap.PartPath != null) TryDelete(snap.PartPath);
        if (snap.FinalPath != null)
        {
            ReleasePath(snap.FinalPath);
            if (deleteFinishedFile && snap.State == DownloadState.Completed) TryDelete(snap.FinalPath);
        }
        SafeInvoke(() => JobRemoved?.Invoke(j));
        Pump();
    }

    public async Task RemoveCompletedAsync()
    {
        foreach (var j in Jobs.Where(j => j.State == DownloadState.Completed)) await RemoveAsync(j.Id).ConfigureAwait(false);
    }

    private static void TryDelete(string path) { try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

    // ------------------------------------------------------------------ scheduling

    private void Pump()
    {
        var toStart = new List<DownloadJob>();
        lock (_lock)
        {
            if (_shuttingDown) return;
            int active = _jobs.Values.Count(j => j.IsActive);
            var activeByQueue = _jobs.Values.Where(j => j.IsActive)
                .GroupBy(j => j.Snapshot().QueueId ?? 1)
                .ToDictionary(group => group.Key, group => group.Count());
            foreach (var q in _jobs.Values.Where(j => j.State == DownloadState.Queued).OrderByDescending(j => j.Priority).ThenBy(j => j.Id))
            {
                if (active >= Options.MaxConcurrentDownloads) break;
                var queueId = q.Snapshot().QueueId ?? 1;
                if (_queueConcurrencyLimits.TryGetValue(queueId, out var queueLimit)
                    && activeByQueue.GetValueOrDefault(queueId) >= queueLimit) continue;
                if (q.TryBeginRun())
                {
                    toStart.Add(q);
                    active++;
                    activeByQueue[queueId] = activeByQueue.GetValueOrDefault(queueId) + 1;
                }
            }
        }
        foreach (var j in toStart) j.Launch();
    }

    internal void OnJobStopped(DownloadJob job) => Pump();
    // Subscribers are UI code. Whatever they do (throw, block briefly) must never fail or corrupt a download.
    internal void RaiseProgress(DownloadJob j, DownloadProgress p) { try { JobProgress?.Invoke(j, p); } catch (Exception ex) { ReportListenerError(ex); } }
    internal void RaiseStateChanged(DownloadJob j) { try { JobStateChanged?.Invoke(j); } catch (Exception ex) { ReportListenerError(ex); } }
    /// <summary>Last exception thrown by an event subscriber (diagnostics; the app can log it).</summary>
    public Exception? LastListenerError { get; private set; }
    public event Action<Exception>? ListenerFailed;
    private void ReportListenerError(Exception ex) { LastListenerError = ex; try { ListenerFailed?.Invoke(ex); } catch { } }

    private void SafeInvoke(Action a) { try { a(); } catch (Exception ex) { ReportListenerError(ex); } }

    private void Hook(DownloadJob job) { /* events are re-raised by the job through RaiseStateChanged / RaiseProgress */ }

    // ------------------------------------------------------------------ file-name reservation

    /// <summary>
    /// Returns a path that does not exist and is not promised to another unfinished download, and reserves it.
    /// With <see cref="DuplicatePolicy.Overwrite"/> the plain name is returned (and still reserved).
    /// </summary>
    internal string ReserveUniquePath(string directory, string fileName, DuplicatePolicy policy)
    {
        lock (_lock)
        {
            string path = policy == DuplicatePolicy.Overwrite
                ? Path.Combine(directory, fileName)
                : FileNames.MakeUnique(directory, fileName, p => File.Exists(p) || _reserved.Contains(p));
            _reserved.Add(path);
            return path;
        }
    }

    internal void ReleasePath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        lock (_lock) _reserved.Remove(path);
    }

    /// <summary>The name a new download of this URL would currently get (for the "Download File Info" dialog).</summary>
    public string PreviewPath(string url, string? directory = null, string? fileName = null, DuplicatePolicy policy = DuplicatePolicy.AutoRename)
    {
        var uri = new Uri(url);
        var dir = Path.GetFullPath(string.IsNullOrWhiteSpace(directory) ? Options.DefaultDirectory : directory);
        var name = FileNames.Sanitize(!string.IsNullOrWhiteSpace(fileName) ? fileName : FileNames.FromUri(uri));
        lock (_lock)
            return policy == DuplicatePolicy.Overwrite ? Path.Combine(dir, name)
                : FileNames.MakeUnique(dir, name, p => File.Exists(p) || _reserved.Contains(p));
    }
}
