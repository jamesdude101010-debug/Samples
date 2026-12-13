using System.Windows.Input;
using PocketPDF.Core.Navigation;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.ViewModels;

public sealed class NavItemViewModel(NavPageId id, string title, string? schedule, ICommand navigate) : ObservableObject
{
    private bool _isSelected;

    public NavPageId Id { get; } = id;
    public string Title { get; } = title;
    public string Glyph { get; } = Glyphs.For(id);
    public ICommand Command { get; } = navigate;
    public bool IsLater { get; } = schedule is not null;
    public string ToolTip { get; } = schedule is null ? title : $"{title}: not available yet. Planned for {schedule}.";
    public string AccessibleName => IsLater ? $"{Title}, not available yet" : Title;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
