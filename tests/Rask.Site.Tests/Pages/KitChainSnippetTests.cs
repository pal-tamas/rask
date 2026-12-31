using System.Reflection;
using System.Text.RegularExpressions;

namespace Rask.Site.Tests.Pages;

/// <summary>
/// Holds the kit's chains in what nothing builds, the files of <c>docs/</c> and each package's readme, to the steps the kit has.
/// </summary>
public sealed partial class KitChainSnippetTests
{
    private static readonly KitChainChecker Old = new(typeof(Ui));

    // By name: the site has both kits, and keeps this one from its compiler.
    private static readonly KitChainChecker New = new(Assembly.Load("Rask.Ui").GetType("Rask.Ui", throwOnError: true)!);

    [Fact]
    public void Every_kit_chain_in_the_guides_and_the_package_readmes_takes_steps_the_kit_has()
    {
        var root = Path.GetDirectoryName(DocsDirectory())!;
        var readmes = Directory.EnumerateDirectories(Path.Combine(root, "src")).Select(package => Path.Combine(package, "NUGET.md"))
            .Concat([Path.Combine(root, "NUGET.md"), Path.Combine(root, "README.md")])
            .Where(File.Exists);
        var pages = Directory.EnumerateFiles(DocsDirectory(), "*.md", SearchOption.AllDirectories);
        var guides = Snippets(pages.Concat(readmes));
        var broken = guides.SelectMany(s => (s.Source.Contains("Rask.Ui", StringComparison.Ordinal) ? New : Old).Problems(s.Code).Select(problem => $"{s.Source}: {problem}"));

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

    /// <summary>Every fenced C# block in <paramref name="files"/>, with the file it came from.</summary>
    private static IEnumerable<(string Source, string Code)> Snippets(IEnumerable<string> files)
    {
        foreach (var file in files.Order(StringComparer.Ordinal))
        {
            var text = File.ReadAllText(file);
            foreach (Match match in CSharpFence().Matches(text))
            {
                // A fence nested in a blockquote carries the "> " on every line. That is Markdown, not C#,
                // and parsing it as C# reports the quote marks as the syntax error.
                var code = BlockquotePrefix().Replace(match.Groups["code"].Value, string.Empty);
                yield return (Path.GetRelativePath(Path.GetDirectoryName(DocsDirectory())!, file), code);
            }
        }
    }

    private static string DocsDirectory()
    {
        for (var dir = AppContext.BaseDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            if (File.Exists(Path.Combine(dir, "Rask.slnx")))
            {
                return Path.Combine(dir, "docs");
            }
        }

        throw new InvalidOperationException("Could not locate the repo root (Rask.slnx) from the test base directory.");
    }

    [GeneratedRegex(@"```csharp\r?\n(?<code>.*?)```", RegexOptions.Singleline)]
    private static partial Regex CSharpFence();

    [GeneratedRegex(@"^> ?", RegexOptions.Multiline)]
    private static partial Regex BlockquotePrefix();
}
