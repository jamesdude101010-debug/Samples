using System.Diagnostics;
namespace S2Spike;

internal static class Report
{
    public static int Passed, Failed, Skipped;
    private static readonly List<string> Lines = [];
    public static void Line(string text) { Console.WriteLine(text); Lines.Add(text); }
    public static void Section(string title) => Line($"\n== {title}");
    public static void Check(string name, bool ok, string detail = "")
    {
        if (ok) Passed++; else Failed++;
        Line($"{(ok ? "PASS" : "FAIL")}  {name}{(detail.Length > 0 ? " | " + detail : "")}");
    }
    public static void Try(string name, Func<(bool, string)> test)
    {
        try { var (ok, detail) = test(); Check(name, ok, detail); }
        catch (Exception e) { Check(name, false, $"{e.GetType().Name}: {e.Message}"); }
    }
    public static void Skip(string name, string why) { Skipped++; Line($"SKIP  {name} | {why}"); }
    public static void Info(string text) => Line("      " + text);

    /// <summary>Runs once to warm up, then reports the median and range of the following runs.</summary>
    public static double Time(string name, Action action, int runs = 7)
    {
        action();
        var times = new double[runs];
        for (var i = 0; i < runs; i++) { var w = Stopwatch.StartNew(); action(); times[i] = w.Elapsed.TotalMilliseconds; }
        Array.Sort(times);
        Line($"TIME  {name} | median {times[runs / 2]:0.00} ms (min {times[0]:0.00}, max {times[^1]:0.00}, n={runs})");
        return times[runs / 2];
    }
    public static void Save(string path) => File.WriteAllLines(path, Lines);
}
