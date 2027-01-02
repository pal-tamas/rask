namespace Rask.Site.Kit;

/// <summary>
///     What a block of code is looked up by: its language as one of six names and the text as it is shown. Shared by the page and by scripts/docs/colour.cs, which
///     colours the code while the docs are generated, so that nothing of a highlighter goes out with the site.
/// </summary>
internal static class CodeKey
{
    /// <summary>The colour's language of a Markdown fence's name or a file's ending, or <c>null</c> for one that is shown plain.</summary>
    internal static string? Language(string name) => name.ToLowerInvariant() switch
    {
        ".cs" or "cs" or "csharp" or "c#" => "cs",
        ".html" or ".htm" or ".xml" or ".csproj" or ".props" or ".targets" or "html" or "htm" or "xml" or "csproj" or "razor" => "xml",
        ".css" or "css" => "css",
        ".js" or ".ts" or "js" or "javascript" or "ts" or "typescript" or "tsx" or "jsx" => "js",
        ".json" or "json" or "jsonc" => "json",
        ".sh" or "sh" or "bash" or "shell" or "zsh" or "console" => "sh",
        _ => null,
    };

    /// <summary>The text as the page shows it: no empty line at either end and no space at the last.</summary>
    internal static string Text(string source) => source.Trim('\r', '\n').TrimEnd().ReplaceLineEndings("\n");

    /// <summary>A name for the pair, stable across machines and runtimes (FNV-1a, 64 bits, over the characters).</summary>
    internal static string Of(string language, string text)
    {
        var hash = 14695981039346656037UL;
        foreach (var c in language + "\n" + text)
        {
            hash = (hash ^ c) * 1099511628211UL;
        }

        return hash.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
    }
}
