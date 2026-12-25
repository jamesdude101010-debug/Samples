using SwiftFetch.App.Core.Categories;
using SwiftFetch.App.Core.Commands;
using SwiftFetch.App.Core.Formatting;
using SwiftFetch.App.Core.Rows;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.App.Core.Services;
using SwiftFetch.Engine.Model;
using SwiftFetch.Storage.Sqlite;
using System.Net;
using System.Net.Sockets;

namespace SwiftFetch.Engine.Tests;

/// <summary>Expected strings below are copied from the reference screenshots (IDM 6.43, D1–D9).</summary>
public class UiFormatTests
{
    private const long MB = 1024 * 1024;

    [Fact] public void Sizes_match_reference()
    {
        Assert.Equal("208.35  MB", UiFormat.Size((long)(208.35 * MB)));                  // main list (D1)
        Assert.Equal("208.355  MB", UiFormat.Size((long)(208.355 * MB), 3));              // status dialog (D9)
        Assert.Equal("527.129  KB", UiFormat.Size((long)(527.129 * 1024), 3));            // connection row (D9)
        Assert.Equal("1.543  MB", UiFormat.Size((long)(1.543 * MB), 3));
        Assert.Equal("", UiFormat.Size(-1));
        Assert.Equal("2.50  GB", UiFormat.Size((long)(2.5 * 1024 * MB)));
    }

    [Fact] public void Rate_time_and_percent_match_reference()
    {
        Assert.Equal("1.140  MB/sec", UiFormat.Rate(1.140 * MB));
        Assert.Equal("1.571  MB/sec", UiFormat.Rate(1.571 * MB));
        Assert.Equal("512.000  KB/sec", UiFormat.Rate(512 * 1024));
        Assert.Equal("3 min 1 sec", UiFormat.TimeLeft(TimeSpan.FromSeconds(181)));
        Assert.Equal("45 sec", UiFormat.TimeLeft(TimeSpan.FromSeconds(45)));
        Assert.Equal("", UiFormat.TimeLeft(null));
        long total = (long)(208.355 * MB);
        Assert.Equal("1.842  MB ( 0.88 % )", UiFormat.DownloadedWithPercent((long)(1.842 * MB), total));
    }

    [Fact] public void Dialog_title_shows_whole_percent_only_from_one_percent()
    {
        long total = 200 * MB;
        Assert.Equal("dotnet-sdk.exe", UiFormat.DialogTitle("dotnet-sdk.exe", (long)(0.88 * 2 * MB), total));   // 0.88 % → no prefix (D9 status tab)
        Assert.Equal("4% dotnet-sdk.exe", UiFormat.DialogTitle("dotnet-sdk.exe", 8 * MB + 1, total));              // D9 speed limiter
        Assert.Equal("6% dotnet-sdk.exe", UiFormat.DialogTitle("dotnet-sdk.exe", 12 * MB + 1, total));             // D9 completion tab
    }
}

public class MenuTests
{
    private static MenuItemDef Top(string label) => MainMenu.TopLevel.Single(m => m.Label == label);
    private static string[] Labels(MenuItemDef m) => m.Children!.Select(c => c.IsSeparator ? "-" : c.Label).ToArray();

    [Fact] public void Top_level_menus_match_reference_order()
        => Assert.Equal(new[] { "_Tasks", "_File", "_Downloads", "_View", "_Help" }, MainMenu.TopLevel.Select(m => m.Label).ToArray());

    [Fact] public void Tasks_file_downloads_menus_match_reference()
    {
        Assert.Equal(new[] { "Add new download", "Add batch download", "Add batch download from clipboard", "Run site grabber", "-", "Show drop target", "-", "Export", "Import", "-", "Exit" }, Labels(Top("_Tasks")));
        Assert.Equal(new[] { "Stop Download", "Remove", "Download Now", "Redownload" }, Labels(Top("_File")));
        Assert.Equal(new[] { "Pause All", "Stop All", "-", "Delete All Completed", "-", "Find", "Find Next", "-", "Scheduler", "Start queue", "Stop queue", "-", "Speed Limiter", "-", "Options" }, Labels(Top("_Downloads")));
        var d = Top("_Downloads").Children!;
        Assert.Equal("Ctrl+F", d.Single(i => i.Label == "Find").Shortcut); Assert.Equal("F3", d.Single(i => i.Label == "Find Next").Shortcut);
    }

