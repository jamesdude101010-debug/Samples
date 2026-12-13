using PocketPDF.Core.Navigation;

namespace PocketPDF.Core.Settings;

/// <summary>Persisted user settings. Call <see cref="Normalize"/> after loading or changing.</summary>
public sealed record AppSettings
{
    public const int CurrentSchemaVersion = 1;
    public const double MinSidebarWidth = 180, MaxSidebarWidth = 360, DefaultSidebarWidth = 220;
    public const double MinRightPanelWidth = 220, MaxRightPanelWidth = 480, DefaultRightPanelWidth = 280;
    public const int DefaultRecentFileLimit = 20;

    public static IReadOnlyList<int> RecentFileLimitOptions { get; } = [0, 10, 20, 50, 100];

    /// <summary>Pages that make sense as a start page.</summary>
    public static IReadOnlyList<NavPageId> LandingPageOptions { get; } = [NavPageId.Home, NavPageId.AllTools];

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;
    public ThemePreference Theme { get; init; } = ThemePreference.System;
    public NavPageId DefaultLandingPage { get; init; } = NavPageId.Home;
    public StartupBehavior StartupBehavior { get; init; } = StartupBehavior.ShowLandingPage;
    public int RecentFileLimit { get; init; } = DefaultRecentFileLimit;
    public bool RememberWindowLayout { get; init; } = true;
    public bool ShowSidebar { get; init; } = true;
    public bool ShowRightPanel { get; init; } = true;
    public bool SidebarOnRight { get; init; }
    public double SidebarWidth { get; init; } = DefaultSidebarWidth;
    public double RightPanelWidth { get; init; } = DefaultRightPanelWidth;
    public WindowPlacement? Window { get; init; }

    /// <summary>Only populated when startup behaviour is "reopen last documents".</summary>
    public IReadOnlyList<string> LastOpenDocuments { get; init; } = [];

    public AppSettings Normalize() => this with
    {
        SchemaVersion = CurrentSchemaVersion,
        Theme = Enum.IsDefined(Theme) ? Theme : ThemePreference.System,
        DefaultLandingPage = LandingPageOptions.Contains(DefaultLandingPage) ? DefaultLandingPage : NavPageId.Home,
        StartupBehavior = Enum.IsDefined(StartupBehavior) ? StartupBehavior : StartupBehavior.ShowLandingPage,
        RecentFileLimit = RecentFileLimitOptions.MinBy(o => Math.Abs((long)o - RecentFileLimit)),
        SidebarWidth = ClampWidth(SidebarWidth, MinSidebarWidth, MaxSidebarWidth, DefaultSidebarWidth),
        RightPanelWidth = ClampWidth(RightPanelWidth, MinRightPanelWidth, MaxRightPanelWidth, DefaultRightPanelWidth),
        LastOpenDocuments = StartupBehavior == StartupBehavior.ReopenLastDocuments
            ? (LastOpenDocuments ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Take(50).ToArray()
            : [],
    };

    private static double ClampWidth(double value, double min, double max, double fallback) =>
        double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
