using System.Windows;
using System.Windows.Input;
using SwiftFetch.App.Core.ViewModels;

namespace SwiftFetch.App.Dialogs;

public partial class AddUrlWindow : Window
{
    public AddUrlResult? Result { get; private set; }

    public AddUrlWindow()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            // Pre-fill from the clipboard when it holds a URL (the reference opens with the field focused).
            try { if (Clipboard.ContainsText() && Uri.TryCreate(Clipboard.GetText().Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https") AddressBox.Text = u.AbsoluteUri; }
            catch (System.Runtime.InteropServices.ExternalException) { }
            AddressBox.Focus();
        };
    }

    private void Auth_Changed(object sender, RoutedEventArgs e) { }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var text = (AddressBox.Text ?? "").Trim();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            MessageBox.Show(this, "Please enter a valid http:// or https:// address.", Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            AddressBox.Focus(); return;
        }
        string? user = null, pass = null;
        if (UseAuth.IsChecked == true)
        {
            if (string.IsNullOrWhiteSpace(LoginBox.Text)) { MessageBox.Show(this, "Please enter a login.", Title); LoginBox.Focus(); return; }
            user = LoginBox.Text; pass = PasswordBox.Password;
        }
        Result = new AddUrlResult(uri.AbsoluteUri, user, pass);
        DialogResult = true;
    }
}