    [Fact] public void View_and_help_menus_match_reference()
    {
        Assert.Equal(new[] { "Hide categories", "Arrange files", "Toolbar", "SwiftFetch tray icon", "Customize URL List...", "Dark Mode support", "Font", "-", "Language" }, Labels(Top("_View")));
        Assert.True(Top("_View").Children!.Single(i => i.Label == "Dark Mode support").IsCheckable);
        Assert.Equal(new[] { "Help contents", "Tutorials", "Scheduler and queues", "Grabber Help", "Tip of the Day...", "-", "SwiftFetch Home Page", "Contact Support", "-", "Check for updates...", "-", "About SwiftFetch", "Tell a friend" }, Labels(Top("_Help")));
    }

    [Fact] public void Submenu_parents_are_flagged_as_submenus_and_every_command_appears_once_in_menus()
    {
        foreach (var n in new[] { "Export", "Import", "Start queue", "Stop queue", "Speed Limiter", "Arrange files", "Toolbar", "Font", "Language" })
            Assert.True(MainMenu.TopLevel.SelectMany(t => t.Children!).Single(i => i.Label == n).Children != null, n + " must be a submenu");
        var cmds = MainMenu.TopLevel.SelectMany(t => t.Children!).Where(i => i.Command != null).Select(i => i.Command!.Value).ToList();
        Assert.Equal(cmds.Count, cmds.Distinct().Count(), "no duplicated command ids in the menu bar");
    }

    [Fact] public void Toolbar_matches_reference_order_and_dropdowns()
    {
        Assert.Equal(new[] { "Add URL", "Resume", "Stop", "Stop All", "Delete", "Delete C...", "Options", "Scheduler", "Start Qu...", "Stop Qu...", "Grabber", "Tell a Frie..." },
            MainMenu.ToolbarButtons.Select(b => b.Label).ToArray());
        Assert.Equal(new[] { "Start Qu...", "Stop Qu..." }, MainMenu.ToolbarButtons.Where(b => b.HasDropDown).Select(b => b.Label).ToArray());
    }
}

public class AvailabilityTests
{
    private static SelectionContext Sel(int active, int completed, params DownloadState[] states) => new(states, active, completed);

    [Fact] public void Nothing_selected_matches_D1_D3_D4()
    {
        var x = Sel(0, 1);
        foreach (var c in new[] { CommandId.Resume, CommandId.Stop, CommandId.StopAll, CommandId.Delete, CommandId.StopDownload, CommandId.Remove, CommandId.DownloadNow, CommandId.Redownload, CommandId.PauseAll })
            Assert.False(CommandAvailability.IsEnabled(c, x), c + " should be disabled");
        foreach (var c in new[] { CommandId.AddUrl, CommandId.Options, CommandId.Scheduler, CommandId.DeleteAllCompleted, CommandId.Find, CommandId.Exit })
            Assert.True(CommandAvailability.IsEnabled(c, x), c + " should be enabled");
    }

    [Fact] public void Completed_selection_enables_delete_only_D7()
    {
        var x = Sel(0, 1, DownloadState.Completed);
        Assert.True(CommandAvailability.IsEnabled(CommandId.Delete, x));
        Assert.False(CommandAvailability.IsEnabled(CommandId.Resume, x));
        Assert.False(CommandAvailability.IsEnabled(CommandId.Stop, x));
    }

