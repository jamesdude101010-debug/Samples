using System.Net;

namespace SwiftFetch.Engine.Model;

public sealed class EngineOptions
{
    /// <summary>Directory used when a request does not specify one.</summary>
    public string DefaultDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    public int MaxConcurrentDownloads { get; set; } = 4;
    /// <summary>Connections per download (IDM allows 1..32).</summary>
    public int DefaultMaxConnections { get; set; } = 8;
    /// <summary>A file is never split into segments smaller than this at planning time.</summary>
    public long MinSegmentSize { get; set; } = 512 * 1024;
    /// <summary>Dynamic segmentation will not split a running segment unless both halves stay >= this.</summary>
    public long MinSplitSize { get; set; } = 256 * 1024;
    public bool DynamicSegmentation { get; set; } = true;
    /// <summary>Lower the connection count when the server answers 429/503 to extra connections.</summary>
    public bool AdaptiveConnections { get; set; } = true;
    public int BufferSize { get; set; } = 64 * 1024;

    public TimeSpan ConnectTimeout { get; set; } = TimeSpan.FromSeconds(15);
    public TimeSpan ResponseHeaderTimeout { get; set; } = TimeSpan.FromSeconds(30);
    /// <summary>A body read that makes no progress for this long is treated as a stalled connection.</summary>
    public TimeSpan ReadTimeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Consecutive failed attempts (without progress) before a segment gives up.</summary>
    public int MaxRetries { get; set; } = 10;
    public TimeSpan RetryBaseDelay { get; set; } = TimeSpan.FromSeconds(1);
    public TimeSpan RetryMaxDelay { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan ProgressInterval { get; set; } = TimeSpan.FromMilliseconds(250);
    /// <summary>How often segment progress is flushed to disk and written to the store.</summary>
    public TimeSpan CheckpointInterval { get; set; } = TimeSpan.FromSeconds(2);

    public int MaxRedirects { get; set; } = 20;
    public string UserAgent { get; set; } = "SwiftFetch/0.1 (+https://example.invalid/swiftfetch)";
    public IWebProxy? Proxy { get; set; }
    public bool UseSystemProxy { get; set; } = true;
    /// <summary>TEST ONLY: accept self-signed certificates.</summary>
    public bool UnsafeAcceptAnyCertificate { get; set; }

    /// <summary>Apply the server's Last-Modified time to the finished file.</summary>
    public bool SetFileTimeFromServer { get; set; } = true;
    /// <summary>After LoadAsync, downloads that were running when the app stopped are resumed automatically.</summary>
    public bool AutoResumeInterruptedOnLoad { get; set; }
}
