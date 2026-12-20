using System.IO.Pipes;
using PocketPDF.Application.Launch;
using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Viewer;

namespace PocketPDF.Tests;

/// <summary>
/// Command-line opening: the parser, the single-instance pipe (a real local named pipe, a real server and client), the startup queue and the end-to-end result in real MainViewModel tabs.
/// What cannot be tested here is Windows itself: how Windows splits a command line, a real second process, and window activation. Those are in docs/PHASE2H_COMMAND_LINE_REPORT.md.
/// </summary>
public sealed class LaunchTests
{
    private static string NewPipe() => "pocketpdf-test-" + Guid.NewGuid().ToString("N");

    private static async Task WaitFor(Func<bool> condition, string what)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition()) { if (DateTime.UtcNow > until) throw new Exception("Timed out waiting for: " + what); await Task.Delay(5); }
    }

    private static string Sep(string path) => path.Replace('\\', Path.DirectorySeparatorChar);

    private sealed class Recorder
    {
        public readonly List<string> Opened = [];
        public readonly List<string> Problems = [];
        public int Activations;
        public Func<IReadOnlyList<string>, Task>? OpenBehaviour;
        public LaunchCoordinator Coordinator { get; }
        public Recorder(bool inlineUi = true)
        {
            Coordinator = new LaunchCoordinator(async paths => { lock (Opened) Opened.AddRange(paths); if (OpenBehaviour is not null) await OpenBehaviour(paths); },
                problems => { lock (Problems) Problems.AddRange(problems); }, () => Interlocked.Increment(ref Activations), a => a());
        }
        public string[] OpenedSnapshot() { lock (Opened) return Opened.ToArray(); }
    }

    // ------------------------------------------------------------------ parser

    [Test] public void L01_no_arguments_means_normal_startup_nothing_to_open()
    {
        var plan = LaunchParser.Parse([], Directory.GetCurrentDirectory());
        Check.True(plan.IsEmpty && plan.Paths.Count == 0 && plan.Problems.Count == 0);
    }

    [Test] public void L02_one_and_several_paths_keep_their_order_and_become_full_paths()
    {
        using var t = new TempFolder();
        var a = t.File("a.pdf"); var b = t.File("b.pdf"); var c = t.File("c.pdf");
        var plan = LaunchParser.Parse([b, a, c], t.Root);
        Check.Equal(string.Join("|", new[] { b, a, c }), string.Join("|", plan.Paths)); Check.Equal(0, plan.Problems.Count);
        Check.Equal(a, LaunchParser.Parse([a], null).Paths.Single());      // an absolute path needs no working directory
    }

    [Test] public void L03_spaces_commas_quotes_and_non_english_characters_survive_unchanged()
    {
        using var t = new TempFolder();
        var names = new[] { "Annual Report 2026.pdf", "a, b; c.pdf", "résumé façade.pdf", "日本語の文書.pdf", "Привет мир.pdf", "مستند.pdf", "emoji 😀.pdf", "it's (final) [v2] & more.pdf" };
        var paths = names.Select(n => t.File(n)).ToArray();
        var plan = LaunchParser.Parse(paths, t.Root);
        Check.Equal(string.Join("|", paths), string.Join("|", plan.Paths));
        // Stray quotes left by a shell around a path (or by a trailing backslash before a quote) are removed, the name is not otherwise changed.
        Check.Equal(paths[0], LaunchParser.Parse(["\"" + paths[0] + "\""], t.Root).Paths.Single());
        Check.Equal(paths[0], LaunchParser.Parse([paths[0] + "\""], t.Root).Paths.Single());
        Check.Equal(paths[0], LaunchParser.Parse(["  " + paths[0] + "  "], t.Root).Paths.Single());
    }

    [Test] public void L04_relative_paths_are_resolved_against_the_launchers_folder_not_this_process()
    {
        using var t = new TempFolder();
        Directory.CreateDirectory(Path.Combine(t.Root, "Docs", "More"));
        var target = t.File(Sep(@"Docs\Report.pdf"));
        Check.True(!string.Equals(Directory.GetCurrentDirectory(), t.Root, StringComparison.Ordinal));
        Check.Equal(target, LaunchParser.Parse([Sep(@".\Docs\Report.pdf")], t.Root).Paths.Single());
        Check.Equal(target, LaunchParser.Parse([Sep(@"Docs\Report.pdf")], t.Root).Paths.Single());
        Check.Equal(target, LaunchParser.Parse([Sep(@"..\Report.pdf")], Path.Combine(t.Root, "Docs", "More")).Paths.Single());
        var none = LaunchParser.Parse([Sep(@"Docs\Report.pdf")], null);          // launcher folder unknown: refused with a reason, not guessed
        Check.True(none.Paths.Count == 0 && none.Problems.Single().Contains("relative"));
    }

    [Test] public void L05_the_same_file_named_twice_or_by_different_spellings_is_one_entry()
    {
        using var t = new TempFolder();
        var a = t.File("a.pdf"); t.File("b.pdf");
        var plan = LaunchParser.Parse([a, Sep(@".\a.pdf"), Path.Combine(t.Root, "x", "..", "a.pdf"), Path.Combine(t.Root, "b.pdf"), a], t.Root);
        Check.Equal(2, plan.Paths.Count); Check.Equal(0, plan.Problems.Count);
    }

    [Test] public void L06_arguments_that_are_not_usable_paths_are_explained_and_the_good_ones_still_count()
    {
        using var t = new TempFolder();
        var good = t.File("good.pdf");
        var plan = LaunchParser.Parse(["", "   ", "--help", "-x", "bad\0name.pdf", @"\\.\pipe\evil", good, new string('a', 40000)], t.Root);
        Check.Equal(good, plan.Paths.Single());
        Check.Equal(7, plan.Problems.Count);
        Check.True(plan.Problems.All(p => p.Length < 200));                       // long arguments are not echoed back whole
        Check.True(plan.Problems.Any(p => p.Contains("--help") && p.Contains("file paths only")));
        Check.True(plan.Problems.Any(p => p.Contains("device path")));
    }

    [Test] public void L07_a_very_long_argument_list_is_capped_with_a_message()
    {
        using var t = new TempFolder();
        var args = Enumerable.Range(0, LaunchParser.MaxArguments + 500).Select(i => Path.Combine(t.Root, $"f{i}.pdf")).ToArray();
        var plan = LaunchParser.Parse(args, t.Root);
        Check.Equal(LaunchParser.MaxArguments, plan.Paths.Count);
        Check.True(plan.Problems.Single().Contains(LaunchParser.MaxArguments.ToString()));
    }

    // ------------------------------------------------------------------ real end-to-end: parser + coordinator + MainViewModel + real DocumentInspector

    private static string Fixtures()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return Path.Combine(dir.FullName, "tests", "fixtures", "pdf");
        throw new DirectoryNotFoundException();
    }

    private static LaunchCoordinator Wire(Session s) =>
        new(paths => s.Main.OpenPathsAsync(paths), problems => s.Main.ReportLaunchProblems(problems), () => { }, a => a());

    [Test] public async Task L08_valid_pdfs_open_as_separate_tabs_with_the_last_one_selected()
    {
        using var t = new TempFolder();
        var s = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        await s.Started;
        var c = Wire(s); c.MarkReady();
        c.Enqueue(new LaunchRequest(t.Root, [t.File("one.pdf"), t.File("two words.pdf"), t.File("三.pdf")]));
        await WaitFor(() => s.Main.Tabs.Count == 3 && c.Pending == 0, "three tabs");
        Check.Equal("one.pdf|two words.pdf|三.pdf", string.Join("|", s.Main.Tabs.Select(x => x.FileName)));
        Check.True(ReferenceEquals(s.Main.SelectedTab, s.Main.Tabs[2]));
        Check.True(s.Main.Notification is null);
    }

    [Test] public async Task L09_mixed_valid_and_invalid_paths_open_the_valid_ones_and_explain_the_rest()
    {
        using var t = new TempFolder();
        var s = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        await s.Started;
        Directory.CreateDirectory(Path.Combine(t.Root, "A Folder"));
        var c = Wire(s); c.MarkReady();
        c.Enqueue(new LaunchRequest(t.Root, [Path.Combine(t.Root, "missing.pdf"), t.File("ok.pdf"), Path.Combine(t.Root, "A Folder"), t.File("notes.txt", "hello"), t.File("fake.pdf", "not a pdf at all"), "--bogus", t.File("ok2.pdf")]));
        await WaitFor(() => c.Pending == 0 && s.Main.Tabs.Count == 2, "valid ones opened");
        Check.Equal("ok.pdf|ok2.pdf", string.Join("|", s.Main.Tabs.Select(x => x.FileName)));
        var note = s.Main.Notification ?? "";
        Check.True(note.Contains("missing.pdf") && note.Contains("A Folder") && note.Contains("notes.txt") && note.Contains("fake.pdf") && note.Contains("--bogus"));
        Check.True(!note.Contains(t.Root));                                        // file names only, no folder paths echoed
    }

    [Test] public async Task L10_an_empty_file_an_unsupported_type_and_a_missing_folder_each_get_their_own_message()
    {
        using var t = new TempFolder();
        var s = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        await s.Started;
        var c = Wire(s); c.MarkReady();
        c.Enqueue(new LaunchRequest(t.Root, [t.File("empty.pdf", ""), t.File("image.png", "x"), Path.Combine(t.Root, "no-folder", "x.pdf")]));
        await WaitFor(() => c.Pending == 0 && s.Main.Notification is not null, "messages");
        Check.Equal(0, s.Main.Tabs.Count);
        Check.Equal(3, s.Main.Notification!.Split(Environment.NewLine).Length);
        Check.Equal("No file was opened", s.Main.StatusText);
    }

    [Test] public async Task L11_a_corrupt_pdf_gets_a_tab_that_says_so_and_does_not_stop_the_others()
    {
        using var t = new TempFolder();
        var pdf = new PrintingTests.FakePdf { FailOpenFor = p => p.EndsWith("broken.pdf") ? PdfErrorCode.NotPdfOrDamaged : null };
        var s = new Session(Path.Combine(t.Root, "data"), null, pdf);
        await s.Started;
        var c = Wire(s); c.MarkReady();
        c.Enqueue(new LaunchRequest(t.Root, [t.File("broken.pdf"), t.File("fine.pdf")]));
        await WaitFor(() => s.Main.Tabs.Count == 2 && s.Main.Tabs.All(x => x.Viewer!.State is ViewerState.Ready or ViewerState.Failed), "both settled");
        Check.Equal(ViewerState.Failed, s.Main.Tabs.Single(x => x.FileName == "broken.pdf").Viewer!.State);
        Check.Equal(ViewerState.Ready, s.Main.Tabs.Single(x => x.FileName == "fine.pdf").Viewer!.State);
    }

    [Test] public async Task L12_an_encrypted_pdf_opens_a_password_prompt_and_the_password_is_never_in_messages_or_logs()
    {
        using var t = new TempFolder();
        var pdf = new PrintingTests.FakePdf { RequiredPassword = "s3cret-launch-pw" };
        var s = new Session(Path.Combine(t.Root, "data"), null, pdf);
        await s.Started;
        var c = Wire(s); c.MarkReady();
        c.Enqueue(new LaunchRequest(t.Root, [t.File("locked.pdf")]));
        await WaitFor(() => s.Main.Tabs.Count == 1 && s.Main.Tabs[0].Viewer!.NeedsPassword, "password prompt");
        Check.True(s.Main.Tabs[0].Viewer!.State == ViewerState.NeedsPassword);
        s.Main.Tabs[0].Viewer!.SubmitPasswordCommand.Execute("s3cret-launch-pw");
        await WaitFor(() => s.Main.Tabs[0].Viewer!.IsReady, "unlocked");
        Check.True(s.Log.Errors.All(e => !e.Contains("s3cret")) && (s.Main.Notification ?? "").Length == 0);
    }

    [Test] public async Task L13_a_file_that_is_already_open_is_not_opened_twice_whether_it_comes_again_or_later()
    {
        using var t = new TempFolder();
        var s = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        await s.Started;
        var a = t.File("a.pdf"); var b = t.File("b.pdf");
        var c = Wire(s); c.MarkReady();
        c.Enqueue(new LaunchRequest(t.Root, [a, a, b]));
        await WaitFor(() => c.Pending == 0 && s.Main.Tabs.Count == 2, "two tabs");
        c.Enqueue(new LaunchRequest(t.Root, [a]));
        await WaitFor(() => c.Pending == 0, "second request");
        Check.Equal(2, s.Main.Tabs.Count);
        Check.True(ReferenceEquals(s.Main.SelectedTab, s.Main.Tabs.Single(x => x.FileName == "a.pdf")));   // the existing duplicate-tab policy: select the tab that is already there
    }

    [Test] public async Task L14_the_real_fixture_pdfs_open_from_a_launch_request_with_the_real_inspector()
    {
        using var t = new TempFolder();
        var s = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        await s.Started;
        var c = Wire(s); c.MarkReady();
        c.Enqueue(new LaunchRequest(t.Root, [Path.Combine(Fixtures(), "one-page.pdf"), Path.Combine(Fixtures(), "multi-page.pdf")]));
        await WaitFor(() => s.Main.Tabs.Count == 2 && c.Pending == 0, "fixtures open");
        Check.True(s.Main.Tabs.All(x => x.Info.SizeBytes > 0));
    }

    // ------------------------------------------------------------------ startup queue

    [Test] public async Task L15_requests_that_arrive_before_the_application_is_ready_wait_and_open_in_order_afterwards()
    {
        var r = new Recorder();
        var own = new LaunchRequest("/", ["/own1.pdf"]);
        r.Coordinator.Enqueue(own);                                              // this process's own command line
        var reply = r.Coordinator.Receive(new LaunchRequest("/", ["/fwd1.pdf", "/fwd2.pdf"]));   // a forwarded launch during startup
        Check.True(reply.Accepted);
        Check.Equal(0, r.OpenedSnapshot().Length); Check.Equal(2, r.Coordinator.Pending); Check.True(!r.Coordinator.IsReady);
        r.Coordinator.MarkReady();
        await WaitFor(() => r.Coordinator.Pending == 0, "drained");
        Check.Equal("/own1.pdf|/fwd1.pdf|/fwd2.pdf", string.Join("|", r.OpenedSnapshot()));
    }

    [Test] public async Task L16_an_open_that_is_still_running_does_not_block_receiving_and_requests_stay_in_order()
    {
        var r = new Recorder();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        r.OpenBehaviour = paths => paths[0] == "/slow.pdf" ? gate.Task : Task.CompletedTask;
        r.Coordinator.MarkReady();
        r.Coordinator.Enqueue(new LaunchRequest("/", ["/slow.pdf"]));
        var started = DateTime.UtcNow;
        Check.True(r.Coordinator.Receive(new LaunchRequest("/", ["/next.pdf"])).Accepted);
        Check.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(1));
        Check.Equal("/slow.pdf", string.Join("|", r.OpenedSnapshot()));           // second request waits for the first
        gate.SetResult();
        await WaitFor(() => r.Coordinator.Pending == 0, "drained");
        Check.Equal("/slow.pdf|/next.pdf", string.Join("|", r.OpenedSnapshot()));
    }

    [Test] public async Task L17_a_failing_open_is_reported_in_general_words_and_later_requests_still_run()
    {
        var r = new Recorder();
        r.OpenBehaviour = paths => paths[0] == "/boom.pdf" ? throw new InvalidOperationException("secret detail C:\\Users\\x") : Task.CompletedTask;
        r.Coordinator.MarkReady();
        r.Coordinator.Enqueue(new LaunchRequest("/", ["/boom.pdf"]));
        r.Coordinator.Enqueue(new LaunchRequest("/", ["/after.pdf"]));
        await WaitFor(() => r.Coordinator.Pending == 0, "drained");
        Check.Equal("/boom.pdf|/after.pdf", string.Join("|", r.OpenedSnapshot()));
        Check.Equal(1, r.Problems.Count); Check.True(!r.Problems[0].Contains("secret") && !r.Problems[0].Contains("C:\\"));
    }

    [Test] public async Task L18_after_close_requests_are_refused_and_queued_ones_are_dropped_without_opening()
    {
        var r = new Recorder();
        r.Coordinator.Enqueue(new LaunchRequest("/", ["/queued.pdf"]));
        r.Coordinator.Close();
        var reply = r.Coordinator.Receive(new LaunchRequest("/", ["/late.pdf"]));
        Check.True(!reply.Accepted && reply.Message!.Contains("closing"));
        r.Coordinator.MarkReady(); await Task.Delay(50);
        Check.Equal(0, r.OpenedSnapshot().Length);
        r.Coordinator.Activate(); Check.Equal(0, r.Activations);
    }

    // ------------------------------------------------------------------ the pipe: real server, real client

    [Test] public async Task L19_a_second_launch_forwards_its_files_and_the_running_instance_opens_and_activates()
    {
        var pipe = NewPipe(); var r = new Recorder();
        r.Coordinator.MarkReady();
        using var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        int pid = 0;
        var result = await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/work", ["/a b.pdf", "/日本語.pdf", "rel.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), p => pid = p);
        Check.True(result.Succeeded, result.Message);
        Check.Equal(Environment.ProcessId, pid);                                  // the sender learns whom to allow to take the foreground
        await WaitFor(() => r.Coordinator.Pending == 0 && r.OpenedSnapshot().Length == 3, "opened");
        Check.Equal("/a b.pdf|/日本語.pdf|" + Path.GetFullPath("rel.pdf", "/work"), string.Join("|", r.OpenedSnapshot()));   // relative path resolved against the SENDER's folder
        await WaitFor(() => r.Activations == 1, "activated after the sender finished");
    }

    [Test] public async Task L20_forwarding_many_launches_in_a_row_and_at_once_loses_nothing()
    {
        var pipe = NewPipe(); var r = new Recorder();
        r.Coordinator.MarkReady();
        using var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        var sends = Enumerable.Range(0, 12).Select(i => InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", [$"/f{i}.pdf"]), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10))).ToArray();
        var results = await Task.WhenAll(sends);
        Check.True(results.All(x => x.Succeeded));
        await WaitFor(() => r.OpenedSnapshot().Length == 12, "all opened");
        Check.Equal(12, r.OpenedSnapshot().Distinct().Count());
        await WaitFor(() => r.Activations == 12, "each launch activated");
    }

    [Test] public async Task L21_a_launch_that_starts_before_the_running_instance_has_its_pipe_waits_and_is_not_lost()
    {
        var pipe = NewPipe(); var r = new Recorder(); r.Coordinator.MarkReady();
        var sending = InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/early.pdf"]), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5));
        await Task.Delay(400);                                                    // the pipe does not exist yet: the first instance is still starting
        Check.True(!sending.IsCompleted);
        using var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        Check.True((await sending).Succeeded);
        await WaitFor(() => r.OpenedSnapshot().Length == 1, "opened");
    }

    [Test] public async Task L22_a_file_forwarded_while_the_first_instance_is_still_starting_is_queued_then_opened()
    {
        var pipe = NewPipe(); var r = new Recorder();                             // coordinator NOT ready: window and services still starting
        using var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        var result = await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/during-startup.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        Check.True(result.Succeeded && result.Message.Contains("Sent"));          // confirmed as received, not as opened
        Check.Equal(0, r.OpenedSnapshot().Length); Check.Equal(1, r.Coordinator.Pending);
        r.Coordinator.MarkReady();
        await WaitFor(() => r.OpenedSnapshot().Length == 1, "opened once ready");
    }

    [Test] public async Task L23_when_no_instance_answers_the_launcher_reports_failure_clearly_and_does_not_pretend()
    {
        var started = DateTime.UtcNow;
        var result = await InstanceClient.ForwardAsync(NewPipe(), new LaunchRequest("/", ["/x.pdf"]), TimeSpan.FromMilliseconds(600), TimeSpan.FromSeconds(1));
        Check.True(!result.Succeeded && result.Status == ForwardStatus.Unreachable && result.Message.Contains("already running"));
        Check.True(DateTime.UtcNow - started < TimeSpan.FromSeconds(5));
    }

    [Test] public async Task L24_a_running_instance_that_is_closing_refuses_and_the_launcher_says_so()
    {
        var pipe = NewPipe(); var r = new Recorder(); r.Coordinator.MarkReady();
        using var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        r.Coordinator.Close();
        var result = await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/x.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
        Check.True(result.Status == ForwardStatus.Refused && result.Message.Contains("closing"));
        await Task.Delay(100);
        Check.Equal(0, r.OpenedSnapshot().Length); Check.Equal(0, r.Activations);
    }

    [Test] public async Task L25_the_server_going_away_ends_forwarding_with_an_error_and_is_disposed_cleanly()
    {
        var pipe = NewPipe(); var r = new Recorder(); r.Coordinator.MarkReady();
        var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        Check.True((await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/one.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5))).Succeeded);
        server.Dispose(); server.Dispose();                                        // idempotent
        var after = await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/two.pdf"]), TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(1));
        Check.True(!after.Succeeded);
        Check.Equal(1, r.OpenedSnapshot().Length);
        using var again = new InstanceServer(pipe, r.Coordinator); again.Start();   // the pipe name is free again: nothing leaked
        Check.True((await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/three.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5))).Succeeded);
    }

    [Test] public async Task L26_a_peer_that_reads_the_request_and_vanishes_gives_no_answer_and_is_not_retried_or_called_success()
    {
        var pipe = NewPipe(); var connections = 0;
        using var cts = new CancellationTokenSource();
        var rogue = Task.Run(async () =>
        {
            while (!cts.IsCancellationRequested)
            {
                using var s = new NamedPipeServerStream(pipe, PipeDirection.InOut, 4, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try { await s.WaitForConnectionAsync(cts.Token); } catch (OperationCanceledException) { return; }
                Interlocked.Increment(ref connections);
                var buffer = new byte[4096];
                _ = await s.ReadAsync(buffer, cts.Token);
            }                                                                      // disposed without any reply
        });
        await Task.Delay(100);
        var result = await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/x.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(2));
        cts.Cancel(); try { await rogue; } catch (OperationCanceledException) { }
        Check.True(result.Status == ForwardStatus.NoAnswer && !result.Succeeded);
        Check.Equal(1, connections);                                               // sent once: a lost answer must never cause a duplicate delivery
    }

    [Test] public async Task L27_garbage_oversized_and_truncated_requests_are_ignored_and_the_server_keeps_working()
    {
        var pipe = NewPipe(); var r = new Recorder(); r.Coordinator.MarkReady();
        using var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        async Task Send(byte[] bytes)
        {
            using var c = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await c.ConnectAsync(2000);
            await c.WriteAsync(bytes); await c.FlushAsync();
            try { var buf = new byte[256]; using var t = new CancellationTokenSource(1500); _ = await c.ReadAsync(buf, t.Token); } catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
        }
        await Send([1, 2, 3]);                                                     // truncated header
        await Send(BitConverter.GetBytes(int.MaxValue));                           // absurd length
        await Send([.. BitConverter.GetBytes(5), .. "xxxxx"u8.ToArray()]);          // length ok, not JSON
        await Send([.. BitConverter.GetBytes(2), .. "{}"u8.ToArray()]);            // JSON without the required fields
        await Send([.. BitConverter.GetBytes(30), .. "{\"V\":99,\"Cwd\":\"/\",\"Args\":[\"/a\"]}"u8.ToArray()]);   // wrong protocol version
        Check.Equal(0, r.OpenedSnapshot().Length); Check.Equal(0, r.Activations);
        Check.True((await InstanceClient.ForwardAsync(pipe, new LaunchRequest("/", ["/ok.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5))).Succeeded);
        await WaitFor(() => r.OpenedSnapshot().Length == 1, "valid request still served");
    }

    [Test] public async Task L28_a_very_long_file_list_is_forwarded_complete_and_an_impossible_one_is_refused_before_sending()
    {
        var pipe = NewPipe(); var r = new Recorder(); r.Coordinator.MarkReady();
        using var server = new InstanceServer(pipe, r.Coordinator); server.Start();
        using var t = new TempFolder();
        var many = Enumerable.Range(0, 1500).Select(i => Path.Combine(t.Root, $"document number {i} with a long descriptive name.pdf")).ToArray();
        Check.True((await InstanceClient.ForwardAsync(pipe, new LaunchRequest(t.Root, many), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10))).Succeeded);
        await WaitFor(() => r.OpenedSnapshot().Length == 1500, "all 1500");
        Check.Equal(string.Join("|", many), string.Join("|", r.OpenedSnapshot()));
        var huge = new[] { new string('x', 5 * 1024 * 1024) };
        var refused = await InstanceClient.ForwardAsync(pipe, new LaunchRequest(t.Root, huge), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2));
        Check.True(refused.Status == ForwardStatus.Refused && refused.Message.Contains("too long"));
    }

    [Test] public async Task L29_forwarding_into_a_real_main_view_model_opens_separate_tabs_and_duplicates_follow_the_tab_policy()
    {
        using var t = new TempFolder();
        var s = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        await s.Started;
        var c = Wire(s); c.MarkReady();
        var pipe = NewPipe();
        using var server = new InstanceServer(pipe, c); server.Start();
        var a = t.File("Alpha Report.pdf"); var b = t.File("Beta, Final.pdf");
        Check.True((await InstanceClient.ForwardAsync(pipe, new LaunchRequest(t.Root, [a, b]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5))).Succeeded);
        await WaitFor(() => s.Main.Tabs.Count == 2 && c.Pending == 0, "two tabs");
        Check.True((await InstanceClient.ForwardAsync(pipe, new LaunchRequest(t.Root, ["Alpha Report.pdf"]), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5))).Succeeded);   // relative, already open
        await WaitFor(() => c.Pending == 0, "second request");
        Check.Equal(2, s.Main.Tabs.Count);
        Check.Equal("Alpha Report.pdf", s.Main.SelectedTab!.FileName);
    }

    [Test] public async Task L30_forwarded_files_open_after_the_saved_session_is_restored_and_existing_tabs_are_untouched()
    {
        using var t = new TempFolder();
        var s1 = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        await s1.Started;
        var old = t.File("old.pdf");
        await s1.Main.OpenPathsAsync([old]);
        s1.Main.EndSession(null);
        var s2 = new Session(Path.Combine(t.Root, "data"), null, new PrintingTests.FakePdf());
        var c = Wire(s2);
        c.Enqueue(new LaunchRequest(t.Root, [t.File("new.pdf")]));                  // own command line, queued before the window is ready
        await s2.Started; c.MarkReady();
        await WaitFor(() => c.Pending == 0 && s2.Main.Tabs.Count >= 1, "tabs");
        Check.True(s2.Main.Tabs.Any(x => x.FileName == "new.pdf"));
        Check.Equal("new.pdf", s2.Main.SelectedTab!.FileName);
        Check.True(s2.Main.Tabs.Count == 1 || s2.Main.Tabs.Any(x => x.FileName == "old.pdf"));   // restored when the user's setting restores sessions
    }

    // ------------------------------------------------------------------ guards

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    [Test] public void L31_the_launch_code_is_local_only_and_does_not_register_the_app_with_windows()
    {
        var files = Directory.GetFiles(Path.Combine(Root(), "src", "PocketPDF.Application", "Launch"), "*.cs")
            .Concat([Path.Combine(Root(), "src", "PocketPDF.App", "App.xaml.cs"), Path.Combine(Root(), "src", "PocketPDF.App", "Services", "ForegroundPermission.cs")]);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (var banned in new[] { "System." + "Net.", "Http" + "Client", "Tcp" + "Listener", "Tcp" + "Client", "Sock" + "et", "Web" + "Request", "Microsoft.Win32." + "Registry", "Registry" + "Key", "Open" + "SubKey", "Set" + "Value(" })
                Check.True(!text.Contains(banned), $"{Path.GetFileName(file)} contains '{banned}'");
        }
        Check.True(File.ReadAllText(Path.Combine(Root(), "src", "PocketPDF.Application", "Launch", "InstanceServer.cs")).Contains("CurrentUserOnly"));
        Check.True(File.ReadAllText(Path.Combine(Root(), "src", "PocketPDF.Application", "Launch", "InstanceClient.cs")).Contains("CurrentUserOnly"));
        Check.True(!InstanceNames.Pipe(@"C:\Users\Someone\Documents").Contains("Someone"));    // the pipe name reveals no path
    }

    [Test] public void L32_the_mutex_name_is_unchanged_so_old_and_new_builds_still_exclude_each_other()
    {
        var folder = @"C:\Some\Data Folder";
        var expected = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(folder.ToUpperInvariant())))[..24];
        Check.Equal($@"Local\PocketPDF-{expected}", InstanceNames.Mutex(folder));
        Check.True(InstanceNames.Mutex(folder) != InstanceNames.Mutex(@"C:\Other"));
    }
}