    [Fact] public void Active_paused_and_failed_selections()
    {
        Assert.True(CommandAvailability.IsEnabled(CommandId.Stop, Sel(1, 0, DownloadState.Downloading)));
        Assert.True(CommandAvailability.IsEnabled(CommandId.StopAll, Sel(1, 0, DownloadState.Downloading)));
        Assert.False(CommandAvailability.IsEnabled(CommandId.Resume, Sel(1, 0, DownloadState.Downloading)));
        Assert.True(CommandAvailability.IsEnabled(CommandId.Resume, Sel(0, 0, DownloadState.Paused)));
        Assert.True(CommandAvailability.IsEnabled(CommandId.Resume, Sel(0, 0, DownloadState.Failed)));
        Assert.True(CommandAvailability.IsEnabled(CommandId.Resume, Sel(0, 0, DownloadState.Completed, DownloadState.Paused)), "mixed selection: any resumable");
    }
}

public class SettingsTests
{
    [Fact] public void Defaults_match_reference_screenshots()
    {
        var s = new AppSettings();
        Assert.Equal(16, s.DefaultMaxConnections);                       // Connection tab
        Assert.True(s.LaunchOnStartup); Assert.False(s.AutoStartClipboardUrls);   // General
        Assert.Equal(7, s.CaptureBrowsers.Count);
        Assert.True(s.ShowStartDownloadDialog && s.ShowDownloadCompleteDialog && s.StartImmediatelyWhileInfoDialogOpen); // Downloads
        Assert.True(s.ShowQueuePanelOnDownloadLater && s.ShowQueuePanelOnClosingBatchDialogs); Assert.False(s.IgnoreModificationTimeOnResume);
        Assert.Equal(DuplicateLinkAction.AskWithDialog, s.DuplicateLink);
        Assert.Equal("Mozilla/5.0 (Windows NT 6.1; Trident/7.0; rv:11.0) like Gecko", s.UserAgentForManualDownloads);
        Assert.False(s.DownloadLimitsEnabled); Assert.Equal(200, s.DownloadLimitMegabytes); Assert.Equal(5, s.DownloadLimitHours);
        Assert.Equal(ProxyMode.None, s.Proxy.Mode); Assert.True(s.Proxy.UseBrowserProxyOnErrors);
        Assert.Equal(0, s.DialUp.RedialAttempts); Assert.Equal(30, s.DialUp.RedialSeconds);
        Assert.True(s.RememberLastFolderPerCategory); Assert.False(s.SetFileDateFromServer);
        Assert.False(s.DarkMode, "reference default is dark; ours stays light until a dark theme exists");
    }

    [Fact] public void Settings_roundtrip_through_json_and_sqlite()
    {
        var path = Path.Combine(Path.GetTempPath(), "swiftfetch-tests", Guid.NewGuid().ToString("N"), "s.db");
        using var db = new SqliteDownloadStore(path);
        var svc = new AppSettingsService(new SqliteBackend(db));
        var s = new AppSettings { DefaultMaxConnections = 24, DuplicateLink = DuplicateLinkAction.Overwrite, DarkMode = true };
        s.SiteLogins.Add(new SiteLogin { Site = "ftp.example.com", User = "bob", Password = "pw" });
        s.Proxy.Mode = ProxyMode.Manual; s.Proxy.Host = "proxy.local"; s.Proxy.Port = 3128;
        svc.Save(s);
        var back = svc.Load();
        Assert.Equal(24, back.DefaultMaxConnections); Assert.Equal(DuplicateLinkAction.Overwrite, back.DuplicateLink); Assert.True(back.DarkMode);
        Assert.Equal("bob", back.SiteLogins.Single().User); Assert.Equal(ProxyMode.Manual, back.Proxy.Mode); Assert.Equal(3128, back.Proxy.Port);
        Assert.Contains("\"Overwrite\"", db.GetSetting(AppSettingsService.Key), "enums are stored by name");
    }

