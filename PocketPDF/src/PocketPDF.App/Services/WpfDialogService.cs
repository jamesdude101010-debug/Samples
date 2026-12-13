using System.Windows;
using PocketPDF.Presentation.Services;

namespace PocketPDF.Desktop.Services;

public sealed class WpfDialogService : IDialogService
{
    public bool Confirm(string title, string message) =>
        MessageBox.Show(System.Windows.Application.Current.MainWindow, message, title,
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;

    public void ShowInformation(string title, string message) =>
        MessageBox.Show(System.Windows.Application.Current.MainWindow, message, title, MessageBoxButton.OK, MessageBoxImage.Information);
}
