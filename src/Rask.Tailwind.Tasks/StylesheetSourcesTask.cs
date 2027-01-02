using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Task = Microsoft.Build.Utilities.Task;

namespace Rask.Tailwind.Tasks;

/// <summary>
///     The files outside the project that an app's stylesheet is made of: those it imports, and those in the folders it names with <c>@source "../Shop.Components"</c>.
/// </summary>
/// <remarks>
///     Tailwind reads those lines out of the CSS and nothing told MSBuild, so a class written in a library beside the app was in no stylesheet until something
///     in the app itself changed. What stands in the project its own globs have.
/// </remarks>
public sealed class StylesheetSourcesTask : Task
{
    // What classes are written in. Tailwind looks into any text; a folder's pictures and data would only make the build compare more files.
    private static readonly HashSet<string> Written = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".razor", ".cshtml", ".html", ".js", ".mjs", ".jsx", ".ts", ".tsx", ".txt",
    };

    // What a build or a package manager put there, and a repository's own.
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase) { "bin", "obj", "node_modules", ".git" };

    private static readonly Regex Source = new(@"@source\s+[""'](?<path>[^""']+)[""']|\bsource\(\s*[""'](?<path>[^""']+)[""']\s*\)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

    /// <summary>The app's stylesheet.</summary>
    [Required]
    public string Stylesheet { get; set; } = "";

    /// <summary>The project's folder, whose files its own globs have.</summary>
    [Required]
    public string ProjectDirectory { get; set; } = "";

    /// <summary>The files, each once.</summary>
    [Output]
    public ITaskItem[] Sources { get; set; } = [];

    /// <inheritdoc />
    public override bool Execute()
    {
        Sources = [.. Of(Path.GetFullPath(Stylesheet), Path.GetFullPath(ProjectDirectory)).Select(static file => new TaskItem(file))];
        return true;
    }

    internal static IReadOnlyCollection<string> Of(string stylesheet, string project)
    {
        var imported = ImportedStylesheetsTask.ImportedBy(stylesheet);
        var found = new SortedSet<string>(imported.Where(File.Exists), StringComparer.Ordinal);
        foreach (var sheet in imported.Append(stylesheet).Where(File.Exists))
        {
            foreach (Match source in Source.Matches(ImportedStylesheetsTask.WithoutComments(File.ReadAllText(sheet))))
            {
                found.UnionWith(Files(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sheet)!, FixedPart(source.Groups["path"].Value)))));
            }
        }

        var own = project.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        found.RemoveWhere(file => file.StartsWith(own, StringComparison.Ordinal));
        return found;
    }

    // `../Shop.Components/**/*.{cs,razor}`: the folder before the first wildcard. Files the pattern leaves out cost a comparison, and are never missed.
    private static string FixedPart(string pattern)
    {
        var wild = pattern.IndexOfAny(['*', '?', '{', '[']);
        return wild < 0 ? pattern : pattern.Substring(0, pattern.LastIndexOf('/', wild) + 1);
    }

    private static IEnumerable<string> Files(string path)
    {
        if (File.Exists(path))
        {
            return [path];
        }

        // By hand, folder by folder: a search of everything would walk node_modules to leave it out.
        return Directory.Exists(path) && !Skipped.Contains(Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)))
            ? Directory.EnumerateFiles(path).Where(static file => Written.Contains(Path.GetExtension(file))).Concat(Directory.EnumerateDirectories(path).SelectMany(Files))
            : [];
    }
}
