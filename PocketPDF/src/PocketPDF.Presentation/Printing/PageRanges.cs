using System.Globalization;

namespace PocketPDF.Presentation.Printing;

public enum PageSelectionMode { All, Current, Range, Odd, Even }

/// <summary>The pages to print (1-based, ascending, no duplicates) or a message that explains what is wrong with the input.</summary>
public sealed record PageSelection(IReadOnlyList<int> Pages, string? Error)
{
    public bool IsValid => Error is null && Pages.Count > 0;
    public static PageSelection Fail(string error) => new([], error);
}

/// <summary>
/// Turns "1-3, 5, 8-" style text into page numbers. Accepted: single pages ("5"), closed ranges ("2-6"), open ends ("8-" = 8 to the last page,
/// "-4" = 1 to 4), separated by commas or semicolons, with spaces anywhere. Pages are printed once each in ascending order even when the text
/// lists them twice or out of order. Every problem is reported in words with the offending part quoted.
/// </summary>
public static class PageRangeParser
{
    public const int MaxInputLength = 1000;

    public static PageSelection Parse(string? text, int pageCount)
    {
        if (pageCount < 1) return PageSelection.Fail("The document has no pages to print.");
        if (string.IsNullOrWhiteSpace(text)) return PageSelection.Fail($"Enter the pages to print, for example 1-3, 5, 8-{pageCount}.");
        if (text.Length > MaxInputLength) return PageSelection.Fail("The page list is too long.");
        var wanted = new bool[pageCount + 1];
        foreach (var raw in text.Split([',', ';'], StringSplitOptions.None))
        {
            var part = raw.Replace(" ", "").Replace("\t", "");
            if (part.Length == 0) return PageSelection.Fail("There is an empty entry in the page list. Remove the extra comma.");
            var dash = part.IndexOf('-');
            int from, to;
            if (dash < 0)
            {
                if (!TryNumber(part, out from)) return PageSelection.Fail(Bad(raw));
                to = from;
            }
            else
            {
                if (part.IndexOf('-', dash + 1) >= 0) return PageSelection.Fail(Bad(raw));
                var left = part[..dash]; var right = part[(dash + 1)..];
                if (left.Length == 0 && right.Length == 0) return PageSelection.Fail(Bad(raw));
                from = 1; to = pageCount;
                if (left.Length > 0 && !TryNumber(left, out from)) return PageSelection.Fail(Bad(raw));
                if (right.Length > 0 && !TryNumber(right, out to)) return PageSelection.Fail(Bad(raw));
                if (left.Length > 0 && right.Length > 0 && from > to) return PageSelection.Fail($"The range \"{raw.Trim()}\" runs backwards. Write it as {to}-{from}.");
            }
            if (from < 1 || to < 1) return PageSelection.Fail("Page numbers start at 1.");
            foreach (var n in new[] { from, to })
                if (n > pageCount) return PageSelection.Fail($"Page {n} does not exist. The document has {pageCount} {(pageCount == 1 ? "page" : "pages")}.");
            for (var p = from; p <= to; p++) wanted[p] = true;
        }
        return new PageSelection(Enumerable.Range(1, pageCount).Where(p => wanted[p]).ToArray(), null);
    }

    private static string Bad(string part) => $"\"{part.Trim()}\" is not a page or a range. Use numbers such as 5 or 2-6, separated by commas.";

    private static bool TryNumber(string s, out int n)
    {
        n = 0;
        if (s.Length is 0 or > 9) return false;
        foreach (var c in s) if (c is < '0' or > '9') return false;   // digits only: no signs, no thousands separators, no other scripts
        return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n);
    }
}

public static class PageSelector
{
    /// <summary>The pages for a mode. <paramref name="current"/> is 1-based.</summary>
    public static PageSelection Resolve(PageSelectionMode mode, string? rangeText, int current, int pageCount)
    {
        if (pageCount < 1) return PageSelection.Fail("The document has no pages to print.");
        switch (mode)
        {
            case PageSelectionMode.All: return new(Enumerable.Range(1, pageCount).ToArray(), null);
            case PageSelectionMode.Current:
                return current >= 1 && current <= pageCount ? new([current], null) : PageSelection.Fail("The current page is not valid.");
            case PageSelectionMode.Odd: return new(Enumerable.Range(1, pageCount).Where(p => p % 2 == 1).ToArray(), null);
            case PageSelectionMode.Even:
                return pageCount < 2 ? PageSelection.Fail("The document has no even pages.") : new(Enumerable.Range(1, pageCount).Where(p => p % 2 == 0).ToArray(), null);
            default: return PageRangeParser.Parse(rangeText, pageCount);
        }
    }
}
