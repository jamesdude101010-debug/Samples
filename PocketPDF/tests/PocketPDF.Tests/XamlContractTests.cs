using System.Collections;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PocketPDF.Presentation.ViewModels;

namespace PocketPDF.Tests;

/// <summary>
/// Static checks of the WPF markup that run on any OS. They catch broken resource keys, binding paths and
/// handler names. They do NOT replace compiling and running the app on Windows.
/// </summary>
public sealed class XamlContractTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace D = "http://schemas.microsoft.com/expression/blend/2008";
    internal static readonly string Root = FindRoot();
    private static readonly string AppFolder = Path.Combine(Root, "src", "PocketPDF.App");

    private static string FindRoot()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (File.Exists(Path.Combine(folder.FullName, "PocketPDF.sln"))) return folder.FullName;
        throw new InvalidOperationException("PocketPDF.sln was not found above the test folder.");
    }

    private static bool IsSource(string path) =>
        !path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj");

    private static List<(string Name, XDocument Doc)> XamlFiles()
    {
        var files = Directory.GetFiles(AppFolder, "*.xaml", SearchOption.AllDirectories).Where(IsSource)
            .Select(f => (Path.GetRelativePath(AppFolder, f).Replace('\\', '/'), XDocument.Load(f, LoadOptions.SetLineInfo))).ToList();
        Check.True(files.Count >= 14, $"Expected the XAML files, found {files.Count}");
        return files;
    }

    private static void None(List<string> problems) => Check.True(problems.Count == 0, "\n  " + string.Join("\n  ", problems));

    [Test]
    public void Xaml_StaticAndDynamicResourceKeysExist()
    {
        var files = XamlFiles();
        var keys = files.SelectMany(f => f.Doc.Descendants()).Select(e => (string?)e.Attribute(X + "Key")).OfType<string>().ToHashSet();
        var problems = new List<string>();
        foreach (var (name, doc) in files)
            foreach (var attribute in doc.Descendants().Attributes())
                foreach (Match match in Regex.Matches(attribute.Value, @"\{(?:Static|Dynamic)Resource\s+([A-Za-z0-9_]+)\}"))
                    if (!keys.Contains(match.Groups[1].Value)) problems.Add($"{name}: missing resource {match.Groups[1].Value}");
        None(problems);
    }

    [Test]
    public void Xaml_ThemesDefineTheSameBrushes()
    {
        var themes = XamlFiles().Where(f => f.Name is "Themes/Light.xaml" or "Themes/Dark.xaml" or "Themes/HighContrast.xaml")
            .Select(f => string.Join(",", f.Doc.Root!.Elements().Select(e => (string)e.Attribute(X + "Key")!).Order())).ToList();
        Check.Equal(3, themes.Count);
        Check.Equal(1, themes.Distinct().Count());
    }

    [Test]
    public void Xaml_CodeBehindClassesAndEventHandlersExist()
    {
        string[] events = ["Click", "KeyUp", "KeyDown", "DragCompleted", "PreviewDragOver", "PreviewDragLeave", "PreviewDrop", "Drop", "Loaded", "StateChanged"];
        var problems = new List<string>();
        foreach (var (name, doc) in XamlFiles())
        {
            var className = (string?)doc.Root!.Attribute(X + "Class");
            if (className is null) continue;
            var codePath = Path.Combine(AppFolder, name + ".cs");
            if (!File.Exists(codePath)) { problems.Add($"{name}: no code-behind"); continue; }
            var code = File.ReadAllText(codePath);
            var (space, type) = (className[..className.LastIndexOf('.')], className[(className.LastIndexOf('.') + 1)..]);
            if (!code.Contains($"namespace {space};") || !Regex.IsMatch(code, $@"partial class {type}\b")) problems.Add($"{name}: x:Class {className} does not match code-behind");
            foreach (var attribute in doc.Descendants().Attributes().Where(a => events.Contains(a.Name.LocalName) && a.Name.NamespaceName == ""))
                if (!Regex.IsMatch(code, $@"void {attribute.Value}\(")) problems.Add($"{name}: missing handler {attribute.Value}");
        }
        None(problems);
    }

    [Test]
    public void Xaml_BindingPathsExistOnViewModels()
    {
        var problems = new List<string>();
        var checkedCount = 0;
        foreach (var (name, doc) in XamlFiles().Where(f => !f.Name.StartsWith("Themes/Light") && !f.Name.StartsWith("Themes/Dark")))
            Walk(name, doc.Root!, null, ref checkedCount, problems);
        Check.True(checkedCount > 80, $"Only {checkedCount} bindings were checked; the checker may be broken");
        None(problems);
    }

    private static Type? ViewModelType(string reference)
    {
        var match = Regex.Match(reference, @"(vm|vw|pr):([A-Za-z]+)");
        if (!match.Success) return null;
        var ns = match.Groups[1].Value switch { "vm" => "PocketPDF.Presentation.ViewModels", "pr" => "PocketPDF.Presentation.Printing", _ => "PocketPDF.Presentation.Viewer" };
        return typeof(MainViewModel).Assembly.GetType($"{ns}.{match.Groups[2].Value}")
            ?? throw new InvalidOperationException($"Unknown view model {match.Groups[2].Value}");
    }

    private static void Walk(string file, XElement element, Type? context, ref int checkedCount, List<string> problems)
    {
        if ((string?)element.Attribute(D + "DataContext") is { } design) context = ViewModelType(design);
        if (element.Name.LocalName is "DataTemplate") context = ViewModelType((string?)element.Attribute("DataType") ?? "") ?? null;

        // An element that sets DataContext resolves its own other bindings against the new object.
        if ((string?)element.Attribute("DataContext") is { } assigned && context is not null)
        {
            var path = BindingPath(assigned);
            if (path is not null) { Resolve(file, element, context, path, false, ref checkedCount, problems, out var next); context = next; }
        }

        // The template inside ItemsSource is typed by the collection's element type.
        Type? itemType = null;
        if ((string?)element.Attribute("ItemsSource") is { } source && BindingPath(source) is { } itemsPath && context is not null
            && Resolve(file, element, context, itemsPath, false, ref checkedCount, problems, out var collection) && collection is not null)
            itemType = collection.GetInterfaces().Append(collection)
                .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];

        foreach (var attribute in element.Attributes().Where(a => a.Name.LocalName is not ("DataContext" or "ItemsSource")))
        {
            var path = BindingPath(attribute.Value);
            if (path is null || context is null) continue;
            // Setter values in ItemContainerStyle are resolved against each item, handled below.
            if (element.Ancestors().Any(a => a.Name.LocalName.EndsWith(".ItemContainerStyle"))) continue;
            var twoWay = IsTwoWayByDefault(element, attribute.Name.LocalName) && !attribute.Value.Contains("Mode=OneWay");
            Resolve(file, element, context, path, twoWay, ref checkedCount, problems, out _);
        }

        foreach (var child in element.Elements())
        {
            var childContext = context;
            if (child.Name.LocalName.EndsWith(".ItemContainerStyle"))
            {
                var owner = (string?)element.Attribute("ItemsSource");
                if (owner is not null && context is not null && BindingPath(owner) is { } ownerPath)
                {
                    var ignored = 0;
                    Resolve(file, element, context, ownerPath, false, ref ignored, problems, out var list);
                    var item = list?.GetInterfaces().FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
                    if (item is not null)
                        foreach (var setter in child.Descendants().Where(e => e.Name.LocalName == "Setter"))
                            if (BindingPath((string?)setter.Attribute("Value") ?? "") is { } setterPath)
                                Resolve(file, setter, item, setterPath, false, ref checkedCount, problems, out _);
                }
            }
            if (child.Name.LocalName.EndsWith(".ItemTemplate")) childContext = itemType;
            Walk(file, child, childContext, ref checkedCount, problems);
        }
    }

    /// <summary>Returns the path of a simple {Binding}, or null for anything else (including RelativeSource bindings).</summary>
    private static string? BindingPath(string value)
    {
        if (!value.StartsWith("{Binding ") || value.Contains("RelativeSource") || value.Contains("ElementName")) return null;
        var first = value[9..].Split(',', '}')[0].Trim();
        if (first.StartsWith("Path=")) first = first[5..];
        return first.Contains('=') ? null : first;
    }

    private static bool IsTwoWayByDefault(XElement element, string property) =>
        property is "IsChecked" && element.Name.LocalName is "CheckBox" or "RadioButton" or "MenuItem"
        || property is "SelectedItem"
        || property is "Text" && element.Name.LocalName == "TextBox";

    private static bool Resolve(string file, XElement element, Type type, string path, bool needsSetter,
        ref int checkedCount, List<string> problems, out Type? result)
    {
        result = null;
        checkedCount++;
        PropertyInfo? property = null;
        var current = type;
        foreach (var segment in path.Split('.'))
        {
            property = current.GetProperty(segment, BindingFlags.Public | BindingFlags.Instance);
            if (property is null)
            {
                problems.Add($"{file}:{((System.Xml.IXmlLineInfo)element).LineNumber}: '{path}' not found on {type.Name} ({segment})");
                return false;
            }
            current = property.PropertyType;
        }
        if (needsSetter && property!.SetMethod is not { IsPublic: true })
            problems.Add($"{file}: two-way binding to read-only property {type.Name}.{path}");
        result = current;
        return true;
    }

    [Test]
    public void Source_HasNoNetworkingCodeAndNoPackages()
    {
        var problems = new List<string>();
        var sources = Directory.GetFiles(Path.Combine(Root, "src"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(Root, "tests"), "*.cs", SearchOption.AllDirectories)).Where(IsSource);
        // Patterns are assembled from parts so this file does not match itself.
        var banned = new Regex(string.Join("|", "System\\.Net\\b", "Http" + "Client", "Web" + "Request", "Web" + "Client", "Tcp" + "Client", "\\bSock" + "et\\b"));
        foreach (var file in sources.Where(f => !f.EndsWith("XamlContractTests.cs")))
            if (banned.IsMatch(File.ReadAllText(file))) problems.Add($"{Path.GetRelativePath(Root, file)} references networking APIs");
        foreach (var project in Directory.GetFiles(Root, "*.csproj", SearchOption.AllDirectories).Where(IsSource))
            if (XDocument.Load(project).Descendants("PackageReference").Any()) problems.Add($"{Path.GetFileName(project)} has a PackageReference");
        None(problems);
    }
}
