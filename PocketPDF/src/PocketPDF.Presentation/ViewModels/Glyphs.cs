using PocketPDF.Core.Navigation;

namespace PocketPDF.Presentation.ViewModels;

/// <summary>Code points in "Segoe MDL2 Assets", which ships with Windows 10 and 11.</summary>
public static class Glyphs
{
    public const string Home = "", AllTools = "", OpenFile = "", Folder = "", Settings = "",
        Delete = "", Pin = "", Unpin = "", Close = "", Add = "", Edit = "",
        Document = "", Pages = "", Combine = "", Export = "", Scan = "",
        Sign = "", Comment = "", Lock = "", Redact = "", Compare = "",
        Batch = "", Recent = "", Copy = "", Info = "";

    public static string For(NavPageId id) => id switch
    {
        NavPageId.Home => Home, NavPageId.AllTools => AllTools, NavPageId.EditPdf => Edit,
        NavPageId.OrganizePages => Pages, NavPageId.CombineFiles => Combine, NavPageId.ExportPdf => Export,
        NavPageId.ScanOcr => Scan, NavPageId.FillSign => Sign, NavPageId.Comment => Comment,
        NavPageId.ProtectPdf => Lock, NavPageId.Redact => Redact, NavPageId.CompareFiles => Compare,
        NavPageId.BatchTools => Batch, NavPageId.Settings => Settings, _ => Info,
    };
}
