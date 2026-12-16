using SwiftFetch.Engine.Model;

namespace SwiftFetch.Engine.Core;

public static class SegmentPlanner
{
    /// <summary>Splits [0,total) into contiguous, gap-free segments of at least minSegmentSize (except when total is smaller).</summary>
    public static List<SegmentInfo> Plan(long total, int connections, long minSegmentSize)
    {
        if (total <= 0) return new List<SegmentInfo>();
        long maxByMin = Math.Max(1, total / Math.Max(1, minSegmentSize));
        int n = (int)Math.Max(1, Math.Min(connections, maxByMin));
        var list = new List<SegmentInfo>(n);
        long baseLen = total / n, rem = total % n, pos = 0;
        for (int i = 0; i < n; i++)
        {
            long len = baseLen + (i < rem ? 1 : 0);
            list.Add(new SegmentInfo(i, pos, pos + len - 1, 0));
            pos += len;
        }
        return list;
    }
}

/// <summary>
/// A segment being downloaded. One worker writes it; the scheduler may shrink it (work stealing) under <see cref="_gate"/>.
/// Reserved >= Written: bytes are reserved before the disk write and counted as written only after it completes.
/// Only Written is ever persisted, so a crash never claims bytes that are not on disk.
/// </summary>
internal sealed class LiveSegment
{
    private readonly object _gate = new();
    private long _end;
    private long _reserved;
    private long _written;
    private bool _unknownFinished;

    public LiveSegment(int index, long start, long end, long written)
    {
        Index = index; Start = start; _end = end; _written = written; _reserved = written;
    }

    public int Index { get; }
    public long Start { get; }
    public bool Assigned { get; set; }

    public long End { get { lock (_gate) return _end; } }
    public long Written { get { lock (_gate) return _written; } }

    public bool IsComplete
    {
        get
        {
            lock (_gate)
                return _end >= 0 ? _written >= _end - Start + 1 : _unknownFinished;
        }
    }

    public long Remaining { get { lock (_gate) return _end < 0 ? long.MaxValue : _end + 1 - Start - _reserved; } }

    /// <summary>Call at the start of every request attempt: bytes reserved but never written are forgotten.</summary>
    public void ResetReserved() { lock (_gate) _reserved = _written; }

    /// <summary>Claims up to <paramref name="n"/> bytes; returns how many may be written (0 once the segment end is reached).</summary>
    public int Reserve(int n, out long fileOffset)
    {
        lock (_gate)
        {
            fileOffset = Start + _reserved;
            long take = _end < 0 ? n : Math.Min(n, _end + 1 - Start - _reserved);
            if (take < 0) take = 0;
            _reserved += take;
            return (int)take;
        }
    }

    public void Commit(int n) { lock (_gate) _written += n; }

    /// <summary>EOF reached on an unknown-length segment: its end becomes known.</summary>
    public void FinishUnknown()
    {
        lock (_gate) { if (_end < 0) { _end = Start + _written - 1; _unknownFinished = true; } }
    }

    /// <summary>
    /// Work stealing: carve the upper half of the not-yet-claimed part into a new segment.
    /// The split point is always beyond Reserved, so the running worker never loses bytes it has already claimed.
    /// </summary>
    public LiveSegment? TrySplit(int newIndex, long minSplit)
    {
        lock (_gate)
        {
            if (_end < 0) return null;
            long unclaimedStart = Start + _reserved;
            long remaining = _end + 1 - unclaimedStart;
            if (remaining < 2 * minSplit) return null;
            long mid = unclaimedStart + remaining / 2;
            var tail = new LiveSegment(newIndex, mid, _end, 0);
            _end = mid - 1;
            return tail;
        }
    }

    public SegmentInfo ToInfo() { lock (_gate) return new SegmentInfo(Index, Start, _end, _written); }
}
