using System.Windows.Input;

namespace PocketPDF.Presentation.ViewModels;

/// <summary>A button or card. <see cref="Status"/> is visible text explaining limited or missing availability.</summary>
public sealed record ActionViewModel(string Title, string Description, string Glyph, ICommand Command, string? Status = null)
{
    public string ToolTip => Status is null ? Description : $"{Description} {Status}";
}
