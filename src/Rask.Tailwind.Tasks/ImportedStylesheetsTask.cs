using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Build.Framework;
using Task = Microsoft.Build.Utilities.Task;

namespace Rask.Tailwind.Tasks;

/// <summary>
///     Which of a project's stylesheets the app's own one imports, by <c>@import "../Features/Print/print.css"</c> or through one it imports. Such a file is a part
///     of the global sheet, so no component of its name is expected beside it (RASK015).
/// </summary>
public sealed class ImportedStylesheetsTask : Task
{
    // A text first: what stands in quotes is no comment, as the middle of "../Shared/**/*.cs".
    private static readonly Regex Comment = new(@"(?<text>""[^""\n]*""|'[^'\n]*')|/\*.*?\*/", RegexOptions.Singleline | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

    private static readonly Regex Import = new(@"@import\s+(?:url\(\s*)?[""']?(?<path>[^""')\s;]+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));

    /// <summary>The app's stylesheet.</summary>
    [Required]
    public string Stylesheet { get; set; } = "";

    /// <summary>The files to tell apart, as the project names them.</summary>
    [Required]
    public ITaskItem[] Files { get; set; } = [];

    /// <summary>Those of <see cref="Files" /> the stylesheet imports, one with a class file of its name beside it left out: that one is a component's.</summary>
    [Output]
    public ITaskItem[] Imported { get; set; } = [];

    /// <inheritdoc />
    public override bool Execute()
    {
        var found = ImportedBy(Path.GetFullPath(Stylesheet));
        Imported = [.. Files.Where(file => file.GetMetadata("FullPath") is { Length: > 0 } path && found.Contains(path) && !File.Exists(Path.ChangeExtension(path, ".cs")))];
        return true;
    }

    internal static string WithoutComments(string css) => Comment.Replace(css, "${text}");

    internal static HashSet<string> ImportedBy(string stylesheet)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var asked = new Stack<string>([stylesheet]);
        while (asked.Count > 0)
        {
            var sheet = asked.Pop();
            if (!File.Exists(sheet))
            {
                continue;
            }

            foreach (Match import in Import.Matches(WithoutComments(File.ReadAllText(sheet))))
            {
                // `tailwindcss` is a package and `https://…` another host's: only a path is a file of the project.
                var path = import.Groups["path"].Value;
                if (!path.EndsWith(".css", StringComparison.OrdinalIgnoreCase) || path.Contains("://"))
                {
                    continue;
                }

                var file = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sheet)!, path));
                if (found.Add(file))
                {
                    asked.Push(file);
                }
            }
        }

        return found;
    }
}
