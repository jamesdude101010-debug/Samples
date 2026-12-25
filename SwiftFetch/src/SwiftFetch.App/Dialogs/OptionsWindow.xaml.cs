using System.Windows;
using Microsoft.Win32;
using SwiftFetch.App.Core.Settings;

namespace SwiftFetch.App.Dialogs;

public partial class OptionsWindow : Window
{
    public AppSettings EditedSettings { get; }

    public OptionsWindow(AppSettings settings)
    {
        InitializeComponent();
        ThemeBox.ItemsSource = Services.ThemeManager.Choices;
        ThemeBox.SelectedItem = Services.ThemeManager.Choice;
        Closed += (_, _) => { if (DialogResult == true && ThemeBox.SelectedItem is string theme) Services.ThemeManager.Set(theme); };
        EditedSettings = new AppSettings();
        EditedSettings.CopyFrom(settings);
        DataContext = EditedSettings;
        foreach (var browser in EditedSettings.CaptureBrowsers)
        {
            var check = new System.Windows.Controls.CheckBox
            {
                Content = browser,
                Margin = new Thickness(4, 2, 4, 2),
                IsChecked = !EditedSettings.DisabledBrowsers.Contains(browser, StringComparer.OrdinalIgnoreCase)
            };
            check.Checked += (_, _) => EditedSettings.DisabledBrowsers.RemoveAll(x => string.Equals(x, browser, StringComparison.OrdinalIgnoreCase));
            check.Unchecked += (_, _) =>
            {
                if (!EditedSettings.DisabledBrowsers.Contains(browser, StringComparer.OrdinalIgnoreCase))
                    EditedSettings.DisabledBrowsers.Add(browser);
            };
            Browsers.Items.Add(check);
        }
        SiteLogins.ItemsSource = EditedSettings.SiteLogins;
        ConnectionExceptions.ItemsSource = EditedSettings.ConnectionExceptions;
        ProxyPassword.Password = EditedSettings.Proxy.Password;
        DialUpPassword.Password = EditedSettings.DialUp.Password;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        EditedSettings.Proxy.Password = ProxyPassword.Password;
        EditedSettings.DialUp.Password = DialUpPassword.Password;
        DialogResult = true;
    }

    private void BrowseDownloadDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose default download directory", FolderName = string.IsNullOrWhiteSpace(EditedSettings.DefaultDownloadDirectory) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : EditedSettings.DefaultDownloadDirectory };
        if (dialog.ShowDialog(this) == true) EditedSettings.DefaultDownloadDirectory = dialog.FolderName;
    }

    private void BrowseTemporaryDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "Choose temporary directory", FolderName = string.IsNullOrWhiteSpace(EditedSettings.TemporaryDirectory) ? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) : EditedSettings.TemporaryDirectory };
        if (dialog.ShowDialog(this) == true) EditedSettings.TemporaryDirectory = dialog.FolderName;
    }

    private void AddSiteLogin_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(LoginSite.Text) || string.IsNullOrWhiteSpace(LoginUser.Text)) return;
        EditedSettings.SiteLogins.Add(new SiteLogin { Site = LoginSite.Text.Trim(), User = LoginUser.Text.Trim(), Password = LoginPassword.Password });
        SiteLogins.ItemsSource = null;
        SiteLogins.ItemsSource = EditedSettings.SiteLogins;
        LoginSite.Clear(); LoginUser.Clear(); LoginPassword.Clear();
    }

    private void RemoveSiteLogin_Click(object sender, RoutedEventArgs e)
    {
        if (SiteLogins.SelectedItem is SiteLogin item)
        {
            EditedSettings.SiteLogins.Remove(item);
            SiteLogins.ItemsSource = null;
            SiteLogins.ItemsSource = EditedSettings.SiteLogins;
        }
    }

    private void AddConnectionException_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ExceptionServer.Text) || !int.TryParse(ExceptionConnections.Text, out var count) || count is < 1 or > 64) return;
        EditedSettings.ConnectionExceptions.Add(new ConnectionException { Server = ExceptionServer.Text.Trim(), Connections = count });
        ConnectionExceptions.ItemsSource = null;
        ConnectionExceptions.ItemsSource = EditedSettings.ConnectionExceptions;
        ExceptionServer.Clear(); ExceptionConnections.Clear();
    }

    private void RemoveConnectionException_Click(object sender, RoutedEventArgs e)
    {
        if (ConnectionExceptions.SelectedItem is ConnectionException item)
        {
            EditedSettings.ConnectionExceptions.Remove(item);
            ConnectionExceptions.ItemsSource = null;
            ConnectionExceptions.ItemsSource = EditedSettings.ConnectionExceptions;
        }
    }
}
