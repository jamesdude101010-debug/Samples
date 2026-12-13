using PocketPDF.Core.Documents;
using PocketPDF.Core.Navigation;
using PocketPDF.Core.Settings;

namespace PocketPDF.Tests;

public class CoreTests
{
    [Test] public void Normalize_repairs_invalid_values()
    {
        var s = new AppSettings
        {
            Theme = (ThemePreference)99, DefaultLandingPage = NavPageId.Redact, StartupBehavior = (StartupBehavior)(-1),
            RecentFileLimit = int.MinValue, SidebarWidth = double.NaN, RightPanelWidth = 99999, LastOpenDocuments = null!,
        }.Normalize();
        Check.Equal(ThemePreference.System, s.Theme);
        Check.Equal(NavPageId.Home, s.DefaultLandingPage);
        Check.Equal(StartupBehavior.ShowLandingPage, s.StartupBehavior);
        Check.Equal(0, s.RecentFileLimit);
        Check.Equal(AppSettings.DefaultSidebarWidth, s.SidebarWidth);
        Check.Equal(AppSettings.MaxRightPanelWidth, s.RightPanelWidth);
        Check.Equal(0, s.LastOpenDocuments.Count);
    }

    [Test] public void Document_list_is_dropped_unless_reopen_is_enabled() =>
        Check.Equal(0, new AppSettings { LastOpenDocuments = ["/a.pdf"] }.Normalize().LastOpenDocuments.Count);

    [Test] public void Window_placement_rejects_off_screen_bounds()
    {
        Check.True(new WindowPlacement(100, 100, 1200, 800, false).IsVisibleOn(0, 0, 1920, 1080));
        Check.True(!new WindowPlacement(5000, 100, 1200, 800, false).IsVisibleOn(0, 0, 1920, 1080));
        Check.True(!new WindowPlacement(100, -500, 1200, 800, false).IsVisibleOn(0, 0, 1920, 1080));
        Check.True(!new WindowPlacement(double.NaN, 0, 1200, 800, false).IsVisibleOn(0, 0, 1920, 1080));
        Check.True(new WindowPlacement(-1900, 50, 1200, 800, false).IsVisibleOn(-1920, 0, 3840, 1080));
    }

    [Test] public void Every_tool_page_has_a_catalog_entry()
    {
        foreach (var id in Enum.GetValues<NavPageId>().Except([NavPageId.Home, NavPageId.AllTools, NavPageId.Settings]))
            Check.True(ToolCatalog.Get(id).PlannedFeatures.Count > 0);
    }

    [Test] public void Byte_sizes_use_readable_units()
    {
        Check.Equal("512 bytes", ByteSize.Format(512));
        Check.Equal("2 KB", ByteSize.Format(2048));
        Check.Equal("5 MB", ByteSize.Format(5L * 1024 * 1024));
    }
}
