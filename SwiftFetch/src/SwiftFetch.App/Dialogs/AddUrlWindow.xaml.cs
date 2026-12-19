using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using SwiftFetch.App.Core.ViewModels;

namespace SwiftFetch.App.Dialogs;

public partial class AddUrlWindow : Window
{
    public AddUrlResult? Result { get; private set; }

    public AddUrlWindow()
    {
        InitializeComponent();
        AddressBox.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => ErrorText.Visibility = Visibility.Collapsed));
        Loaded += (_, _) =>
        {
            // Pre-fill from the clipboard when it holds a URL.
            try
            {
                if (Clipboard.ContainsText() && Uri.TryCreate(Clipboard.GetText().Trim(), UriKind.Absolute, out var u) && (u.Scheme == "http" || u.Scheme == "https"))
                    AddressBox.Text = u.AbsoluteUri;
            }
            catch (System.Runtime.InteropServices.ExternalException) { }
            AddressBox.Focus();
        };
    }

    private void ShowError(string text, UIElement focus)
    {
        ErrorText.Text = text; ErrorText.Visibility = Visibility.Visible; focus.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var text = (AddressBox.Text ?? "").Trim();
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
        { ShowError("Please enter a valid http:// or https:// address.", AddressBox); return; }
        string? user = null, pass = null;
        if (UseAuth.IsChecked == true)
        {
            if (string.IsNullOrWhiteSpace(LoginBox.Text)) { ShowError("Please enter a login.", LoginBox); return; }
            user = LoginBox.Text; pass = PasswordBox.Password;
        }
        Result = new AddUrlResult(uri.AbsoluteUri, user, pass);
        DialogResult = true;
    }
}
