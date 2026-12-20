using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using PocketPDF.Core.Documents;
using PocketPDF.Core.Settings;
using PocketPDF.Presentation.ViewModels;

namespace PocketPDF.Tests;

public sealed class StabilityTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private string Data => Path.Combine(_temp.Root, "data");
    public void Dispose() => _temp.Dispose();

    private async Task<Session> Launch(StubInspector? inspector = null)
    {
        var session = new Session(Data, inspector);
        await session.Started;
        return session;
    }

    [Test] public void B01_window_minimum_fits_scaled_displays()
    {
        // 1920x1080 at 200% is 960x540 units; 1366x768 at 125% is about 1093x614. Both lose some to the taskbar.
        Check.True(WindowPlacement.MinWidth <= 960 && WindowPlacement.MinHeight <= 492);
        var markup = File.ReadAllText(Path.Combine(XamlContractTests.Root, "src", "PocketPDF.App", "MainWindow.xaml"));
        Check.True(markup.Contains($"MinWidth=\"{WindowPlacement.MinWidth}\" MinHeight=\"{WindowPlacement.MinHeight}\""));
    }

    [Test] public void B09_window_size_is_limited_to_the_screen()
    {
        Check.Equal((960d, 500d), WindowPlacement.FitSize(1900, 1000, 960, 500));
        Check.Equal((800d, 480d), WindowPlacement.FitSize(10, 10, 1920, 1080));
        Check.Equal((700d, 400d), WindowPlacement.FitSize(1280, 820, 700, 400));
        Check.Equal((1100d, 700d), WindowPlacement.FitSize(1100, 700, 1920, 1080));
    }

    [Test] public async Task B12_a_hung_file_check_does_not_block_later_opens()
    {
        var never = new TaskCompletionSource<FileCheckResult>();
        var real = new PocketPDF.Application.DocumentInspector(new FakeLog());
        var s = await Launch(new StubInspector(p => p.EndsWith("hung.pdf") ? never.Task : real.InspectAsync(p)));
        s.Main.FileCheckTimeout = TimeSpan.FromMilliseconds(100);
        await s.Main.OpenPathsAsync([_temp.File("hung.pdf")]).WaitAsync(TimeSpan.FromSeconds(5));
        Check.True(s.Main.Notification!.Contains("too long"));
        await s.Main.OpenPathsAsync([_temp.File("ok.pdf")]).WaitAsync(TimeSpan.FromSeconds(5));
        Check.Equal(1, s.Main.Tabs.Count);
    }

    [Test] public async Task Unpin_persists_across_a_restart()
    {
        var s = await Launch();
        await s.Main.OpenPathsAsync([_temp.File("a.pdf")]);
        s.Main.RecentItems[0].TogglePinCommand.Execute(null);
        var second = await Launch();
        Check.True(second.Main.RecentItems.Single().IsPinned);
        second.Main.RecentItems[0].TogglePinCommand.Execute(null);
        Check.True(!(await Launch()).Main.RecentItems.Single().IsPinned);
    }

    [Test] public async Task Closed_tabs_can_be_garbage_collected()
    {
        var s = await Launch();
        var references = await OpenAndClose(s, _temp.File("a.pdf"), _temp.File("b.pdf"));
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); await Task.Yield(); }
        Check.Equal(0, references.Count(r => r.TryGetTarget(out _)));
    }

    // Kept in its own method so no local variable keeps a tab alive. Covers view models only, not WPF elements.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<List<WeakReference<DocumentTabViewModel>>> OpenAndClose(Session s, string a, string b)
    {
        await s.Main.OpenPathsAsync([a, b]);
        var references = s.Main.Tabs.Select(t => new WeakReference<DocumentTabViewModel>(t)).ToList();
        s.Main.CloseAllCommand.Execute(null);
        return references;
    }

    [Test] public void Shortcuts_in_markup_match_the_documented_list()
    {
        var doc = XDocument.Load(Path.Combine(XamlContractTests.Root, "src", "PocketPDF.App", "MainWindow.xaml"));
        var actual = doc.Descendants().Where(e => e.Name.LocalName == "KeyBinding")
            .Select(e => $"{(string?)e.Attribute("Modifiers")}+{(string?)e.Attribute("Key")}={((string)e.Attribute("Command")!)[9..^1]}")
            .Order(StringComparer.Ordinal);
        string[] expected =
        [
            "Alt+Home=NavigateCommand", "Control+B=ToggleSidebarCommand", "Control+O=OpenFileCommand",
            "Control+OemComma=NavigateCommand", "Control+P=PrintCommand", "Control+Shift+B=ToggleRightPanelCommand", "Control+Shift+Tab=PreviousTabCommand",
            "Control+Shift+W=CloseAllCommand", "Control+Tab=NextTabCommand", "Control+W=CloseTabCommand",
        ];
        Check.Equal(string.Join("\n", expected), string.Join("\n", actual));
    }

    private static (double R, double G, double B, double A) Colour(string hex)
    {
        var v = uint.Parse(hex[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var alpha = hex.Length == 9 ? (v >> 24) / 255d : 1;
        return ((v >> 16) & 255, (v >> 8) & 255, v & 255, alpha);
    }

    private static double Luminance((double R, double G, double B, double A) c)
    {
        static double Channel(double x) => (x /= 255) <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }

    /// <summary>Calculated from theme colours, including button hover and pressed tints. Not a visual inspection.</summary>
    [Test] public void B06_theme_text_contrast_is_at_least_4_5_to_1()
    {
        var failures = new List<string>();
        foreach (var theme in new[] { "Light", "Dark" })
        {
            var colours = XDocument.Load(Path.Combine(XamlContractTests.Root, "src", "PocketPDF.App", "Themes", theme + ".xaml"))
                .Root!.Elements().ToDictionary(
                    e => (string)e.Attributes().Single(a => a.Name.LocalName == "Key"), e => Colour((string)e.Attribute("Color")!));
            (string Text, string Background)[] pairs =
            [
                ("Text", "Window"), ("Text", "Surface"), ("Text", "SurfaceAlt"), ("Text", "Selected"), ("Text", "Hover"),
                ("Text", "AccentSoft"), ("MutedText", "Window"), ("MutedText", "Surface"), ("MutedText", "SurfaceAlt"),
                ("AccentText", "Accent"), ("NoticeText", "Notice"),
            ];
            foreach (var (text, background) in pairs)
                foreach (var tint in new[] { null, "HoverTint", "PressedTint" })
                {
                    var back = colours[background + "Brush"];
                    if (tint is not null)
                    {
                        var t = colours[tint + "Brush"];
                        back = (t.R * t.A + back.R * (1 - t.A), t.G * t.A + back.G * (1 - t.A), t.B * t.A + back.B * (1 - t.A), 1);
                    }
                    var (x, y) = (Luminance(colours[text + "Brush"]), Luminance(back));
                    var ratio = (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
                    if (ratio < 4.5) failures.Add($"{theme}: {text} on {background} {tint} = {ratio:0.00}");
                }
        }
        // The old defect: the style must use the tints, not an opaque overlay.
        var styles = File.ReadAllText(Path.Combine(XamlContractTests.Root, "src", "PocketPDF.App", "Themes", "Styles.xaml"));
        Check.True(styles.Contains("Value=\"{DynamicResource HoverTintBrush}\"") && styles.Contains("Value=\"{DynamicResource PressedTintBrush}\""));
        Check.True(failures.Count == 0, "\n  " + string.Join("\n  ", failures));
    }
}
