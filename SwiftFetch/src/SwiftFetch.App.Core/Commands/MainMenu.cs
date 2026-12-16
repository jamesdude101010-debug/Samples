namespace SwiftFetch.App.Core.Commands;

public enum CommandId
{
    // Tasks
    AddUrl, AddBatch, AddBatchFromClipboard, RunSiteGrabber, ShowDropTarget, Export, Import, Exit,
    // File
    StopDownload, Remove, DownloadNow, Redownload,
    // Downloads
    PauseAll, StopAll, DeleteAllCompleted, Find, FindNext, Scheduler, StartQueue, StopQueue, SpeedLimiter, Options,
    // View
    HideCategories, ArrangeFiles, Toolbar, TrayIcon, CustomizeUrlList, DarkMode, Font, Language,
    // Help
    HelpContents, Tutorials, SchedulerHelp, GrabberHelp, TipOfTheDay, HomePage, ContactSupport, CheckForUpdates, About, TellFriend,
    // Toolbar-only
    Resume, Stop, Delete, DeleteCompleted, Grabber
}

public sealed record MenuItemDef(string Label, CommandId? Command = null, string? Shortcut = null, bool IsSeparator = false,
    bool IsCheckable = false, IReadOnlyList<MenuItemDef>? Children = null)
{
    public static MenuItemDef Separator { get; } = new("", IsSeparator: true);
}

public sealed record ToolbarButtonDef(string Label, string FullLabel, CommandId Command, bool HasDropDown = false);

/// <summary>
/// Menu and toolbar structure transcribed from the reference screenshots D1–D6 (IDM 6.43). Product-name words are replaced
/// ("IDM tray icon" → "SwiftFetch tray icon"). The reference "Registration" menu (licensing) is intentionally not recreated.
/// Items inside the Export / Import / Start queue / Stop queue / Speed Limiter / Arrange files / Toolbar / tray / Font / Language
/// sub-menus were not captured and are filled by their owning features (UNVERIFIED contents).
/// </summary>
public static class MainMenu
{
    public const string Product = "SwiftFetch";

    private static MenuItemDef Sub(string label, CommandId c) => new(label, c, Children: Array.Empty<MenuItemDef>());
    private static MenuItemDef I(string label, CommandId c, string? shortcut = null) => new(label, c, shortcut);

    public static IReadOnlyList<MenuItemDef> TopLevel { get; } = new MenuItemDef[]
    {
        new("_Tasks", Children: new[]
        {
            I("Add new download", CommandId.AddUrl),
            I("Add batch download", CommandId.AddBatch),
            I("Add batch download from clipboard", CommandId.AddBatchFromClipboard),
            I("Run site grabber", CommandId.RunSiteGrabber),
            MenuItemDef.Separator,
            I("Show drop target", CommandId.ShowDropTarget),
            MenuItemDef.Separator,
            Sub("Export", CommandId.Export),
            Sub("Import", CommandId.Import),
            MenuItemDef.Separator,
            I("Exit", CommandId.Exit),
        }),
        new("_File", Children: new[]
        {
            I("Stop Download", CommandId.StopDownload),
            I("Remove", CommandId.Remove),
            I("Download Now", CommandId.DownloadNow),
            I("Redownload", CommandId.Redownload),
        }),
        new("_Downloads", Children: new[]
        {
            I("Pause All", CommandId.PauseAll),
            I("Stop All", CommandId.StopAll),
            MenuItemDef.Separator,
            I("Delete All Completed", CommandId.DeleteAllCompleted),
            MenuItemDef.Separator,
            I("Find", CommandId.Find, "Ctrl+F"),
            I("Find Next", CommandId.FindNext, "F3"),
            MenuItemDef.Separator,
            I("Scheduler", CommandId.Scheduler),
            Sub("Start queue", CommandId.StartQueue),
            Sub("Stop queue", CommandId.StopQueue),
            MenuItemDef.Separator,
            Sub("Speed Limiter", CommandId.SpeedLimiter),
            MenuItemDef.Separator,
            I("Options", CommandId.Options),
        }),
        new("_View", Children: new[]
        {
            I("Hide categories", CommandId.HideCategories),
            Sub("Arrange files", CommandId.ArrangeFiles),
            Sub("Toolbar", CommandId.Toolbar),
            Sub(Product + " tray icon", CommandId.TrayIcon),
            I("Customize URL List...", CommandId.CustomizeUrlList),
            new("Dark Mode support", CommandId.DarkMode, IsCheckable: true),
            Sub("Font", CommandId.Font),
            MenuItemDef.Separator,
            Sub("Language", CommandId.Language),
        }),
        new("_Help", Children: new[]
        {
            I("Help contents", CommandId.HelpContents),
            I("Tutorials", CommandId.Tutorials),
            I("Scheduler and queues", CommandId.SchedulerHelp),
            I("Grabber Help", CommandId.GrabberHelp),
            I("Tip of the Day...", CommandId.TipOfTheDay),
            MenuItemDef.Separator,
            I(Product + " Home Page", CommandId.HomePage),
            I("Contact Support", CommandId.ContactSupport),
            MenuItemDef.Separator,
            I("Check for updates...", CommandId.CheckForUpdates),
            MenuItemDef.Separator,
            I("About " + Product, CommandId.About),
            I("Tell a friend", CommandId.TellFriend),
        }),
    };

    /// <summary>Order and captions as rendered (truncated captions in the reference: "Delete C…", "Start Qu…", "Tell a Frie…").</summary>
    public static IReadOnlyList<ToolbarButtonDef> ToolbarButtons { get; } = new ToolbarButtonDef[]
    {
        new("Add URL", "Add URL", CommandId.AddUrl),
        new("Resume", "Resume", CommandId.Resume),
        new("Stop", "Stop", CommandId.Stop),
        new("Stop All", "Stop All", CommandId.StopAll),
        new("Delete", "Delete", CommandId.Delete),
        new("Delete C...", "Delete Completed", CommandId.DeleteCompleted),
        new("Options", "Options", CommandId.Options),
        new("Scheduler", "Scheduler", CommandId.Scheduler),
        new("Start Qu...", "Start Queue", CommandId.StartQueue, HasDropDown: true),
        new("Stop Qu...", "Stop Queue", CommandId.StopQueue, HasDropDown: true),
        new("Grabber", "Grabber", CommandId.Grabber),
        new("Tell a Frie...", "Tell a Friend", CommandId.TellFriend),
    };
}
