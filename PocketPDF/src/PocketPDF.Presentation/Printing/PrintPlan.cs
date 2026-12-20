namespace PocketPDF.Presentation.Printing;

/// <summary>
/// The order in which pages are handed to the printer. When the driver takes the copy count and collation itself (the normal case) every selected page appears
/// once and the driver repeats it. Otherwise the repeats are written here: collated = the whole selection, N times; not collated = each page N times in a row.
/// </summary>
public static class PrintPlan
{
    public const int MaxSheets = 100_000;   // a typo such as 9999 copies of a long document is refused before anything is sent

    public static IReadOnlyList<int> Build(IReadOnlyList<int> pages, int copies, bool collate, bool driverHandlesCopies, out string? error)
    {
        error = null;
        if (pages.Count == 0) { error = "No pages are selected."; return []; }
        if (copies < 1) { error = "The number of copies must be at least 1."; return []; }
        if (driverHandlesCopies || copies == 1) return pages;
        if ((long)pages.Count * copies > MaxSheets) { error = $"That would print more than {MaxSheets:N0} pages. Reduce the copies or the pages."; return []; }
        var list = new List<int>(pages.Count * copies);
        if (collate) for (var c = 0; c < copies; c++) list.AddRange(pages);
        else foreach (var p in pages) for (var c = 0; c < copies; c++) list.Add(p);
        return list;
    }
}
