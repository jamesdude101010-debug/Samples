using System.Windows;

namespace SwiftFetch.App.Dialogs;

public partial class InputWindow : Window
{
    public string Value => Box.Text;
    public InputWindow(string title, string prompt, string initial)
    {
        InitializeComponent();
        Title = title; Prompt.Text = prompt; Box.Text = initial;
        Loaded += (_, _) => { Box.Focus(); Box.SelectAll(); };
    }
    private void Ok_Click(object sender, RoutedEventArgs e) => DialogResult = true;
}
