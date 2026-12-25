using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace SwiftFetch.App.Services;

/// Light, Dark or System theme, switched live and remembered per user.
public static class ThemeManager
{
    public static readonly string[] Choices = { "System", "Light", "Dark" };
    private static readonly string Store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velorin", "theme.txt");
    public static string Choice { get; private set; } = "System";

    public static void Initialize()
    {
        try { if (File.Exists(Store)) Choice = File.ReadAllText(Store).Trim(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Theme preference could not be read", ex); }
        if (!Choices.Contains(Choice)) Choice = "System";
        SystemEvents.UserPreferenceChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(new Action(() => { if (Choice == "System") Apply(); }));
        Apply();
    }

    public static void Set(string choice)
    {
        Choice = choice;
        Apply();
        try { Directory.CreateDirectory(Path.GetDirectoryName(Store)!); File.WriteAllText(Store, choice); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Error("Theme preference could not be saved", ex); }
    }

    private static void Apply()
    {
        var dark = Choice == "Dark" || Choice == "System" &&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;
        var app = Application.Current;
#pragma warning disable WPF0001
        app.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        var merged = app.Resources.MergedDictionaries;
        var old = merged.FirstOrDefault(d => d.Source?.OriginalString.Contains("Palette.") == true);
        merged.Add(new ResourceDictionary { Source = new Uri($"/Velorin;component/Palette.{(dark ? "Dark" : "Light")}.xaml", UriKind.Relative) });
        if (old != null) merged.Remove(old);
    }
}
