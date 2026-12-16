using SwiftFetch.Engine.Http;

namespace SwiftFetch.App.Core.Categories;

public sealed record Category(string Name, IReadOnlyList<string> Extensions, bool IsBuiltIn = true)
{
    public const string GeneralName = "General";
    public bool IsGeneral => Name == GeneralName;
}

/// <summary>
/// Category list as seen in the reference (tree: Compressed, Documents, Music, Programs, Video; plus the implicit
/// "General" category for "file types that are not listed in any other category", whose default folder is "Downloads\").
/// Observed: a .exe finished into "Downloads\Programs\". The per-category extension lists below are OUR defaults (IDM's are UNVERIFIED).
/// </summary>
public sealed class CategoryService
{
    public static readonly Category General = new(Category.GeneralName, Array.Empty<string>());

    private readonly List<Category> _categories;

    public CategoryService(IEnumerable<Category>? categories = null)
    {
        _categories = categories?.ToList() ?? DefaultCategories().ToList();
    }

    public IReadOnlyList<Category> Categories => _categories;

    public static IEnumerable<Category> DefaultCategories()
    {
        yield return new("Compressed", Split("7z ace arj bz2 gz gzip lzh rar sea sit sitx tar tgz xz z zip zst"));
        yield return new("Documents", Split("csv doc docx epub mobi odt pdf pps ppt pptx rtf txt xls xlsx"));
        yield return new("Music", Split("aac aif flac m4a mid mp3 mpa ogg opus ra wav wma"));
        yield return new("Programs", Split("apk appx bat bin deb dmg exe iso img msi msix msu pkg rpm"));
        yield return new("Video", Split("3gp asf avi flv m4v mkv mov mp4 mpe mpeg mpg ogv qt rm rmvb webm wmv"));
    }

    private static string[] Split(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    public Category Classify(string fileName)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.');
        if (ext.Length == 0) return General;
        foreach (var c in _categories)
            if (c.Extensions.Contains(ext, StringComparer.OrdinalIgnoreCase)) return c;
        return General;
    }

    /// <summary>Downloads\ for General, Downloads\Programs\ etc. for the rest.</summary>
    public string DefaultDirectory(Category c, string baseDirectory) =>
        c.IsGeneral ? baseDirectory : Path.Combine(baseDirectory, FileNames.Sanitize(c.Name));
}