    [Fact] public void Corrupt_or_partial_json_falls_back_safely()
    {
        var be = new InMemorySettingsBackend(); var svc = new AppSettingsService(be);
        be.Set(AppSettingsService.Key, "{ not json");
        Assert.Equal(16, svc.Load().DefaultMaxConnections); Assert.True(svc.LastLoadWasCorrupt);
        be.Set(AppSettingsService.Key, "{\"DefaultMaxConnections\": 4, \"SomeFutureOption\": true}");
        var s = svc.Load(); Assert.Equal(4, s.DefaultMaxConnections); Assert.False(s.DarkMode, "missing keys keep their defaults"); Assert.False(svc.LastLoadWasCorrupt);
    }

    private sealed class SqliteBackend : ISettingsBackend
    {
        private readonly SqliteDownloadStore _s; public SqliteBackend(SqliteDownloadStore s) => _s = s;
        public string? Get(string key) => _s.GetSetting(key);
        public void Set(string key, string value) => _s.SetSetting(key, value);
    }
}

public class CaptureFilterTests
{
    private static readonly AppSettings S = new();

    [Fact] public void Wildcards()
    {
        Assert.True(Wildcard.IsMatch("*.update.microsoft.com", "x.update.microsoft.com"));
        Assert.False(Wildcard.IsMatch("*.update.microsoft.com", "update.microsoft.com"));
        Assert.True(Wildcard.IsMatch("R0*", "r07")); Assert.True(Wildcard.IsMatch("A?C", "abc")); Assert.False(Wildcard.IsMatch("A?C", "abbc"));
        Assert.False(Wildcard.IsMatch("zip", "zipx"));
    }

    [Fact] public void Default_file_types_and_exclusions_from_reference()
    {
        foreach (var f in new[] { "a.zip", "b.EXE", "c.mp4", "d.r00", "e.R15", "f.iso", "g.msu", "h.pdf" }) Assert.True(CaptureFilter.IsAutoStartType(f, S), f);
        foreach (var f in new[] { "a.txt", "b.html", "c.docx", "d", "e.jpg" }) Assert.False(CaptureFilter.IsAutoStartType(f, S), f);
        Assert.True(CaptureFilter.ShouldAutoStart(new Uri("https://example.com/files/setup.exe"), null, S));
        Assert.False(CaptureFilter.ShouldAutoStart(new Uri("https://x.update.microsoft.com/setup.exe"), null, S), "excluded site");
        Assert.False(CaptureFilter.ShouldAutoStart(new Uri("https://download.windowsupdate.com/a.cab.zip"), null, S));
        Assert.False(CaptureFilter.ShouldAutoStart(new Uri("ftp://example.com/a.zip"), null, S), "only http(s)");
        Assert.True(CaptureFilter.ShouldAutoStart(new Uri("https://example.com/dl?id=3"), "report.pdf", S), "file name from Content-Disposition wins");
    }

    [Fact] public void Excluded_addresses_list()
    {
        var s = new AppSettings(); s.ExcludedAddresses.Add("https://example.com/private/*");
        Assert.False(CaptureFilter.ShouldAutoStart(new Uri("https://example.com/private/x.zip"), null, s));
        Assert.True(CaptureFilter.ShouldAutoStart(new Uri("https://example.com/public/x.zip"), null, s));
    }
}

public class CoreServiceTests
{
    [Fact] public void Queue_service_creates_updates_and_removes_extra_queues()
    {
        var queues = new QueueService();
        Assert.Equal(2, queues.Queues.Count);
        var extra = queues.Add("Night", 3);
        Assert.Equal("Night", extra.Name); Assert.Equal(3, extra.MaxConcurrent);
        Assert.True(queues.Update(extra with { MaxConcurrent = 5 }));
        Assert.Equal(5, queues.Get(extra.Id)!.MaxConcurrent);
        Assert.True(queues.Remove(extra.Id)); Assert.Null(queues.Get(extra.Id));
        Assert.False(queues.Remove(1));
    }

