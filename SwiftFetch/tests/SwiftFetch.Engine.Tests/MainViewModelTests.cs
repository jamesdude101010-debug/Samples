using SwiftFetch.App.Core.Categories;
using SwiftFetch.App.Core.Commands;
using SwiftFetch.App.Core.Settings;
using SwiftFetch.App.Core.ViewModels;
using SwiftFetch.Engine.Core;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.Engine.Tests;

internal sealed class FakeDialogs : IDialogService
{
    public AddUrlResult? NextAddUrl; public DeleteChoice NextDelete = DeleteChoice.ListOnly; public string? NextFind;
    public List<string> Messages = new(); public List<DownloadJob> StatusShown = new(); public bool ExitRequested; public int DeleteAsked;
    public Task<AddUrlResult?> ShowAddUrlAsync() => Task.FromResult(NextAddUrl);
    public List<DownloadInfoViewModel> InfoShown = new();
    /// <summary>Scripts the "Download File Info" dialog: default = probe, accept, Start Download.</summary>
    public Func<DownloadInfoViewModel, Task<DownloadInfoOutcome>>? InfoScript;
    public async Task<DownloadInfoOutcome> ShowDownloadInfoAsync(DownloadInfoViewModel vm)
    {
        InfoShown.Add(vm);
        if (InfoScript != null) return await InfoScript(vm);
        await vm.ProbeAsync();
        return await vm.StartAsync(true);
    }
    public void ShowDownloadStatus(DownloadJob job) => StatusShown.Add(job);
    public DeleteChoice AskDelete(int count, bool anyUnfinished, bool anyCompleted) { DeleteAsked++; return NextDelete; }
    public Task<string?> PromptFindAsync(string? previous) => Task.FromResult(NextFind);
    public void ShowMessage(string title, string text) => Messages.Add(title + ": " + text);
    public void RequestExit() => ExitRequested = true;
}

public class MainViewModelTests
{
    private static async Task<(Env env, MainViewModel vm, FakeDialogs dlg)> Make(Action<AppSettings>? cfg = null)
    {
        var env = await Env.CreateAsync();
        var dlg = new FakeDialogs(); var s = new AppSettings(); cfg?.Invoke(s);
        var vm = new MainViewModel(env.Engine, new CategoryService(), s, dlg, new ImmediateDispatcher());
        return (env, vm, dlg);
    }

    private static async Task Until(Func<bool> c, string what) => await Env.WaitUntil(c, 30, what);

