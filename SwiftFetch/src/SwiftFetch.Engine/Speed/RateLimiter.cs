using System.Diagnostics;

namespace SwiftFetch.Engine.Speed;

/// <summary>Token-bucket bandwidth limiter shared by many readers. Rate 0 = unlimited.</summary>
public sealed class RateLimiter
{
    private readonly object _lock = new();
    private readonly Stopwatch _sw = Stopwatch.StartNew();
    private long _rate;
    private double _tokens;
    private double _last;

    public RateLimiter(long bytesPerSecond = 0) { _rate = bytesPerSecond; }

    public long BytesPerSecond
    {
        get => Volatile.Read(ref _rate);
        set
        {
            lock (_lock)
            {
                _rate = Math.Max(0, value);
                _tokens = 0;
                _last = _sw.Elapsed.TotalSeconds;
            }
        }
    }

    public async ValueTask AcquireAsync(int bytes, CancellationToken ct)
    {
        if (Volatile.Read(ref _rate) <= 0) return;
        TimeSpan wait;
        lock (_lock)
        {
            long rate = _rate;
            if (rate <= 0) return;
            double now = _sw.Elapsed.TotalSeconds;
            _tokens = Math.Min(_tokens + (now - _last) * rate, rate * 0.25); // 250 ms burst
            _last = now;
            _tokens -= bytes;
            wait = _tokens >= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(-_tokens / rate);
        }
        if (wait > TimeSpan.Zero) await Task.Delay(wait, ct).ConfigureAwait(false);
    }
}
