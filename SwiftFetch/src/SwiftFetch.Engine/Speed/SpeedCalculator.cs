using System.Diagnostics;

namespace SwiftFetch.Engine.Speed;

/// <summary>Moving-window throughput estimate over cumulative byte counts.</summary>
public sealed class SpeedCalculator
{
    private readonly Queue<(double T, long Bytes)> _samples = new();
    private readonly double _windowSeconds;
    private readonly Func<double> _clock;
    private readonly object _lock = new();

    public SpeedCalculator(double windowSeconds = 5, Func<double>? clock = null)
    {
        _windowSeconds = windowSeconds;
        var sw = Stopwatch.StartNew();
        _clock = clock ?? (() => sw.Elapsed.TotalSeconds);
    }

    public void Add(long totalBytes) => Add(totalBytes, _clock());

    public void Add(long totalBytes, double timeSeconds)
    {
        lock (_lock)
        {
            _samples.Enqueue((timeSeconds, totalBytes));
            while (_samples.Count > 2 && timeSeconds - _samples.Peek().T > _windowSeconds) _samples.Dequeue();
        }
    }

    public void Reset() { lock (_lock) _samples.Clear(); }

    public double BytesPerSecond
    {
        get
        {
            lock (_lock)
            {
                if (_samples.Count < 2) return 0;
                var first = _samples.Peek();
                var last = _samples.Last();
                double dt = last.T - first.T;
                return dt <= 0 ? 0 : Math.Max(0, (last.Bytes - first.Bytes) / dt);
            }
        }
    }

    public static TimeSpan? Eta(long remainingBytes, double bytesPerSecond) =>
        remainingBytes >= 0 && bytesPerSecond > 1 ? TimeSpan.FromSeconds(remainingBytes / bytesPerSecond) : null;
}
