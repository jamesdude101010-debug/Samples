namespace PocketPDF.Core.Settings;

public enum ThemeVariant { Light, Dark, HighContrast }

/// <summary>Which colour set to show, and when it must be reloaded.</summary>
public static class ThemeRules
{
    /// <summary>Windows high-contrast mode overrides the chosen theme.</summary>
    public static ThemeVariant Resolve(ThemePreference preference, bool systemIsDark, bool highContrast) =>
        highContrast ? ThemeVariant.HighContrast
        : preference == ThemePreference.Dark || preference == ThemePreference.System && systemIsDark ? ThemeVariant.Dark
        : ThemeVariant.Light;

    /// <summary>High contrast is always reloaded because its colours can change while it stays selected.</summary>
    public static bool NeedsReload(ThemeVariant? applied, ThemeVariant wanted) =>
        applied != wanted || wanted == ThemeVariant.HighContrast;
}

/// <summary>Remembers whether the window was maximized the last time it was not minimized.</summary>
public sealed class MaximizedMemory
{
    public bool WasMaximized { get; private set; }

    public void Observe(bool isMinimized, bool isMaximized)
    {
        if (!isMinimized) WasMaximized = isMaximized;
    }
}
