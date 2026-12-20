namespace PocketPDF.Presentation.ViewModels;

public sealed partial class MainViewModel
{
    /// <summary>Shows command-line arguments that could not be used (invalid path, unknown option, too many files) next to any messages about files that did not open. Must be called on the UI thread.</summary>
    public void ReportLaunchProblems(IReadOnlyList<string> problems)
    {
        if (problems.Count == 0) return;
        var shown = problems.Take(5).ToList();
        if (problems.Count > shown.Count) shown.Add($"…and {problems.Count - shown.Count} more.");
        var text = string.Join(Environment.NewLine, shown);
        Notification = Notification is null ? text : Notification + Environment.NewLine + text;
    }
}
