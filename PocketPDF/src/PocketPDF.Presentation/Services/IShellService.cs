namespace PocketPDF.Presentation.Services;

/// <summary>Operating-system actions. Methods throw on failure.</summary>
public interface IShellService
{
    void ShowInFolder(string filePath);
    void OpenFolder(string folderPath);
    void CopyText(string text);
}
