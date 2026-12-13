using System.Globalization;
using System.Windows.Input;
using PocketPDF.Core.Documents;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.ViewModels;

public sealed class RecentItemViewModel(RecentFile file, ICommand open, ICommand togglePin, ICommand remove, ICommand showInFolder) : ObservableObject
{
    private bool _isMissing;

    public string FullPath => file.Path;
    public string FileName => Path.GetFileName(file.Path);
    public string SizeText => ByteSize.Format(file.SizeBytes);
    public string LastOpenedText => file.LastOpenedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
    public bool IsPinned => file.IsPinned;
    public string PinGlyph => IsPinned ? Glyphs.Unpin : Glyphs.Pin;
    public string PinText => IsPinned ? "Unpin" : "Pin";
    public string MenuHeader => FileName.Replace("_", "__");

    public ICommand OpenCommand { get; } = open;
    public ICommand TogglePinCommand { get; } = togglePin;
    public ICommand RemoveCommand { get; } = remove;
    public ICommand ShowInFolderCommand { get; } = showInFolder;

    public bool IsMissing
    {
        get => _isMissing;
        set { if (SetProperty(ref _isMissing, value)) OnPropertyChanged(nameof(DetailText)); }
    }

    public string DetailText =>
        $"{(IsPinned ? "Pinned · " : "")}{SizeText} · Last opened {LastOpenedText}{(IsMissing ? " · Not found" : "")}";

    public string AccessibleName => $"{FileName}, {FullPath}, {DetailText}";
}