    [Fact] public async Task Engine_start_and_stop_queue_affect_only_members()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("main-queue.zip", 10_000_000, 1);
        env.Server.AddGenerated("sync-queue.zip", 10_000_000, 2);
        var main = await env.Engine.AddAsync(new DownloadRequest { Url = env.Server.UrlFor("main-queue.zip").AbsoluteUri, QueueId = 1, SpeedLimitBytesPerSecond = 50_000, StartImmediately = false });
        var sync = await env.Engine.AddAsync(new DownloadRequest { Url = env.Server.UrlFor("sync-queue.zip").AbsoluteUri, QueueId = 2, StartImmediately = false });

        env.Engine.ResumeQueue(1);
        var timeout = DateTime.UtcNow.AddSeconds(5);
        while (!main.IsActive && DateTime.UtcNow < timeout) await Task.Delay(20);
        Assert.True(main.IsActive, "main queue should start");
        Assert.Equal(DownloadState.Paused, sync.State);
        await env.Engine.PauseQueueAsync(1);
        Assert.Equal(DownloadState.Paused, main.State);
        Assert.Equal(DownloadState.Paused, sync.State);
    }

    [Fact] public void Scheduler_starts_once_and_stops_when_the_daily_window_ends()
    {
        var scheduler = new SchedulerService();
        var schedule = new Schedule
        {
            Name = "Night",
            Enabled = true,
            StartTime = TimeSpan.FromHours(1),
            StopTime = TimeSpan.FromHours(3),
            Days = new[] { DayOfWeek.Friday }
        };
        scheduler.Add(schedule);
        int starts = 0, stops = 0;
        scheduler.Started += _ => starts++;
        scheduler.Stopped += _ => stops++;

        scheduler.Tick(new DateTimeOffset(2026, 12, 25, 2, 0, 0, TimeSpan.Zero));
        scheduler.Tick(new DateTimeOffset(2026, 12, 25, 2, 30, 0, TimeSpan.Zero));
        Assert.Equal(1, starts);
        Assert.Equal(0, stops);
        scheduler.Tick(new DateTimeOffset(2026, 12, 25, 3, 0, 0, TimeSpan.Zero));
        Assert.Equal(1, stops);
    }

    [Fact] public void Settings_copy_keeps_excluded_address_editor_and_nested_configuration_isolated()
    {
        var source = new AppSettings();
        source.ExcludedAddressesText = "https://one.example/*\r\nhttps://two.example/*";
        source.Schedules.Add(new Schedule { Name = "Night", Days = new[] { DayOfWeek.Friday } });
        var copy = new AppSettings();
        copy.CopyFrom(source);

        Assert.Equal(2, copy.ExcludedAddresses.Count);
        Assert.Equal(source.ExcludedAddressesText, copy.ExcludedAddressesText);
        copy.Schedules[0].Days[0] = DayOfWeek.Sunday;
        Assert.Equal(DayOfWeek.Friday, source.Schedules[0].Days[0]);
    }

    [Fact] public async Task Grabber_crawls_same_host_pages_and_queues_only_matching_files()
    {
        using var portProbe = new TcpListener(IPAddress.Loopback, 0);
        portProbe.Start();
        var port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
        portProbe.Stop();
        using var listener = new HttpListener();
        var baseUrl = $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(baseUrl);
        listener.Start();
        var server = Task.Run(async () =>
        {
            try
            {
                while (listener.IsListening)
                {
                    var context = await listener.GetContextAsync();
                    var path = context.Request.Url?.AbsolutePath;
                    if (path == "/")
                    {
                        var body = System.Text.Encoding.UTF8.GetBytes("<a href='/nested/'>next</a><a href='/file.zip'>zip</a>");
                        context.Response.ContentType = "text/html";
                        context.Response.ContentLength64 = body.Length;
                        if (context.Request.HttpMethod != "HEAD") await context.Response.OutputStream.WriteAsync(body);
                    }
                    else if (path == "/nested/")
                    {
                        var body = System.Text.Encoding.UTF8.GetBytes("<a href='/ignored.pdf'>pdf</a>");
                        context.Response.ContentType = "text/html";
                        context.Response.ContentLength64 = body.Length;
                        if (context.Request.HttpMethod != "HEAD") await context.Response.OutputStream.WriteAsync(body);
                    }
                    else if (path == "/file.zip")
                    {
                        context.Response.ContentLength64 = 3;
                    }
                    else
                    {
                        context.Response.StatusCode = (int)HttpStatusCode.NotFound;
                    }
                    context.Response.Close();
                }
            }
            catch (HttpListenerException) { }
            catch (ObjectDisposedException) { }
        });

        var engine = new SwiftFetch.Engine.Core.DownloadEngine(new SwiftFetch.Engine.Persistence.InMemoryDownloadStore());
        await using var _ = engine;
        using var grabber = new GrabberService(engine);
        var queued = await grabber.CrawlAndQueueAsync(new GrabberProject
        {
            StartUrl = baseUrl,
            Depth = 1,
            FileTypes = "*.zip",
            MaximumFileSize = 3,
            DestinationDirectory = Path.GetTempPath()
        });
        listener.Close();
        await server;

        Assert.Equal(1, queued);
        var download = engine.Jobs.Single().Snapshot();
        Assert.Equal(baseUrl + "file.zip", download.Url);
        Assert.Equal(1L, download.QueueId);
        Assert.Equal(DownloadState.Paused, download.State);
    }

    [Fact] public void Batch_expander_handles_padding_ranges_and_steps()
    {
        Assert.Equal(new[] { "file001.jpg", "file003.jpg", "file005.jpg" }, BatchUrlExpander.Expand("file[001-005:2].jpg"));
        Assert.Equal(new[] { "file5.jpg", "file4.jpg", "file3.jpg" }, BatchUrlExpander.Expand("file[5-3].jpg"));
        Assert.Equal(new[] { "https://example.com/a.zip" }, BatchUrlExpander.Expand("https://example.com/a.zip"));
    }

    [Fact] public void Secret_protector_roundtrip_and_scheduler_due_time()
    {
        var protector = new LocalSecretProtector();
        Assert.Equal("private", protector.Unprotect(protector.Protect("private")));
        var scheduler = new SchedulerService();
        var schedule = new Schedule { Name = "Night", Enabled = true, StartTime = TimeSpan.FromHours(1), StopTime = TimeSpan.FromHours(3), Days = new[] { DayOfWeek.Friday } };
        scheduler.Add(schedule);
        Assert.Null(scheduler.FindDue(new DateTimeOffset(2026, 12, 24, 5, 0, 0, TimeSpan.Zero)));
        Assert.NotNull(scheduler.FindDue(new DateTimeOffset(2026, 12, 25, 2, 0, 0, TimeSpan.Zero)));
    }
}

