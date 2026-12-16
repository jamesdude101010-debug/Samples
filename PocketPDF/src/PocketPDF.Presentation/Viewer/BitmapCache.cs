using PocketPDF.Core.Pdf;

namespace PocketPDF.Presentation.Viewer;

/// <summary>What was drawn: a page at a rotation and a render scale (in hundredths, so the key is an integer).</summary>
public readonly record struct RenderKey(int Page, int Turns, int ScaleHundredths)
{
    public static RenderKey For(int page, int turns, double scale) => new(page, ((turns % 4) + 4) % 4, (int)Math.Round(scale * 100));
}

/// <summary>Least-recently-used cache of rendered pages with a byte budget. A single bitmap larger than the budget is still kept (it is the page on screen) until something newer arrives.</summary>
public sealed class BitmapCache(long budgetBytes)
{
    private readonly Dictionary<RenderKey, LinkedListNode<(RenderKey Key, PdfBitmap Bitmap)>> _map = [];
    private readonly LinkedList<(RenderKey Key, PdfBitmap Bitmap)> _lru = new();   // most recent first
    public long Bytes { get; private set; }
    public int Count => _map.Count;
    public long BudgetBytes { get; } = budgetBytes;

    public void Add(RenderKey key, PdfBitmap bitmap)
    {
        if (_map.Remove(key, out var old)) { _lru.Remove(old); Bytes -= old.Value.Bitmap.Bgra.Length; }
        _map[key] = _lru.AddFirst((key, bitmap));
        Bytes += bitmap.Bgra.Length;
        while (Bytes > BudgetBytes && _lru.Count > 1)
        {
            var last = _lru.Last!;
            _lru.RemoveLast(); _map.Remove(last.Value.Key); Bytes -= last.Value.Bitmap.Bgra.Length;
        }
    }

    public PdfBitmap? TryGet(RenderKey key)
    {
        if (!_map.TryGetValue(key, out var node)) return null;
        _lru.Remove(node); _lru.AddFirst(node);
        return node.Value.Bitmap;
    }

    /// <summary>Any cached picture of this page at this rotation, the sharpest first. Shown stretched while the right scale renders.</summary>
    public PdfBitmap? TryGetAnyScale(int page, int turns)
    {
        RenderKey? best = null;
        foreach (var k in _map.Keys)
            if (k.Page == page && k.Turns == turns && (best is null || k.ScaleHundredths > best.Value.ScaleHundredths)) best = k;
        return best is { } b ? TryGet(b) : null;
    }

    public bool Contains(RenderKey key) => _map.ContainsKey(key);
    public void Clear() { _map.Clear(); _lru.Clear(); Bytes = 0; }
}
