using System.IO;
using System.Text.Json;
using PocketPDF.Core.Documents;

namespace PocketPDF.Application.Diagnostics;

/// <summary>
/// The expected outcome of every file in tests/fixtures/pdf, read from manifest.json next to them. Used by the in-app self-test and,
/// directly by the unit tests, so both check the same list. Lives in the Application project (production code both can reference); no UI types.
/// manifest.json is found next to the fixtures: the self-test is given that folder with --fixtures (build\ci-smoke.ps1 passes tests\fixtures\pdf).
/// It is a test input, not part of the application output.
/// </summary>
public sealed class FixtureManifest
{
    public sealed record Entry(string Name, string Expect, string Kind, string Note)
    {
        public bool ShouldOpen => Expect == "Ok";
    }

    public IReadOnlyList<Entry> Entries { get; }
    private FixtureManifest(IReadOnlyList<Entry> entries) => Entries = entries;

    public IEnumerable<string> ExpectedOpen => Entries.Where(e => e.ShouldOpen).Select(e => e.Name);
    public IEnumerable<string> ExpectedRejected => Entries.Where(e => !e.ShouldOpen).Select(e => e.Name);

    /// <summary>
    /// Loads and validates manifest.json in <paramref name="folder"/>. Never falls back to defaults: a missing file throws
    /// <see cref="FileNotFoundException"/>; anything malformed (bad JSON, a missing field, an unknown "expect" value, a duplicate name, no entries)
    /// throws <see cref="InvalidDataException"/> with the reason.
    /// </summary>
    public static FixtureManifest Load(string folder)
    {
        var path = Path.Combine(folder, "manifest.json");
        if (!File.Exists(path)) throw new FileNotFoundException($"manifest.json was not found in the fixture folder '{folder}'.", path);
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var list = new List<Entry>();
            foreach (var item in document.RootElement.GetProperty("fixtures").EnumerateArray())
            {
                var name = item.GetProperty("name").GetString();
                var expect = item.GetProperty("expect").GetString();
                var kind = item.GetProperty("kind").GetString();
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(kind)) throw new InvalidDataException("an entry has an empty name or kind.");
                if (!Enum.TryParse<FileCheckStatus>(expect, out var status) || !Enum.IsDefined(status)) throw new InvalidDataException($"'{name}' has the unknown expected result '{expect}'.");
                list.Add(new Entry(name, expect!, kind, item.TryGetProperty("note", out var note) ? note.GetString() ?? "" : ""));
            }
            if (list.Count == 0) throw new InvalidDataException("the manifest lists no fixtures.");
            if (list.Select(e => e.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != list.Count) throw new InvalidDataException("a file is listed twice.");
            return new FixtureManifest(list);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException("manifest.json is malformed: " + ex.Message, ex);
        }
    }

    /// <summary>
    /// Compares reality with the manifest and returns one sentence per problem, each naming the files involved. Empty means everything matches.
    /// Nothing is counted: names are compared, so a file that fails cannot hide behind a matching total.
    /// </summary>
    public List<string> Verify(IEnumerable<string> pdfsInFolder, IEnumerable<string> openedTabNames, string? notification)
    {
        var problems = new List<string>();
        var folder = new HashSet<string>(pdfsInFolder, StringComparer.OrdinalIgnoreCase);
        var opened = new HashSet<string>(openedTabNames, StringComparer.OrdinalIgnoreCase);
        var known = Entries.Select(e => e.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var unlisted = folder.Where(n => !known.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (unlisted.Count > 0) problems.Add($"In the folder but not in manifest.json: {string.Join(", ", unlisted)}");
        var missing = known.Where(n => !folder.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (missing.Count > 0) problems.Add($"In manifest.json but not in the folder: {string.Join(", ", missing)}");

        foreach (var e in Entries.Where(e => folder.Contains(e.Name)))
        {
            if (e.ShouldOpen && !opened.Contains(e.Name)) problems.Add($"{e.Name} ({e.Kind}) should open as an information tab but did not");
            if (!e.ShouldOpen && opened.Contains(e.Name)) problems.Add($"{e.Name} ({e.Kind}) should have been rejected but opened");
            if (!e.ShouldOpen && notification?.Contains(e.Name, StringComparison.OrdinalIgnoreCase) != true) problems.Add($"{e.Name} was not named in the notification");
        }
        var extra = opened.Where(n => !Entries.Any(e => e.ShouldOpen && string.Equals(e.Name, n, StringComparison.OrdinalIgnoreCase))).OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (extra.Count > 0) problems.Add($"Tabs that the manifest does not expect: {string.Join(", ", extra)}");
        return problems;
    }
}
