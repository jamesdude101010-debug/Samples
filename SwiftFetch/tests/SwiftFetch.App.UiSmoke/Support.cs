using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SwiftFetch.App.UiSmoke;

internal sealed class Report
{
    public sealed record Item(string Section, string Name, bool Ok, string Detail);
    private readonly List<Item> _items = new();
    private readonly List<string> _shots = new();
    public string Section { get; set; } = "";
    public int Failures => _items.Count(i => !i.Ok);
    public int Total => _items.Count;

    public void Check(string name, bool ok, string detail = "")
    {
        _items.Add(new Item(Section, name, ok, detail));
        Console.WriteLine($"  {(ok ? "PASS" : "FAIL")}  [{Section}] {name}{(detail.Length > 0 ? "  — " + detail : "")}");
    }

    public void Shot(string file) => _shots.Add(file);

    public void Write(string dir, string environment)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# SwiftFetch UI smoke test report").AppendLine();
        sb.AppendLine($"- Run: {DateTime.Now:yyyy-MM-dd HH:mm:ss}").AppendLine($"- Environment: {environment}");
        sb.AppendLine($"- Result: **{Total - Failures} passed, {Failures} failed** of {Total} checks").AppendLine();
        sb.AppendLine("| # | Section | Check | Result | Detail |").AppendLine("|---|---|---|---|---|");
        int n = 1;
        foreach (var i in _items) sb.AppendLine($"| {n++} | {i.Section} | {i.Name.Replace("|", "/")} | {(i.Ok ? "PASS" : "**FAIL**")} | {i.Detail.Replace("|", "/").Replace("\n", " ")} |");
        sb.AppendLine().AppendLine("## Screenshots");
        foreach (var s in _shots) sb.AppendLine($"- {s}");
        File.WriteAllText(Path.Combine(dir, "report.md"), sb.ToString());
    }
}

internal static class Win32
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string? cls, string title);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] private static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, uint rop);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

    public static bool WindowExists(string title) => FindWindow(null, title) != IntPtr.Zero;
    public static bool CloseByTitle(string title)
    {
        var h = FindWindow(null, title);
        return h != IntPtr.Zero && PostMessage(h, 0x0010 /*WM_CLOSE*/, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>Whole primary screen, including pop-up menus and message boxes (which a visual-tree render cannot see).</summary>
    public static void CaptureScreen(string path)
    {
        int w = GetSystemMetrics(0), h = GetSystemMetrics(1);
        IntPtr sdc = GetDC(IntPtr.Zero), mdc = CreateCompatibleDC(sdc), bmp = CreateCompatibleBitmap(sdc, w, h), old = SelectObject(mdc, bmp);
        try
        {
            BitBlt(mdc, 0, 0, w, h, sdc, 0, 0, 0x00CC0020 | 0x40000000);   // SRCCOPY | CAPTUREBLT
            var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(src));
            using var fs = File.Create(path); enc.Save(fs);
        }
        finally { SelectObject(mdc, old); DeleteObject(bmp); DeleteDC(mdc); ReleaseDC(IntPtr.Zero, sdc); }
    }
}

internal static class Ui
{
    public static async Task Settle(int ms = 150)
    {
        await Task.Delay(ms);
        await Application.Current.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    public static async Task<bool> WaitFor(Func<bool> cond, double seconds)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end) { if (cond()) return true; await Task.Delay(40); }
        return cond();
    }

    public static async Task<T?> WaitWindow<T>(double seconds = 10) where T : Window
    {
        T? found = null;
        await WaitFor(() => (found = Application.Current.Windows.OfType<T>().FirstOrDefault(w => w.IsVisible && w.IsLoaded)) != null, seconds);
        await Settle(200);
        return found;
    }

    public static T? Find<T>(DependencyObject? root, string automationId) where T : DependencyObject
        => Find<T>(root, automationId, new HashSet<DependencyObject>());

    private static T? Find<T>(DependencyObject? node, string id, HashSet<DependencyObject> seen) where T : DependencyObject
    {
        if (node == null || !seen.Add(node)) return null;
        if (node is T t && AutomationProperties.GetAutomationId(node) == id) return t;
        if (node is Visual or System.Windows.Media.Media3D.Visual3D)
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                if (Find<T>(VisualTreeHelper.GetChild(node, i), id, seen) is { } r) return r;
        foreach (var c in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>())
            if (Find<T>(c, id, seen) is { } r2) return r2;
        return null;
    }

    /// <summary>Activates a control through its automation peer — like a real click: throws if the control is disabled or hidden.</summary>
    public static void Invoke(UIElement element, string what)
    {
        if (!element.IsEnabled) throw new InvalidOperationException($"'{what}' is disabled");
        if (!element.IsVisible && element is not MenuItem) throw new InvalidOperationException($"'{what}' is not visible");
        var peer = UIElementAutomationPeer.CreatePeerForElement(element) ?? throw new InvalidOperationException($"'{what}' has no automation peer");
        if (peer.GetPattern(PatternInterface.Invoke) is not IInvokeProvider inv) throw new InvalidOperationException($"'{what}' cannot be invoked");
        inv.Invoke();
    }

    public static void ShotWindow(Window w, string path)
    {
        w.UpdateLayout();
        var dpi = VisualTreeHelper.GetDpi(w);
        int pw = Math.Max(1, (int)Math.Ceiling(w.ActualWidth * dpi.DpiScaleX)), ph = Math.Max(1, (int)Math.Ceiling(w.ActualHeight * dpi.DpiScaleY));
        var rtb = new RenderTargetBitmap(pw, ph, 96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        rtb.Render(w);
        var enc = new PngBitmapEncoder(); enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(path); enc.Save(fs);
    }
}
