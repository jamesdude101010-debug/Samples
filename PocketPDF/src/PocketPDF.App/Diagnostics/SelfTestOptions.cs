using System.IO;

namespace PocketPDF.Desktop.Diagnostics;

/// <summary>--self-test &lt;output folder&gt; [--fixtures &lt;folder&gt;] [--verify-persistence]. Run "first", then run again with the verify switch.</summary>
public sealed class SelfTestOptions
{
    private SelfTestOptions(string output, bool verify)
    {
        OutputFolder = Path.GetFullPath(output);
        VerifyPersistence = verify;
    }

    public string OutputFolder { get; }
    public bool VerifyPersistence { get; }
    /// <summary>Folder with the real test PDFs, if supplied.</summary>
    public string? FixtureFolder { get; private init; }
    public string DataFolder => Path.Combine(OutputFolder, "data");
    public string Phase => VerifyPersistence ? "verify" : "first";
    public List<string> UnhandledErrors { get; } = [];

    public static SelfTestOptions? Parse(string[] args)
    {
        var index = Array.IndexOf(args, "--self-test");
        if (index < 0) return null;
        if (index + 1 >= args.Length) throw new ArgumentException("--self-test needs an output folder.");
        var fixtures = Array.IndexOf(args, "--fixtures");
        var options = new SelfTestOptions(args[index + 1], args.Contains("--verify-persistence"))
        {
            FixtureFolder = fixtures >= 0 && fixtures + 1 < args.Length ? Path.GetFullPath(args[fixtures + 1]) : null,
        };
        Directory.CreateDirectory(options.OutputFolder);
        return options;
    }

    public void WriteCrash(Exception exception) =>
        File.WriteAllText(Path.Combine(OutputFolder, $"results-{Phase}.txt"), $"FAIL  startup or self-test crashed\n{exception}\n");
}
