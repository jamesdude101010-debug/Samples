namespace PocketPDF.Core.Pdf;

/// <summary>
/// One bookmark. <see cref="PageIndex"/> is zero-based, or <see cref="NoPage"/> when the bookmark has no usable destination in this document
/// (a heading only, a web link, a broken target). Such an entry is kept so the section structure stays visible, but it can never navigate.
/// <see cref="Id"/> is the entry's position in document order (0, 1, 2 ...), stable for one retrieval.
/// </summary>
public sealed record PdfOutlineEntry(int Id, string Title, int PageIndex, IReadOnlyList<PdfOutlineEntry> Children)
{
    public const int NoPage = -1;
    public bool CanNavigate => PageIndex >= 0;
}

/// <summary>A whole outline: the top-level entries, how many entries there are in all, and whether the document had more than the limits allow.</summary>
public sealed record PdfOutline(IReadOnlyList<PdfOutlineEntry> Roots, int Count, bool Truncated)
{
    public static readonly PdfOutline Empty = new([], 0, false);
    public bool IsEmpty => Count == 0;
}

/// <summary>One answer from the worker: a slice of the outline in document order. Parallel arrays, so a malformed answer cannot nest.</summary>
public sealed record PdfOutlineChunk(int[] Depths, int[] Pages, string[] Titles, int Next, int Total, bool Truncated);

/// <summary>
/// Limits and validation for outlines. Normal documents are far inside them (a long book has a few thousand bookmarks, rarely more than 6 levels).
/// A document beyond them is cut off at the limit and reported as truncated, never rejected.
/// </summary>
public static class OutlineLimits
{
    public const int MaxEntries = 10_000;
    public const int MaxDepth = 32;             // levels, the top level being 1
    public const int MaxTitleChars = 200;       // longer titles are shortened (with an ellipsis), not refused
    public const int MaxNodeVisits = 40_000;    // native nodes looked at in one walk, so a hostile chain of empty nodes cannot spin the worker
    public const int MaxChunkBytes = 40_000;    // estimated JSON size of one answer; the pipe frame limit is 64 KiB

    /// <summary>Worst-case JSON cost of one entry: every title character escaped as \uXXXX, plus the numbers and separators.</summary>
    public static int EstimateBytes(string title) => title.Length * 6 + 40;

    /// <summary>Removes control characters (they could only spoil layout), collapses to one line, and shortens to the limit.</summary>
    public static string CleanTitle(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var sb = new System.Text.StringBuilder(Math.Min(raw.Length, MaxTitleChars + 1));
        var lastSpace = true;
        foreach (var ch in raw)
        {
            var c = char.IsControl(ch) || char.IsWhiteSpace(ch) ? ' ' : ch;
            if (c == ' ') { if (lastSpace) continue; lastSpace = true; } else lastSpace = false;
            sb.Append(c);
            if (sb.Length > MaxTitleChars + 1) break;
        }
        var s = sb.ToString().Trim();
        if (s.Length <= MaxTitleChars) return s;
        var cut = MaxTitleChars - 1;
        if (char.IsHighSurrogate(s[cut - 1])) cut--;   // never split a surrogate pair
        return s[..cut] + "…";
    }

    /// <summary>
    /// Checks one chunk of an answer. Rules: the arrays have the same length; depth never rises by more than one level over the entry before it
    /// (<paramref name="previousDepth"/> is -1 before the first entry, so the first entry is depth 0) and stays under <see cref="MaxDepth"/>; pages are -1 or at least 0;
    /// titles are within the limit; the continuation index is exactly the next unread entry.
    /// </summary>
    public static bool IsValidChunk(PdfOutlineChunk c, int start, int previousDepth)
    {
        if (c.Depths.Length != c.Pages.Length || c.Depths.Length != c.Titles.Length) return false;
        if (c.Depths.Length > MaxEntries || c.Total < 0 || c.Total > MaxEntries) return false;
        var prev = previousDepth;   // -1 before the first entry
        for (var i = 0; i < c.Depths.Length; i++)
        {
            var d = c.Depths[i];
            if (d < 0 || d >= MaxDepth || d > prev + 1) return false;
            if (c.Pages[i] < PdfOutlineEntry.NoPage) return false;
            if (c.Titles[i] is null || c.Titles[i].Length > MaxTitleChars) return false;
            prev = d;
        }
        if (c.Next != -1 && (c.Next != start + c.Depths.Length || c.Depths.Length == 0 || c.Next >= c.Total)) return false;
        return true;
    }

    /// <summary>Builds the tree from entries in document order and their depths, without recursion. Throws ArgumentException when the arrays are inconsistent.</summary>
    public static PdfOutline BuildTree(IReadOnlyList<int> depths, IReadOnlyList<int> pages, IReadOnlyList<string> titles, bool truncated)
    {
        var n = depths.Count;
        if (pages.Count != n || titles.Count != n || n > MaxEntries) throw new ArgumentException("The outline data is inconsistent.");
        if (n == 0) return new PdfOutline([], 0, truncated);
        var childLists = new List<PdfOutlineEntry>[n];
        var roots = new List<PdfOutlineEntry>();
        var entries = new PdfOutlineEntry?[n];
        var parent = new int[n];
        var stack = new Stack<int>();
        for (var i = 0; i < n; i++)
        {
            var d = depths[i];
            if (d < 0 || d >= MaxDepth || (i == 0 ? d != 0 : d > depths[i - 1] + 1) || pages[i] < -1) throw new ArgumentException("The outline data is inconsistent.");
            while (stack.Count > d) stack.Pop();
            parent[i] = stack.Count == 0 ? -1 : stack.Peek();
            stack.Push(i);
            childLists[i] = [];
        }
        // Create entries from the last to the first: every child has a larger index than its parent, so children exist before the parent is built.
        for (var i = n - 1; i >= 0; i--)
        {
            var list = childLists[i]; list.Reverse();   // children were appended last-to-first
            entries[i] = new PdfOutlineEntry(i, titles[i], pages[i], list);
            if (parent[i] >= 0) childLists[parent[i]].Add(entries[i]!); else roots.Add(entries[i]!);
        }
        roots.Reverse();
        return new PdfOutline(roots, n, truncated);
    }

    /// <summary>Entries in document order (depth first), without recursion.</summary>
    public static IEnumerable<PdfOutlineEntry> Walk(PdfOutline outline)
    {
        var stack = new Stack<PdfOutlineEntry>();
        for (var i = outline.Roots.Count - 1; i >= 0; i--) stack.Push(outline.Roots[i]);
        while (stack.Count > 0)
        {
            var e = stack.Pop();
            yield return e;
            for (var i = e.Children.Count - 1; i >= 0; i--) stack.Push(e.Children[i]);
        }
    }
}
