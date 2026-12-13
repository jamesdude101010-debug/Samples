using System.Windows;
using PocketPDF.Core.Settings;
using PocketPDF.Platform.Windows;
using PocketPDF.Presentation.Services;

namespace PocketPDF.Desktop.Services;

/// <summary>Swaps the colour dictionary. Windows high-contrast mode overrides the chosen theme.</summary>
public sealed class WpfThemeService(System.Windows.Application application) : IThemeService
{
    private ThemePreference _preference = ThemePreference.System;
    private ThemeVariant? _applied;

    public bool IsDark { get; private set; }

    public event EventHandler? ThemeApplied;

    public void Apply(ThemePreference preference)
    {
        _preference = preference;
        Refresh();
    }

    /// <summary>Call when Windows colour settings change.</summary>
    public void Refresh()
    {
        var highContrast = SystemParameters.HighContrast;
        var systemIsDark = _preference == ThemePreference.System && SystemThemeReader.IsDark();
        var wanted = ThemeRules.Resolve(_preference, systemIsDark, highContrast);
        IsDark = wanted == ThemeVariant.Dark;
        // Windows sends many setting-change messages.
        if (!ThemeRules.NeedsReload(_applied, wanted)) return;
        _applied = wanted;
        application.Resources.MergedDictionaries[0] =
            new ResourceDictionary { Source = new Uri($"/PocketPDF;component/Themes/{wanted}.xaml", UriKind.Relative) };
        ThemeApplied?.Invoke(this, EventArgs.Empty);
    }
}
