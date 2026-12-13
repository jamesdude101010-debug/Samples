using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace PocketPDF.Tests;

[AttributeUsage(AttributeTargets.Method)]
public sealed class TestAttribute : Attribute;

public static class Check
{
    public static void True(bool condition, [CallerArgumentExpression(nameof(condition))] string? text = null)
    {
        if (!condition) throw new Exception($"Expected true: {text}");
    }

    public static void Equal<T>(T expected, T actual, [CallerArgumentExpression(nameof(actual))] string? text = null)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"{text}: expected <{expected}> but was <{actual}>");
    }
}

/// <summary>Minimal runner so tests need no downloaded packages. There is no way to skip a test.</summary>
public static class Runner
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(30);

    public static async Task<int> Main(string[] args)
    {
        // The same results on every machine, whatever its regional settings.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var filter = args.FirstOrDefault();
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        // Every attributed method is discovered, including ones that are wrongly declared, so none is ignored silently.
        var tests = Assembly.GetExecutingAssembly().GetTypes()
            .SelectMany(t => t.GetMethods(all))
            .Where(m => m.GetCustomAttribute<TestAttribute>() is not null)
            .Select(m => (Method: m, Name: $"{m.DeclaringType!.Name}.{m.Name}"))
            .Where(t => filter is null || t.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.Name, StringComparer.Ordinal).ToList();
        var failed = 0;
        var total = Stopwatch.StartNew();
        foreach (var (method, name) in tests)
        {
            object? instance = null;
            string? failure = null;
            var watch = Stopwatch.StartNew();
            try
            {
                Validate(method);
                if (!method.IsStatic) instance = Activator.CreateInstance(method.DeclaringType!);
                if (method.Invoke(instance, null) is Task task) await task.WaitAsync(TestTimeout);
            }
            catch (Exception ex) { failure = (ex is TargetInvocationException { InnerException: { } inner } ? inner : ex).ToString(); }
            try { (instance as IDisposable)?.Dispose(); }
            catch (Exception ex) { failure ??= "Cleanup failed: " + ex; }

            Console.WriteLine($"{(failure is null ? "PASS" : "FAIL")}  {name}  ({watch.ElapsedMilliseconds} ms)");
            if (failure is null) continue;
            failed++;
            Console.WriteLine("      " + failure.ReplaceLineEndings("\n      "));
        }
        Console.WriteLine($"\nSUMMARY total={tests.Count} passed={tests.Count - failed} failed={failed} skipped=0 duration={total.Elapsed.TotalSeconds:0.0}s");
        if (tests.Count == 0) Console.WriteLine("No tests matched; that is a failure.");
        Console.WriteLine($"{tests.Count} tests, {tests.Count - failed} passed, {failed} failed");
        return failed == 0 && tests.Count > 0 ? 0 : 1;
    }

    private static void Validate(MethodInfo method)
    {
        if (!method.IsPublic) throw new InvalidOperationException("Tests must be public.");
        if (method.GetParameters().Length != 0) throw new InvalidOperationException("Tests cannot take parameters.");
        // Other return types, such as ValueTask, would not be awaited.
        if (method.ReturnType != typeof(void) && method.ReturnType != typeof(Task))
            throw new InvalidOperationException("Tests must return void or Task.");
        // An async void test would return before its assertions ran and look like a pass.
        if (method.ReturnType == typeof(void) && method.GetCustomAttribute<AsyncStateMachineAttribute>() is not null)
            throw new InvalidOperationException("async void tests are not allowed; return Task.");
    }
}
