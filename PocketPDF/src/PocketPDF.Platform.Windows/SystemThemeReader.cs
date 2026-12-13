using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;

namespace PocketPDF.Platform.Windows;

[SupportedOSPlatform("windows")]
public static class SystemThemeReader
{
    /// <summary>True when Windows apps are set to dark mode. Defaults to light when unknown.</summary>
    public static bool IsDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }
}
