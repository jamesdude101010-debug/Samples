using System.Windows;
using SwiftFetch.App.Core.ViewModels;

namespace SwiftFetch.App.Dialogs;

public partial class ChoiceWindow : Window
{
    public DeleteChoice Choice { get; private set; } = DeleteChoice.Cancel;

    public ChoiceWindow(string title, string message, string detail, bool offerFileDeletion)
    {
        InitializeComponent();
        Title = title; Message.Text = message; Detail.Text = detail;
        Detail.Visibility = string.IsNullOrEmpty(detail) ? Visibility.Collapsed : Visibility.Visible;
        FilesButton.Visibility = offerFileDeletion ? Visibility.Visible : Visibility.Collapsed;
    }

    private void List_Click(object sender, RoutedEventArgs e) { Choice = DeleteChoice.ListOnly; DialogResult = true; }
    private void Files_Click(object sender, RoutedEventArgs e) { Choice = DeleteChoice.ListAndFiles; DialogResult = true; }
}
