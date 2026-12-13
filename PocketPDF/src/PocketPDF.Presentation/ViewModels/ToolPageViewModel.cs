using System.Windows.Input;
using PocketPDF.Core.Navigation;

namespace PocketPDF.Presentation.ViewModels;

/// <summary>Status page for a tool that is not built yet.</summary>
public sealed class ToolPageViewModel(ToolDefinition tool, ICommand goHome)
{
    public ToolDefinition Tool { get; } = tool;
    public string Glyph => Glyphs.For(Tool.Id);
    public string StatusTitle => $"Not available yet: planned for {Tool.Schedule}";
    public string StatusDetail => "This tool has not been built. It cannot open or change any file. The list below is the plan, not current features.";
    public ICommand GoHomeCommand { get; } = goHome;
}
