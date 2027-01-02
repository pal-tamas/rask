using System.Text.RegularExpressions;

namespace Rask.Site.Tests.Pages;

/// <summary>
/// Holds the kit's chains in what nothing builds, the guides and each package's readme, to the steps the kit has.
/// </summary>
public sealed partial class KitChainSnippetTests
{
    private static readonly KitChainChecker Kit = new(typeof(Ui));

    [Fact]
    public void Every_kit_chain_in_the_guides_and_the_package_readmes_takes_steps_the_kit_has()
    {
        var root = RepositoryRoot();
        var readmes = Directory.EnumerateDirectories(Path.Combine(root, "src")).Select(package => Path.Combine(package, "NUGET.md"))
            .Concat([Path.Combine(root, "NUGET.md"), Path.Combine(root, "README.md")])
            .Where(file => File.Exists(file) && !file.Contains("Rask.Old", StringComparison.Ordinal))
            .Select(file => (Source: Path.GetRelativePath(root, file), Text: File.ReadAllText(file)));
        var pages = global::Rask.Site.Features.GuideCatalog.All.Select(guide => (Source: $"the guide {guide.Slug}", Text: global::Rask.Site.Features.GuideCatalog.ReadMarkdown(guide.Slug)!));
        var broken = Snippets(pages.Concat(readmes)).SelectMany(s => Kit.Problems(s.Code).Select(problem => $"{s.Source}: {problem}"));

        AssertNoneBroken(broken);
    }

    private static void AssertNoneBroken(IEnumerable<string> broken)
    {
        var lines = broken.Distinct(StringComparer.Ordinal).ToList();

        Assert.True(
            lines.Count == 0,
            "These snippets call their kit in a way it no longer has — a reader typing one in gets a "
            + $"compiler error:{Environment.NewLine}  "
            + string.Join($"{Environment.NewLine}  ", lines));
    }

    /// <summary>Every fenced C# block in <paramref name="texts"/>, with where it came from.</summary>
    private static IEnumerable<(string Source, string Code)> Snippets(IEnumerable<(string Source, string Text)> texts)
    {
        foreach (var (source, text) in texts.OrderBy(static t => t.Source, StringComparer.Ordinal))
        {
            foreach (Match match in CSharpFence().Matches(text))
            {
                // A fence nested in a blockquote carries the "> " on every line. That is Markdown, not C#,
                // and parsing it as C# reports the quote marks as the syntax error.
                yield return (source, BlockquotePrefix().Replace(match.Groups["code"].Value, string.Empty));
            }
        }
    }

    private static string RepositoryRoot()
    {
        for (var dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "Rask.slnx")))
            {
                return dir;
            }
        }

        throw new InvalidOperationException("Could not locate the repo root (Rask.slnx) from the test base directory.");
    }

    [GeneratedRegex(@"```csharp\r?\n(?<code>.*?)```", RegexOptions.Singleline)]
    private static partial Regex CSharpFence();

    [GeneratedRegex(@"^> ?", RegexOptions.Multiline)]
    private static partial Regex BlockquotePrefix();
}