public class CategoryTests
{
    [Fact] public void Classification_and_folders()
    {
        var c = new CategoryService();
        Assert.Equal("Programs", c.Classify("dotnet-sdk-10.0.404-win-x64.exe").Name);      // D1/D9: saved under Downloads\Programs\
        Assert.Equal("Compressed", c.Classify("a.tar.GZ").Name); Assert.Equal("Video", c.Classify("clip.MKV").Name);
        Assert.Equal("Music", c.Classify("x.mp3").Name); Assert.Equal("Documents", c.Classify("x.pdf").Name);
        Assert.True(c.Classify("unknown.xyz").IsGeneral); Assert.True(c.Classify("noextension").IsGeneral);
        Assert.Equal(Path.Combine("dl", "Programs"), c.DefaultDirectory(c.Classify("a.exe"), "dl"));
        Assert.Equal("dl", c.DefaultDirectory(CategoryService.General, "dl"));
        Assert.Equal(new[] { "Compressed", "Documents", "Music", "Programs", "Video" }, c.Categories.Select(x => x.Name).ToArray());
    }
}

public class RowFormatterTests
{
    private static DownloadRecord Rec(DownloadState st, long total, long done) => new()
    { Id = 1, FileName = "dotnet-sdk-10.0.404-win-x64.exe", Url = "https://builds.example/x.exe", State = st, TotalSize = total, BytesDownloaded = done,
      CreatedUtc = new DateTime(2026, 12, 1, 6, 5, 4, DateTimeKind.Utc), CompletedUtc = new DateTime(2026, 12, 1, 6, 9, 0, DateTimeKind.Utc) };

