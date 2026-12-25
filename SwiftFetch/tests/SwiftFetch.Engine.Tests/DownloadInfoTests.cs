using SwiftFetch.App.Core.Categories;
using SwiftFetch.App.Core.Commands;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.Engine.Model;
using SwiftFetch.TestServer;

namespace SwiftFetch.Engine.Tests;

/// <summary>The "Add URL → Download File Info → Start" workflow, against the real engine and the local HTTP server.</summary>
public class DownloadInfoTests
{
    private static DownloadInfoViewModel Vm(Env env, string path, string? user = null, string? pass = null, AppSettings? s = null)
        => new(env.Engine, new CategoryService(), s ?? new AppSettings(), new AddUrlResult(env.Server.UrlFor(path).AbsoluteUri, user, pass));

    [Fact] public async Task Probe_fills_in_size_resume_support_and_real_file_name()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("dl", 600_000, 1, r => r.ContentDisposition = "attachment; filename=\"Quarterly Report.pdf\"");
        var vm = Vm(env, "dl?id=7");
        Assert.Equal(ProbeState.Idle, vm.State);
        await vm.ProbeAsync();
        Assert.Equal(ProbeState.Ready, vm.State); Assert.Equal("585.938  KB", vm.SizeText); Assert.Equal("Yes", vm.ResumeText);
        Assert.Equal("Quarterly Report.pdf", vm.FileName, "Content-Disposition name replaces the URL's 'dl'");
        Assert.Equal("Documents", vm.Category.Name); Assert.Equal(System.IO.Path.Combine(env.OutDir, "Documents"), vm.Directory);
        Assert.True(vm.CanStart); Assert.Null(vm.ValidationError);
        Assert.Equal(System.IO.Path.Combine(env.OutDir, "Documents", "Quarterly Report.pdf"), vm.TargetPreview);
    }

    [Fact] public async Task Server_without_ranges_is_reported_and_unknown_size_is_handled()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("n.zip", 5000, 1, r => { r.SupportsRange = false; r.UnknownLength = true; });
        var vm = Vm(env, "n.zip"); await vm.ProbeAsync();
        Assert.Equal("No", vm.ResumeText); Assert.Equal("Unknown", vm.SizeText); Assert.Equal(ProbeState.Ready, vm.State);
    }

    [Fact] public async Task Missing_file_and_unreachable_server_give_readable_errors_and_still_allow_start()
    {
        await using var env = await Env.CreateAsync();
        var vm = Vm(env, "nope.zip"); await vm.ProbeAsync();
        Assert.Equal(ProbeState.Failed, vm.State); Assert.Contains("not found", vm.Error); Assert.True(vm.CanStart, "user may still add it");

        int deadPort; await using (var tmp = new TestHttpServer().Start()) deadPort = tmp.Port;
        var dead = new DownloadInfoViewModel(env.Engine, new CategoryService(), new AppSettings(), new AddUrlResult($"http://127.0.0.1:{deadPort}/x.zip", null, null));
        await dead.ProbeAsync();
        Assert.Equal(ProbeState.Failed, dead.State); Assert.Contains("Cannot connect", dead.Error);

    }

    [Fact] public async Task Authorization_required_then_supplied()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("priv.bin", 4000, 1, r => { r.RequireUser = "bob"; r.RequirePassword = "pw"; });
        var vm = Vm(env, "priv.bin"); await vm.ProbeAsync();
        Assert.Equal(ProbeState.Failed, vm.State); Assert.Contains("login", vm.Error); Assert.True(vm.UseAuthorization, "login fields get switched on");
        vm.User = "bob"; vm.Password = "wrong"; await vm.ProbeAsync(); Assert.Equal(ProbeState.Failed, vm.State);
        vm.Password = "pw"; await vm.ProbeAsync(); Assert.Equal(ProbeState.Ready, vm.State);
        var res = await vm.StartAsync(true);
        await env.Completed(res.Job!); env.VerifyFile(res.Job!, 4000, 1);
    }

    [Fact] public async Task Slow_server_times_out_and_probe_can_be_cancelled()
    {
        await using var env = await Env.CreateAsync(o => o.ResponseHeaderTimeout = TimeSpan.FromMilliseconds(400));
        env.Server.AddGenerated("slow.zip", 10, 1, r => r.FirstByteDelay = TimeSpan.FromSeconds(5));
        var vm = Vm(env, "slow.zip"); await vm.ProbeAsync();
        Assert.Equal(ProbeState.Failed, vm.State); Assert.Contains("did not answer in time", vm.Error);

        await using var env2 = await Env.CreateAsync(o => o.ResponseHeaderTimeout = TimeSpan.FromSeconds(30));
        env2.Server.AddGenerated("slow.zip", 10, 1, r => r.FirstByteDelay = TimeSpan.FromSeconds(10));
        var vm2 = Vm(env2, "slow.zip");
        var t = vm2.ProbeAsync();
        await Env.WaitUntil(() => vm2.State == ProbeState.Probing, 5, "probing");
        Assert.False(vm2.CanStart, "cannot start while probing");
        vm2.CancelProbe(); await t;
        Assert.Equal(ProbeState.Idle, vm2.State); Assert.Null(vm2.Error);
    }

    [Fact] public async Task Editing_the_name_follows_category_and_folder_until_the_user_picks_a_folder()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("f.xyz", 100);
        var vm = Vm(env, "f.xyz"); await vm.ProbeAsync();
        Assert.True(vm.Category.IsGeneral); Assert.Equal(env.OutDir, vm.Directory);
        vm.FileName = "song.mp3";
        Assert.Equal("Music", vm.Category.Name); Assert.Equal(System.IO.Path.Combine(env.OutDir, "Music"), vm.Directory);
        vm.Category = vm.Categories.Single(c => c.Name == "Video");
        Assert.Equal(System.IO.Path.Combine(env.OutDir, "Video"), vm.Directory, "explicit category choice moves the folder");
        vm.FileName = "song.zip"; Assert.Equal("Video", vm.Category.Name, "explicit category is kept");
        vm.Directory = @"D:\Custom";
        vm.Category = vm.Categories.Single(c => c.Name == "Music");
        Assert.Equal(@"D:\Custom", vm.Directory, "a folder typed by the user is never overwritten");
    }

    [Fact] public async Task Validation_rejects_bad_names_and_folders()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("f.bin", 100);
        var vm = Vm(env, "f.bin"); await vm.ProbeAsync();
        vm.FileName = ""; Assert.Contains("file name", vm.ValidationError); Assert.False(vm.CanStart);
        vm.FileName = "a:b.bin"; Assert.Contains("characters", vm.ValidationError);
        vm.FileName = "ok.bin."; Assert.Contains("dot", vm.ValidationError);
        vm.FileName = "ok.bin"; Assert.Null(vm.ValidationError);
        vm.Directory = ""; Assert.Contains("folder", vm.ValidationError);
        vm.Directory = "relative\\path"; Assert.Contains("full path", vm.ValidationError);
        await Assert.ThrowsAsync<InvalidOperationException>(() => vm.StartAsync(true));
        vm.Directory = env.OutDir; Assert.Null(vm.ValidationError); Assert.True(vm.CanStart);
    }

    [Fact] public async Task Duplicate_names_are_previewed_and_duplicate_urls_flagged()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("same.zip", 2000, 1);
        var first = Vm(env, "same.zip"); await first.ProbeAsync();
        var j1 = (await first.StartAsync(true)).Job!; await env.Completed(j1);
        var second = Vm(env, "same.zip"); await second.ProbeAsync();
        Assert.Equal(System.IO.Path.Combine(env.OutDir, "Compressed", "same (1).zip"), second.TargetPreview);
        Assert.Contains("already in the list", second.DuplicateWarning);
        var j2 = (await second.StartAsync(true)).Job!; await env.Completed(j2);
        Assert.Equal("same (1).zip", System.IO.Path.GetFileName(env.FinalPath(j2)));
    }

    [Fact] public async Task Start_creates_a_real_download_with_the_edited_name_folder_and_description()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("raw.bin", 700_000, 9);
        var vm = Vm(env, "raw.bin"); await vm.ProbeAsync();
        var custom = System.IO.Path.Combine(env.Root, "my stuff"); 
        vm.FileName = "renamed file.dat"; vm.Directory = custom; vm.Connections = 3; vm.Description = "test download";
        var outcome = await vm.StartAsync(true);
        Assert.True(outcome.StartedNow);
        await env.Completed(outcome.Job!);
        Assert.Equal(System.IO.Path.Combine(custom, "renamed file.dat"), env.FinalPath(outcome.Job!));
        env.VerifyFile(outcome.Job!, 700_000, 9);
        Assert.Equal("test download", outcome.Job!.Snapshot().Description);
        Assert.Equal(3, outcome.Job!.Snapshot().MaxConnections);
    }

    [Fact] public async Task Download_later_adds_a_paused_entry_without_transferring_data()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("later.bin", 50_000, 1);
        var vm = Vm(env, "later.bin"); await vm.ProbeAsync();
        env.Server.ClearLog();
        var o = await vm.StartAsync(false);
        await Task.Delay(300);
        Assert.False(o.StartedNow); Assert.Equal(DownloadState.Paused, o.Job!.State); Assert.Equal(0, env.Server.Requests.Count, "nothing requested yet");
    }

    [Fact] public async Task Only_add_to_queue_setting_keeps_start_action_paused()
    {
        await using var env = await Env.CreateAsync();
        env.Server.AddGenerated("queued.bin", 50_000, 1);
        var settings = new AppSettings { OnlyAddToQueueWithoutStarting = true };
        var vm = Vm(env, "queued.bin", s: settings);
        await vm.ProbeAsync();
        env.Server.ClearLog();
        var outcome = await vm.StartAsync(true);
        Assert.False(outcome.StartedNow);
        Assert.Equal(DownloadState.Paused, outcome.Job!.State);
        Assert.Equal(0, env.Server.Requests.Count);
    }

    [Fact] public async Task Add_url_command_runs_the_whole_workflow_and_cancel_adds_nothing()
    {
        await using var env = await Env.CreateAsync();
        var dlg = new FakeDialogs(); var vm = new MainViewModel(env.Engine, new CategoryService(), new AppSettings(), dlg, new ImmediateDispatcher());
        env.Server.AddGenerated("wf/data.zip", 400_000, 5);
        dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor("wf/data.zip").AbsoluteUri, null, null);

        dlg.InfoScript = async info => { await info.ProbeAsync(); return DownloadInfoOutcome.Cancelled; };   // user presses Cancel
        await vm.ExecuteAsync(CommandId.AddUrl);
        Assert.Equal(0, vm.Rows.Count); Assert.Equal(0, dlg.StatusShown.Count);

        dlg.InfoScript = async info => { await info.ProbeAsync(); info.FileName = "chosen.zip"; return await info.StartAsync(true); };   // Start Download
        await vm.ExecuteAsync(CommandId.AddUrl);
        Assert.Equal(1, vm.Rows.Count); Assert.Equal(1, dlg.StatusShown.Count);
        await Env.WaitUntil(() => vm.Rows[0].Status == "Complete", 30, "complete");
        Assert.Equal("chosen.zip", vm.Rows[0].FileName);
        Assert.Equal("1 download", vm.StatusText);

        dlg.InfoScript = async info => { await info.ProbeAsync(); return await info.StartAsync(false); };      // Download Later
        await vm.ExecuteAsync(CommandId.AddUrl);
        Assert.Equal(2, vm.Rows.Count); Assert.Equal(1, dlg.StatusShown.Count, "no progress window for Download Later");
        Assert.Equal("2 downloads", vm.StatusText);
    }
}
