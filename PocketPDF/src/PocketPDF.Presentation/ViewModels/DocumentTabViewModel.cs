using System.Globalization;
using System.Windows.Input;
using PocketPDF.Core.Documents;
using PocketPDF.Presentation.Mvvm;
using PocketPDF.Presentation.Viewer;

namespace PocketPDF.Presentation.ViewModels;

public sealed class DocumentTabViewModel : ObservableObject
{
    private bool _isSelected;
    private DocumentFileInfo _info;

    public DocumentTabViewModel(DocumentFileInfo info, Action<DocumentTabViewModel> select, Action<DocumentTabViewModel> close,
        Action<DocumentTabViewModel> showInFolder, Action<DocumentTabViewModel> copyPath, PdfViewerViewModel? viewer = null)
    {
        _info = info;
        Viewer = viewer;
        SelectCommand = new RelayCommand(() => select(this));
        CloseCommand = new RelayCommand(() => close(this));
        ShowInFolderCommand = new RelayCommand(() => showInFolder(this));
        CopyPathCommand = new RelayCommand(() => copyPath(this));
    }

    public ICommand SelectCommand { get; }
    public ICommand CloseCommand { get; }
    public ICommand ShowInFolderCommand { get; }
    public ICommand CopyPathCommand { get; }

    public DocumentFileInfo Info
    {
        get => _info;
        set { _info = value; OnAllPropertiesChanged(); }
    }

    public string FileName => Info.FileName;
    public string FullPath => Info.FullPath;
    public string SizeText => ByteSize.Format(Info.SizeBytes);
    public string CloseToolTip => $"Close {FileName} (Ctrl+W closes the current tab)";
    public string CloseAccessibleName => $"Close {FileName}";
    /// <summary>The page viewer for this document, or null when this build has no PDF engine.</summary>
    public PdfViewerViewModel? Viewer { get; }
    public bool HasViewer => Viewer is not null;
    public bool HasNoViewer => Viewer is null;
    public string ViewerNotice =>
        "The PDF engine is not available in this build, so pages cannot be shown. Only file information is displayed here, and the file has not been changed.";

    public IReadOnlyList<PropertyRow> Properties =>
    [
        new("File name", FileName),
        new("Location", FullPath),
        new("Size", $"{SizeText} ({Info.SizeBytes.ToString("N0", CultureInfo.CurrentCulture)} bytes)"),
        new("PDF version in header", Info.HeaderVersion),
        new("Created", Info.CreatedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)),
        new("Modified", Info.ModifiedUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)),
        new("Read-only attribute", Info.IsReadOnly ? "Yes" : "No"),
    ];

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
