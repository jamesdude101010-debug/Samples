using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Xml.Linq;

namespace SwiftFetch.Engine.Tests;

/// <summary>
/// Minimal xUnit-shaped harness. xunit cannot be restored in the offline build sandbox; the attribute and
/// assertion names match xunit so migrating is a matter of swapping the using directives.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactAttribute : Attribute
{
    public bool Slow { get; set; }
    public int TimeoutSeconds { get; set; } = 90;
    public string? Skip { get; set; }
}

public sealed class AssertionException : Exception { public AssertionException(string m) : base(m) { } }

public static class Assert
{
    public static void True(bool condition, string? message = null)
    { if (!condition) throw new AssertionException(message ?? "Expected true"); }
    public static void False(bool condition, string? message = null)
    { if (condition) throw new AssertionException(message ?? "Expected false"); }
    public static void Equal<T>(T expected, T actual, string? message = null)
    {
        if (expected is System.Collections.IEnumerable e && actual is System.Collections.IEnumerable a && expected is not string)
        {
            var el = e.Cast<object?>().ToList(); var al = a.Cast<object?>().ToList();
            if (!el.SequenceEqual(al))
                throw new AssertionException($"{message ?? "Sequences differ"}:\n  expected [{string.Join(" | ", el)}]\n  actual   [{string.Join(" | ", al)}]");
            return;
        }
        if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new AssertionException($"{message ?? "Not equal"}: expected <{expected}> but was <{actual}>");
    }
    public static void NotNull(object? o, string? message = null)
    { if (o is null) throw new AssertionException(message ?? "Expected non-null"); }
    public static void Null(object? o, string? message = null)
    { if (o is not null) throw new AssertionException(message ?? "Expected null"); }
    public static void InRange(double value, double low, double high, string what = "value")
    { if (value < low || value > high) throw new AssertionException($"{what} {value:N2} not in [{low:N2}, {high:N2}]"); }
    public static void Contains(string needle, string? haystack, string? message = null)
    { if (haystack == null || !haystack.Contains(needle, StringComparison.OrdinalIgnoreCase)) throw new AssertionException($"{message ?? "Missing text"}: '{needle}' not in '{haystack}'"); }

    public static T Throws<T>(Action a) where T : Exception
    {
        try { a(); } catch (T ex) { return ex; } catch (Exception ex) { throw new AssertionException($"Expected {typeof(T).Name} but got {ex.GetType().Name}: {ex.Message}"); }
        throw new AssertionException($"Expected {typeof(T).Name} but nothing was thrown");
    }

    public static async Task<T> ThrowsAsync<T>(Func<Task> a) where T : Exception
    {
        try { await a(); } catch (T ex) { return ex; } catch (Exception ex) { throw new AssertionException($"Expected {typeof(T).Name} but got {ex.GetType().Name}: {ex.Message}"); }
        throw new AssertionException($"Expected {typeof(T).Name} but nothing was thrown");
    }
}

public static class Program
{
    private sealed record Outcome(string Class, string Name, string Status, double Seconds, string? Detail);

    public static async Task<int> Main(string[] args)
    {
        string? filter = null; bool slow = false; string results = "TestResults";
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--filter" && i + 1 < args.Length) filter = args[++i];
            else if (args[i] == "--include-slow") slow = true;
            else if (args[i] == "--results" && i + 1 < args.Length) results = args[++i];
        }

        var tests = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Select(m => (Type: t, Method: m, Fact: m.GetCustomAttribute<FactAttribute>()))
                .Where(x => x.Fact != null))
            .OrderBy(x => x.Type.Name).ThenBy(x => x.Method.Name)
            .Where(x => filter == null || $"{x.Type.Name}.{x.Method.Name}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var outcomes = new List<Outcome>();
        var total = Stopwatch.StartNew();
        Console.WriteLine($"SwiftFetch tests — {tests.Count} selected{(slow ? " (including slow)" : "")}, SQLite {Storage.Sqlite.SqliteDb.LibraryVersion}, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
        foreach (var (type, method, fact) in tests)
        {
            string name = $"{type.Name}.{method.Name}";
            if (fact!.Skip != null || (fact.Slow && !slow))
            {
                outcomes.Add(new Outcome(type.Name, method.Name, "SKIP", 0, fact.Skip ?? "slow (use --include-slow)"));
                Console.WriteLine($"  SKIP  {name}");
                continue;
            }
            var sw = Stopwatch.StartNew();
            object? instance = null;
            string status = "PASS"; string? detail = null;
            try
            {
                instance = Activator.CreateInstance(type)!;
                var invoke = method.Invoke(instance, null);
                var task = invoke as Task ?? Task.CompletedTask;
                var winner = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(fact.TimeoutSeconds)));
                if (winner != task) { status = "FAIL"; detail = $"Timed out after {fact.TimeoutSeconds}s"; }
                else await task;
            }
            catch (TargetInvocationException tie) { status = "FAIL"; detail = tie.InnerException?.ToString(); }
            catch (Exception ex) { status = "FAIL"; detail = ex.ToString(); }
            finally
            {
                try { if (instance is IAsyncDisposable ad) await ad.DisposeAsync(); else (instance as IDisposable)?.Dispose(); } catch { }
            }
            sw.Stop();
            outcomes.Add(new Outcome(type.Name, method.Name, status, sw.Elapsed.TotalSeconds, detail));
            Console.WriteLine($"  {status}  {name}  ({sw.Elapsed.TotalSeconds:F1}s)");
            if (status == "FAIL") Console.WriteLine("        " + (detail ?? "").Replace("\n", "\n        "));
        }

        int pass = outcomes.Count(o => o.Status == "PASS"), fail = outcomes.Count(o => o.Status == "FAIL"), skip = outcomes.Count(o => o.Status == "SKIP");
        Console.WriteLine($"\nPassed {pass}, failed {fail}, skipped {skip}, total {outcomes.Count} in {total.Elapsed.TotalSeconds:F1}s");

        Directory.CreateDirectory(results);
        var xml = new XElement("testsuite",
            new XAttribute("name", "SwiftFetch.Engine.Tests"), new XAttribute("tests", outcomes.Count),
            new XAttribute("failures", fail), new XAttribute("skipped", skip), new XAttribute("time", total.Elapsed.TotalSeconds.ToString("F2")),
            outcomes.Select(o => new XElement("testcase", new XAttribute("classname", o.Class), new XAttribute("name", o.Name),
                new XAttribute("time", o.Seconds.ToString("F2")),
                o.Status == "FAIL" ? new XElement("failure", o.Detail) : o.Status == "SKIP" ? new XElement("skipped", o.Detail) : null)));
        xml.Save(Path.Combine(results, "results.xml"));
        var txt = new StringBuilder();
        foreach (var o in outcomes) txt.AppendLine($"{o.Status,-5} {o.Class}.{o.Name} ({o.Seconds:F1}s){(o.Status == "FAIL" ? "\n      " + o.Detail?.Replace("\n", "\n      ") : "")}");
        txt.AppendLine($"\nPassed {pass}, failed {fail}, skipped {skip}");
        File.WriteAllText(Path.Combine(results, "results.txt"), txt.ToString());
        return fail == 0 ? 0 : 1;
    }
}
