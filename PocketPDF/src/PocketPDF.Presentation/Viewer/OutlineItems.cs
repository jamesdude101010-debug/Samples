using System.Globalization;
using System.Windows.Input;
using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.Viewer;

public enum OutlineState { Idle, Loading, Ready, Empty, Failed }

/// <summary>
/// One bookmark as the tree shows it. Entries without a usable destination are shown (they are often section headings)
/// but cannot navigate: <see cref="CanNavigate"/> is false and the command does nothing.
/// </summary>
public sealed class OutlineNodeViewModel : ObservableObject
{
    private bool _isExpanded;
    private bool _isActive;

    public OutlineNodeViewModel(PdfOutlineEntry entry, OutlineNodeViewModel? parent, Action<OutlineNodeViewModel> navigate)
    {
        Entry = entry;
        Parent = parent;
        NavigateCommand = new RelayCommand(() => navigate(this), () => CanNavigate);
    }

    public PdfOutlineEntry Entry { get; }
    public OutlineNodeViewModel? Parent { get; }
    public IReadOnlyList<OutlineNodeViewModel> Children { get; internal set; } = [];
    public int Id => Entry.Id;
    public string Title => Entry.Title;
    public string DisplayTitle => Entry.Title.Length == 0 ? "(untitled)" : Entry.Title;
    public int PageIndex => Entry.PageIndex;
    public bool CanNavigate => Entry.CanNavigate;
    public bool HasChildren => Children.Count > 0;
    public string PageText => CanNavigate ? (Entry.PageIndex + 1).ToString(CultureInfo.CurrentCulture) : "";
    public string ToolTipText => CanNavigate ? $"{DisplayTitle} (page {Entry.PageIndex + 1})" : DisplayTitle;
    public ICommand NavigateCommand { get; }

    /// <summary>Two-way with the tree. Changing it never navigates.</summary>
    public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }

    /// <summary>The section the current page belongs to. Set by the view model only; it never causes navigation.</summary>
    public bool IsActive { get => _isActive; internal set => SetProperty(ref _isActive, value); }
}
