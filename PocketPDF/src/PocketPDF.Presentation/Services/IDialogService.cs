namespace PocketPDF.Presentation.Services;

public interface IDialogService
{
    bool Confirm(string title, string message);
    void ShowInformation(string title, string message);
}
