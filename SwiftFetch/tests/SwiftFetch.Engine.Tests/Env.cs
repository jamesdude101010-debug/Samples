using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;
using SwiftFetch.Engine.Persistence;
using SwiftFetch.TestServer;

namespace SwiftFetch.Engine.Tests;

/// <summary>Per-test sandbox: temp dir, real local HTTP server, real engine with fast retry timings.</summary>
public sealed class Env : IAsyncDisposable
{
    public required string Root { get; init; }
    public string OutDir => Path.Combine(Root, "out");
    public required TestHttpServer Server { get; init; }
    public required DownloadEngine Engine { get; set; }
    public required IDownloadStore Store { get; init; }
    public required EngineOptions Options { get; init; }

    public static async Task<Env> CreateAsync(Action<EngineOptions>? configure = null, bool https = false, IDownloadStore? store = null, string? root = null)
    {
        root ??= Path.Combine(Path.GetTempPath(), "swiftfetch-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "out"));
        var o = new EngineOptions
        {
            DefaultDirectory = Path.Combine(root, "out"),
            MinSegmentSize = 64 * 1024,
            MinSplitSize = 32 * 1024,
            RetryBaseDelay = TimeSpan.FromMilliseconds(30),
            RetryMaxDelay = TimeSpan.FromMilliseconds(200),
            ReadTimeout = TimeSpan.FromSeconds(10),
            ResponseHeaderTimeout = TimeSpan.FromSeconds(10),
            CheckpointInterval = TimeSpan.FromMilliseconds(200),
            ProgressInterval = TimeSpan.FromMilliseconds(50),
            UnsafeAcceptAnyCertificate = https,
            UseSystemProxy = false
        };
        configure?.Invoke(o);
        store ??= new InMemoryDownloadStore();
        var server = new TestHttpServer(https).Start();
        var engine = new DownloadEngine(store, o);
        await engine.LoadAsync();
        return new Env { Root = root, Server = server, Engine = engine, Store = store, Options = o };
    }

    public DownloadRequest Req(string path, int connections = 0, long speedLimit = 0, DuplicatePolicy policy = DuplicatePolicy.AutoRename,
        string? sha = null, string? user = null, string? pass = null, string? referrer = null, string? cookies = null,
        string? fileName = null, bool start = true, int priority = 0)
        => new()
        {
            Url = Server.UrlFor(path).AbsoluteUri, MaxConnections = connections, SpeedLimitBytesPerSecond = speedLimit,
            DuplicatePolicy = policy, ExpectedSha256 = sha, Username = user, Password = pass, Referrer = referrer, Cookies = cookies,
            FileName = fileName, StartImmediately = start, Priority = priority
        };

    public Task<DownloadJob> AddAsync(string path, int connections = 0, long speedLimit = 0, string? fileName = null)
        => Engine.AddAsync(Req(path, connections, speedLimit, fileName: fileName));

    public static async Task WaitUntil(Func<bool> cond, double seconds, string what)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end) { if (cond()) return; await Task.Delay(15); }
        if (!cond()) throw new AssertionException($"Timed out after {seconds}s waiting for: {what}");
    }

    public static async Task<DownloadState> WaitState(DownloadJob j, double seconds, params DownloadState[] states)
    {
        await WaitUntil(() => states.Contains(j.State), seconds, $"job {j.Id} to reach {string.Join("/", states)} (is {j.State}: {j.Snapshot().ErrorMessage})");
        return j.State;
    }

    public Task<DownloadState> Done(DownloadJob j, double seconds = 60) => WaitState(j, seconds, DownloadState.Completed, DownloadState.Failed);

    public async Task Completed(DownloadJob j, double seconds = 60)
    {
        var s = await Done(j, seconds);
        Assert.Equal(DownloadState.Completed, s, "final state (" + j.Snapshot().ErrorMessage + ")");
    }

    public string FinalPath(DownloadJob j) => j.Snapshot().FinalPath!;

    public void VerifyFile(DownloadJob j, long length, int seed)
    {
        var path = FinalPath(j);
        Assert.True(File.Exists(path), "final file missing: " + path);
        Assert.Equal(length, new FileInfo(path).Length, "file size");
        Assert.Equal(ContentGenerator.Sha256Hex(length, seed), ContentGenerator.Sha256HexOfFile(path), "content hash");
        Assert.Equal(0, Directory.GetFiles(Path.GetDirectoryName(path)!, "*.sfpart").Length, "no leftover part files");
    }

    public async ValueTask DisposeAsync()
    {
        try { await Engine.DisposeAsync(); } catch { }
        await Server.DisposeAsync();
        try { Directory.Delete(Root, true); } catch { }
    }
}
