namespace PocketPDF.Presentation.Printing;

public enum PrintOrientation { Auto, Portrait, Landscape }
public enum PrintColorMode { Color, Grayscale }
public enum DuplexMode { Off, LongEdge, ShortEdge }
public enum PrintScaling { Fit, ActualSize, ShrinkOversized }
public enum PrinterStatus { Ready, Busy, Offline, PaperProblem, NeedsAttention, Error, Unknown }

/// <summary>A paper size in PDF points (1/72 inch), portrait: width is the short side.</summary>
public sealed record PaperSize(string Name, double WidthPoints, double HeightPoints)
{
    public static readonly PaperSize A3 = new("A3", 841.89, 1190.55);
    public static readonly PaperSize A4 = new("A4", 595.28, 841.89);
    public static readonly PaperSize A5 = new("A5", 419.53, 595.28);
    public static readonly PaperSize Letter = new("Letter", 612, 792);
    public static readonly PaperSize Legal = new("Legal", 612, 1008);
    public static readonly PaperSize Tabloid = new("Tabloid", 792, 1224);
    public static readonly IReadOnlyList<PaperSize> Standard = [A4, A3, A5, Letter, Legal, Tabloid];
    public override string ToString() => Name;
}

/// <summary>Space the printer cannot print on, in points, for an upright (portrait) sheet.</summary>
public sealed record PrintMargins(double Left, double Top, double Right, double Bottom)
{
    public static readonly PrintMargins None = new(0, 0, 0, 0);
}

public sealed record PrinterInfo(string Name, bool IsDefault, PrinterStatus Status, string? StatusText = null)
{
    /// <summary>Printing to a printer in these states is allowed to be tried but will probably not work; the dialog warns instead of silently hoping.</summary>
    public bool LooksUnavailable => Status is PrinterStatus.Offline or PrinterStatus.Error;
    public override string ToString() => Name;
}

/// <summary>
/// What the selected printer's driver says it can do. Options the driver does not list are not offered. Where the driver gave no answer the
/// value is the conservative one (no duplex, no color, one paper size taken from <see cref="PaperSize.Standard"/> only if the driver listed nothing at all).
/// </summary>
public sealed record PrinterCapabilities(
    IReadOnlyList<PaperSize> Papers,
    bool SupportsColor,
    IReadOnlyList<DuplexMode> Duplex,
    bool SupportsCollate,
    int MaxCopies,
    PrinterMargins? Margins = null,
    PaperSize? DefaultPaper = null,
    bool DriverHandlesCopies = true)
{
    public bool SupportsDuplex => Duplex.Any(d => d != DuplexMode.Off);
    public PrintMargins MarginsFor(PaperSize paper) => Margins?.For(paper) ?? PrintMargins.None;
    public static readonly PrinterCapabilities Basic = new([PaperSize.A4, PaperSize.Letter], false, [DuplexMode.Off], false, 1, null, PaperSize.A4, false);
}

/// <summary>Unprintable margins per paper size name, with a fallback for sizes the driver did not list.</summary>
public sealed class PrinterMargins(IReadOnlyDictionary<string, PrintMargins> perPaper, PrintMargins fallback)
{
    public PrintMargins For(PaperSize paper) => perPaper.TryGetValue(paper.Name, out var m) ? m : fallback;
}

/// <summary>Everything the user chose. Immutable: the dialog makes a new one for every change, so a running job can never see a setting change under it.</summary>
public sealed record PrintSettings
{
    public string? PrinterName { get; init; }
    public PageSelectionMode Mode { get; init; } = PageSelectionMode.All;
    public string RangeText { get; init; } = "";
    public int Copies { get; init; } = 1;
    public bool Collate { get; init; } = true;
    public PrintOrientation Orientation { get; init; } = PrintOrientation.Auto;
    public PaperSize Paper { get; init; } = PaperSize.A4;
    public PrintColorMode Color { get; init; } = PrintColorMode.Color;
    public DuplexMode Duplex { get; init; } = DuplexMode.Off;
    public PrintScaling Scaling { get; init; } = PrintScaling.Fit;
    public bool Center { get; init; } = true;
    /// <summary>With Fit, turn a page a quarter turn when that makes it print larger on the chosen sheet (a landscape page on portrait paper).</summary>
    public bool AutoRotate { get; init; } = true;
}

/// <summary>One entry of a drop-down: the words shown and the value behind them.</summary>
public sealed record Choice<T>(string Label, T Value);