    [Fact] public void Completed_row_matches_D1()
    {
        var t = RowFormatter.Format(Rec(DownloadState.Completed, (long)(208.35 * 1048576), (long)(208.35 * 1048576)), null, TimeZoneInfo.Utc);
        Assert.Equal("208.35  MB", t.Size); Assert.Equal("Complete", t.Status); Assert.Equal("", t.TimeLeft); Assert.Equal("", t.Rate);
        Assert.True(t.LastTry.StartsWith("Dec 01 0"), "reference shows 'Dec 01 0…' : " + t.LastTry);
    }

    [Fact] public void Downloading_row_shows_rate_eta_and_percent()
    {
        var r = Rec(DownloadState.Downloading, 200 * 1048576L, 50 * 1048576L);
        var p = new DownloadProgress(1, DownloadState.Downloading, 50 * 1048576L, 200 * 1048576L, 1.5 * 1048576, TimeSpan.FromSeconds(100), 8, Array.Empty<SegmentProgress>());
        var t = RowFormatter.Format(r, p, TimeZoneInfo.Utc);
        Assert.Equal("25.00%", t.Status); Assert.Equal("1.500  MB/sec", t.Rate); Assert.Equal("1 min 40 sec", t.TimeLeft); Assert.Equal("200.00  MB", t.Size);
    }

    [Fact] public void Columns_match_reference_order()
        => Assert.Equal(new[] { "File Name", "Q", "Size", "Status", "Time left", "Transfer rate", "Last Try ...", "Description" }, ListColumns.All.Select(c => c.Header).ToArray());
}

public class StatusDialogTests
{
    [Fact] public void Status_dialog_text_matches_D9()
    {
        long total = (long)(208.355 * 1048576);
        var r = new DownloadRecord { FileName = "dotnet-sdk-10.0.404-win-x64.exe", Url = "https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.404/dotnet-sdk-10.0.404-win-x64.exe", TotalSize = total };
        var segs = new[]
        {
            new SegmentProgress(0, 0, total / 2, (long)(1.543 * 1048576), true),
            new SegmentProgress(1, total / 2 + 1, total - 1, 0, true)
        };
        var p = new DownloadProgress(1, DownloadState.Downloading, (long)(1.842 * 1048576), total, 1.140 * 1048576, TimeSpan.FromSeconds(181), 2, segs);
        var t = StatusDialogFormatter.Format(r, p, resumeKnown: false);
        Assert.Equal("dotnet-sdk-10.0.404-win-x64.exe", t.Title);
        Assert.Equal("Receiving data...", t.Status); Assert.Equal("208.355  MB", t.FileSize); Assert.Equal("1.842  MB ( 0.88 % )", t.Downloaded);
        Assert.Equal("1.140  MB/sec", t.Rate); Assert.Equal("3 min 1 sec", t.TimeLeft); Assert.Equal("(unknown)", t.ResumeCapability);
        Assert.Equal(7, t.Connections.Count, "list always shows at least 7 numbered rows");
        Assert.Equal("1.543  MB", t.Connections[0].Downloaded); Assert.Equal("Receiving data...", t.Connections[0].Info);
        Assert.Equal("Send GET...", t.Connections[1].Info);   // connection that has not received data yet (D9 row 2)
        Assert.Equal("", t.Connections[3].Info);
        Assert.Equal(2, t.Bar.Count); Assert.InRange(t.Bar[1].Start, 0.49, 0.51, "second segment starts mid-file");
    }
}
