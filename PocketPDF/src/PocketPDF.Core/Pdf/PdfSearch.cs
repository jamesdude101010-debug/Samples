namespace PocketPDF.Core.Pdf;

/// <summary>A rectangle in PDF points measured from the top-left corner of the page as displayed unrotated by the viewer (the page's own /Rotate is already applied).</summary>
public readonly record struct PdfRect(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;
    public double Height => Bottom - Top;
}

[Flags]
public enum PdfSearchOptions { None = 0, MatchCase = 1, WholeWord = 2 }

/// <summary>One match. A match that wraps a line has several rectangles.</summary>
public sealed record PdfSearchHit(IReadOnlyList<PdfRect> Rects);

/// <summary>All matches on one page, in reading order. <see cref="Truncated"/> is true when the page has more than <see cref="SearchLimits.MaxHitsPerPage"/>.</summary>
public sealed record PdfPageSearchResult(int PageIndex, IReadOnlyList<PdfSearchHit> Hits, bool Truncated);

/// <summary>Limits and strict checks for the search operation, shared by the host and the worker. A search answer holds numbers only, never page text.</summary>
public static class SearchLimits
{
    public const int MaxQueryChars = 256;
    public const int MaxHitsPerPage = 200;
    public const int MaxRectsPerHit = 8;
    public const double MaxCoordinate = 1_000_000;

    public static bool IsValidQuery(string? query) => !string.IsNullOrWhiteSpace(query) && query.Length <= MaxQueryChars && !query.Contains('\0');
    public static bool IsValidOptions(int options) => options is >= 0 and <= (int)(PdfSearchOptions.MatchCase | PdfSearchOptions.WholeWord);

    /// <summary>Flattens hits for the wire: one count per hit and four numbers per rectangle, rounded to two decimals.</summary>
    public static (int[] Counts, double[] Rects) Flatten(IReadOnlyList<PdfSearchHit> hits)
    {
        var counts = new int[hits.Count];
        var rects = new List<double>();
        for (var i = 0; i < hits.Count; i++)
        {
            counts[i] = hits[i].Rects.Count;
            foreach (var r in hits[i].Rects) rects.AddRange([Math.Round(r.Left, 2), Math.Round(r.Top, 2), Math.Round(r.Right, 2), Math.Round(r.Bottom, 2)]);
        }
        return (counts, rects.ToArray());
    }

    /// <summary>Rebuilds hits from a wire answer, or returns null when anything is inconsistent, out of range or not finite.</summary>
    public static IReadOnlyList<PdfSearchHit>? TryUnflatten(int hitCount, int[]? counts, double[]? rects)
    {
        if (hitCount < 0 || hitCount > MaxHitsPerPage) return null;
        counts ??= []; rects ??= [];
        if (counts.Length != hitCount) return null;
        long total = 0;
        foreach (var c in counts) { if (c < 1 || c > MaxRectsPerHit) return null; total += c; }
        if (rects.Length != total * 4) return null;
        foreach (var v in rects) if (!double.IsFinite(v) || Math.Abs(v) > MaxCoordinate) return null;
        var hits = new List<PdfSearchHit>(hitCount);
        var at = 0;
        foreach (var c in counts)
        {
            var list = new List<PdfRect>(c);
            for (var k = 0; k < c; k++, at += 4)
            {
                var r = new PdfRect(rects[at], rects[at + 1], rects[at + 2], rects[at + 3]);
                if (r.Right < r.Left || r.Bottom < r.Top) return null;
                list.Add(r);
            }
            hits.Add(new PdfSearchHit(list));
        }
        return hits;
    }
}
