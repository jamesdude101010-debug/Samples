using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PocketPDF.Platform.Windows;

/// <summary>Matches the native title bar to the theme. Keeping the native bar preserves snap layouts and accessibility.</summary>
[SupportedOSPlatform("windows")]
public static class TitleBarTheme
{
    private const int UseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public static void Apply(IntPtr windowHandle, bool dark)
    {
        if (windowHandle == IntPtr.Zero) return;
        var value = dark ? 1 : 0;
        // An older Windows build returns an error code; the title bar then stays light.
        _ = DwmSetWindowAttribute(windowHandle, UseImmersiveDarkMode, ref value, sizeof(int));
    }
}
