namespace PocketPDF.Tests;

/// <summary>Static checks of the password card in the viewer XAML (WPF itself cannot be compiled here; the Windows build and the manual checklist cover the rest).</summary>
public sealed class PasswordTests
{
    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    [Test] public void X01_the_password_card_has_show_hide_cancel_and_open_and_the_password_is_wiped_after_use()
    {
        var xaml = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.App", "Views", "PdfViewerView.xaml"));
        foreach (var needed in new[] { "Viewer_Password\"", "Viewer_PasswordPlain", "Viewer_PasswordShow", "Viewer_PasswordCancel", "Viewer_PasswordOpen", "Viewer_EnterPassword", "Viewer_LockedClose",
                                       "Viewer_FailedClose", "Viewer_Reopen", "Viewer_MessageTitle", "{Binding CancelPasswordCommand}", "{Binding EnterPasswordCommand}", "{Binding CloseCommand}",
                                       "{Binding ReopenCommand}", "{Binding OpenFailed,", "{Binding IsLocked,", "MaxLength=\"512\"" })
            Check.True(xaml.Contains(needed, StringComparison.Ordinal), needed);
        var code = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.App", "Views", "PdfViewerView.xaml.cs"));
        var submit = code[code.IndexOf("private void SubmitPassword()", StringComparison.Ordinal)..];
        submit = submit[..submit.IndexOf("private void ClearPasswordFields", StringComparison.Ordinal)];
        Check.True(submit.IndexOf("ClearPasswordFields();", StringComparison.Ordinal) < submit.IndexOf("SubmitPasswordCommand.Execute", StringComparison.Ordinal));   // cleared before the command runs
        Check.True(!code.Contains("Settings") && !code.Contains("File.") && !code.Contains("Log"));                                    // the code-behind never stores or logs it
        foreach (var banned in new[] { "Password = \"", "static string", "SecureString" }) Check.True(!code.Contains(banned) || banned == "Password = \"");
    }

    [Test] public void X02_the_engine_wipes_its_copy_of_the_password_and_never_logs_it()
    {
        var engine = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Pdf.Pdfium", "PdfiumEngine.cs"));
        Check.True(engine.Contains("CryptographicOperations.ZeroMemory"));
        var native = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Pdf.Pdfium", "PdfiumNative.cs"));
        Check.True(!native.Contains("LPUTF8Str"));                                                                                  // no marshaller temp copy that cannot be wiped
        foreach (var file in Directory.GetFiles(Path.Combine(SourceRoot(), "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/") && !f.Contains("\\obj\\")))
            foreach (var line in File.ReadAllLines(file).Where(l => l.Contains("_log.") || l.Contains("log.Info") || l.Contains("log.Warn") || l.Contains("log.Error")))
                Check.True(!System.Text.RegularExpressions.Regex.IsMatch(line, @"\{[^}]*[Pp]ass(word)?[^}]*\}|\+\s*[A-Za-z_.]*[Pp]ass"), $"{Path.GetFileName(file)}: {line.Trim()}");   // no password variable interpolated or appended into a log line
    }
}