    [Fact] public async Task Add_url_creates_row_opens_status_window_and_completes_into_category_folder()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        env.Server.AddGenerated("tools/setup.exe", 600_000, seed: 3);
        dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor("tools/setup.exe").AbsoluteUri, null, null);
        Assert.True(vm.IsEnabled(CommandId.AddUrl));
        await vm.ExecuteAsync(CommandId.AddUrl);
        Assert.Equal(1, vm.Rows.Count); Assert.Equal(1, dlg.StatusShown.Count, "status window shown (Show start download dialog = on)");
        await Until(() => vm.Rows[0].Status == "Complete", "row shows Complete");
        var row = vm.Rows[0];
        Assert.Equal("setup.exe", row.FileName); Assert.Equal("585.94  KB", row.Size);
        Assert.Equal(System.IO.Path.Combine(env.OutDir, "Programs"), System.IO.Path.GetDirectoryName(row.Job.Snapshot().FinalPath)!, "exe goes to <Downloads>\\Programs like the reference");
    }

    [Fact] public async Task Cancelled_add_dialog_adds_nothing_and_setting_can_skip_the_file_info_step()
    {
        var (env, vm, dlg) = await Make(s => s.ShowStartDownloadDialog = false);
        await using var _ = env;
        await vm.ExecuteAsync(CommandId.AddUrl);
        Assert.Equal(0, vm.Rows.Count);
        env.Server.AddGenerated("a.zip", 1000);
        dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor("a.zip").AbsoluteUri, null, null);
        await vm.ExecuteAsync(CommandId.AddUrl);
        Assert.Equal(0, dlg.InfoShown.Count, "File Info step skipped when 'Show start download dialog' is off");
        Assert.Equal(1, dlg.StatusShown.Count, "the progress window still opens");
        await Until(() => vm.Rows.Count == 1 && vm.Rows[0].Status == "Complete", "downloaded directly");
    }

    [Fact] public async Task Authorization_from_add_dialog_is_used()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        env.Server.AddGenerated("priv.zip", 5000, 1, r => { r.RequireUser = "bob"; r.RequirePassword = "pw"; });
        dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor("priv.zip").AbsoluteUri, "bob", "pw");
        await vm.ExecuteAsync(CommandId.AddUrl);
        await Until(() => vm.Rows[0].Status == "Complete", "complete with credentials");
    }

    [Fact] public async Task Stop_and_resume_update_row_and_command_states()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        env.Server.AddGenerated("big.mp4", 6 * 1024 * 1024, 4, r => r.BytesPerSecond = 400_000);
        dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor("big.mp4").AbsoluteUri, null, null);
        await vm.ExecuteAsync(CommandId.AddUrl);
        await Until(() => vm.Rows[0].State == DownloadState.Downloading && vm.Rows[0].Rate != "", "downloading with rate shown");
        vm.SetSelection(new[] { vm.Rows[0] });
        Assert.True(vm.IsEnabled(CommandId.Stop)); Assert.True(vm.IsEnabled(CommandId.StopAll)); Assert.False(vm.IsEnabled(CommandId.Resume));
        await vm.ExecuteAsync(CommandId.Stop);
        await Until(() => vm.Rows[0].State == DownloadState.Paused, "paused");
        Assert.True(vm.IsEnabled(CommandId.Resume)); Assert.False(vm.IsEnabled(CommandId.Stop)); Assert.False(vm.IsEnabled(CommandId.StopAll));
        Assert.Equal("", vm.Rows[0].Rate); Assert.True(vm.Rows[0].Status.EndsWith("%"), "paused row keeps its percentage: " + vm.Rows[0].Status);
        env.Server.Add("big.mp4", new SwiftFetch.TestServer.ServedResource { Length = 6 * 1024 * 1024, Seed = 4 });
        await vm.ExecuteAsync(CommandId.Resume);
        await Until(() => vm.Rows[0].Status == "Complete", "completed after resume");
    }

    [Fact] public async Task Delete_asks_and_respects_choice_and_delete_all_completed_works()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        foreach (var n in new[] { "a.zip", "b.zip", "c.zip" }) env.Server.AddGenerated(n, 2000);
        var jobs = new List<DownloadJob>();
        foreach (var n in new[] { "a.zip", "b.zip", "c.zip" }) { dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor(n).AbsoluteUri, null, null); await vm.ExecuteAsync(CommandId.AddUrl); }
        await Until(() => vm.Rows.Count == 3 && vm.Rows.All(r => r.Status == "Complete"), "3 completed");
        var pathA = vm.Rows[0].Job.Snapshot().FinalPath!;
        vm.SetSelection(new[] { vm.Rows[0] });
        dlg.NextDelete = DeleteChoice.Cancel; await vm.ExecuteAsync(CommandId.Delete);
        Assert.Equal(3, vm.Rows.Count, "cancel keeps the row"); Assert.Equal(1, dlg.DeleteAsked);
        dlg.NextDelete = DeleteChoice.ListAndFiles; await vm.ExecuteAsync(CommandId.Delete);
        await Until(() => vm.Rows.Count == 2, "row removed"); Assert.False(File.Exists(pathA), "file deleted with 'list and files'");
        await vm.ExecuteAsync(CommandId.DeleteAllCompleted);
        await Until(() => vm.Rows.Count == 0, "all completed removed");
        Assert.False(vm.IsEnabled(CommandId.DeleteAllCompleted));
    }

    [Fact] public async Task Category_tree_filters_rows()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        Assert.Equal(new[] { "All Downloads", "Unfinished", "Finished", "Grabber projects", "Queues" }, vm.CategoryTree.Select(n => n.Name).ToArray());
        Assert.Equal(new[] { "Compressed", "Documents", "Music", "Programs", "Video" }, vm.CategoryTree[0].Children.Select(n => n.Name).ToArray());
        foreach (var n in new[] { "x.zip", "y.mp3", "z.exe" }) { env.Server.AddGenerated(n, 3000); dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor(n).AbsoluteUri, null, null); await vm.ExecuteAsync(CommandId.AddUrl); }
        await Until(() => vm.Rows.Count == 3 && vm.Rows.All(r => r.Status == "Complete"), "all done");
        vm.SelectedNode = vm.CategoryTree[0].Children.Single(c => c.Name == "Music");
        Assert.Equal(new[] { "y.mp3" }, vm.Rows.Select(r => r.FileName).ToArray());
        vm.SelectedNode = vm.CategoryTree[1]; Assert.Equal(0, vm.Rows.Count, "Unfinished is empty");
        vm.SelectedNode = vm.CategoryTree[2]; Assert.Equal(3, vm.Rows.Count, "Finished has all three");
        vm.SelectedNode = vm.CategoryTree[4]; Assert.Equal(0, vm.Rows.Count, "no queue service yet");
        vm.SelectedNode = vm.CategoryTree[0]; Assert.Equal(3, vm.Rows.Count);
    }

    [Fact] public async Task Find_and_find_next_cycle_through_matches_and_report_misses()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        foreach (var n in new[] { "alpha-1.zip", "beta.zip", "alpha-2.zip" }) { env.Server.AddGenerated(n, 1000); dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor(n).AbsoluteUri, null, null); await vm.ExecuteAsync(CommandId.AddUrl); }
        await Until(() => vm.Rows.Count == 3 && vm.Rows.All(r => r.Status == "Complete"), "all done");
        dlg.NextFind = "ALPHA";
        await vm.ExecuteAsync(CommandId.Find);
        Assert.Equal("alpha-1.zip", vm.Selection.Single().FileName);
        await vm.ExecuteAsync(CommandId.FindNext); Assert.Equal("alpha-2.zip", vm.Selection.Single().FileName);
        await vm.ExecuteAsync(CommandId.FindNext); Assert.Equal("alpha-1.zip", vm.Selection.Single().FileName, "wraps around");
        dlg.NextFind = "nomatch"; await vm.ExecuteAsync(CommandId.Find);
        Assert.True(dlg.Messages.Any(m => m.Contains("not found")));
    }

    [Fact] public async Task Redownload_replaces_the_entry_with_a_fresh_download_of_the_same_file()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        var res = env.Server.AddGenerated("again.zip", 5000, 1);
        dlg.NextAddUrl = new AddUrlResult(env.Server.UrlFor("again.zip").AbsoluteUri, null, null); await vm.ExecuteAsync(CommandId.AddUrl);
        await Until(() => vm.Rows.Count == 1 && vm.Rows[0].Status == "Complete", "first done");
        var path = vm.Rows[0].Job.Snapshot().FinalPath!; var oldId = vm.Rows[0].Id;
        res.Seed = 2;
        vm.SetSelection(new[] { vm.Rows[0] });
        Assert.True(vm.IsEnabled(CommandId.Redownload));
        await vm.ExecuteAsync(CommandId.Redownload);
        await Until(() => vm.Rows.Count == 1 && vm.Rows[0].Id != oldId && vm.Rows[0].Status == "Complete", "second done");
        Assert.Equal(path, vm.Rows[0].Job.Snapshot().FinalPath, "same target name, overwritten");
        Assert.Equal(SwiftFetch.TestServer.ContentGenerator.Sha256Hex(5000, 2), SwiftFetch.TestServer.ContentGenerator.Sha256HexOfFile(path));
    }

    [Fact] public async Task Not_yet_implemented_commands_stay_disabled_and_simple_commands_work()
    {
        var (env, vm, dlg) = await Make();
        await using var _ = env;
        foreach (var c in new[] { CommandId.Scheduler, CommandId.Options, CommandId.RunSiteGrabber, CommandId.StartQueue, CommandId.Grabber, CommandId.AddBatch })
            Assert.False(vm.IsEnabled(c), c + " has no implementation yet and must not be clickable");
        Assert.True(vm.CategoriesVisible);
        await vm.ExecuteAsync(CommandId.HideCategories); Assert.False(vm.CategoriesVisible); Assert.Equal("Show categories", vm.HideCategoriesLabel);
        await vm.ExecuteAsync(CommandId.HideCategories); Assert.True(vm.CategoriesVisible);
        await vm.ExecuteAsync(CommandId.Exit); Assert.True(dlg.ExitRequested);
        // every command that is claimed as implemented is actually reachable from a menu or the toolbar
        var reachable = MainMenu.TopLevel.SelectMany(t => t.Children!).Where(i => i.Command != null).Select(i => i.Command!.Value)
            .Concat(MainMenu.ToolbarButtons.Select(b => b.Command)).ToHashSet();
        foreach (var c in MainViewModel.Implemented) Assert.True(reachable.Contains(c), c + " is implemented but not reachable from the UI");
    }
}
