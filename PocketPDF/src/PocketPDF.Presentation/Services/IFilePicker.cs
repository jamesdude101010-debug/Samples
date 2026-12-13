namespace PocketPDF.Presentation.Services;

public interface IFilePicker
{
    /// <returns>Selected paths, or an empty list when cancelled.</returns>
    IReadOnlyList<string> PickPdfFiles();
}
