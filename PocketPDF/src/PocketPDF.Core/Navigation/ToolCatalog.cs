namespace PocketPDF.Core.Navigation;

/// <summary>Planned tools. None is implemented yet; update when a phase delivers one. Matches docs/ROADMAP.md.</summary>
public static class ToolCatalog
{
    public static IReadOnlyList<ToolDefinition> All { get; } =
    [
        new(NavPageId.EditPdf, "Edit PDF", "Change text, images and objects.", "Phase 5",
            ["Edit and add text at line level", "Add, move and crop images", "Crop and resize pages"]),
        new(NavPageId.OrganizePages, "Organize Pages", "Reorder, rotate, delete and extract pages.", "Phase 3",
            ["Thumbnail grid with drag to reorder", "Insert, duplicate, delete and rotate", "Extract and split"]),
        new(NavPageId.CombineFiles, "Combine Files", "Merge several PDFs into one.", "Phase 3",
            ["Reorder source files", "Choose page ranges", "Preview before saving"]),
        new(NavPageId.ExportPdf, "Export PDF", "Convert to and from other formats.", "Phase 7",
            ["PDF to Word, Excel, PowerPoint, text and images", "Images and text to PDF", "Office and HTML to PDF with an optional add-on"]),
        new(NavPageId.ScanOcr, "Scan & OCR", "Make scanned pages searchable, offline.", "Phase 6",
            ["Recognise a document, pages or a region", "Choose installed languages", "Add an invisible text layer"]),
        new(NavPageId.FillSign, "Fill & Sign", "Fill forms and add signatures.", "Phase 8 (forms 8b, signatures 8c)",
            ["Fill and save forms", "Visual signatures", "Certificate-based digital signatures"]),
        new(NavPageId.Comment, "Comment", "Highlight, draw and add notes.", "Phase 4",
            ["Text markup and sticky notes", "Drawing and shapes", "Comment panel with undo and redo"]),
        new(NavPageId.ProtectPdf, "Protect PDF", "Passwords and permissions.", "Phase 8a",
            ["Open and permissions passwords", "Permission flags (not honoured by every reader)", "Remove security when authorised"]),
        new(NavPageId.Redact, "Redact", "Permanently remove sensitive content.", "Phase 8d",
            ["Mark text and areas", "Secure removal into a separate file", "Post-redaction checks"]),
        new(NavPageId.CompareFiles, "Compare Files", "Find differences between two PDFs.", "Phase 8e",
            ["Text and page changes", "Side-by-side view", "Change summary"]),
        new(NavPageId.BatchTools, "Batch Tools", "Process many files in one run.", "Phase 9",
            ["Queue with progress, pause and cancel", "Retry failed files", "Logs and output folder"]),
    ];

    public static ToolDefinition Get(NavPageId id) => All.Single(t => t.Id == id);
}
