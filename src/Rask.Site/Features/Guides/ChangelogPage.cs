using Rask.Core.Routing;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Features;

/// <summary>What changed since the hand-written changelog ended, written from the commits when the site is built (scripts/changelog.cs).</summary>
[Route("changelog")]
[ParentRoute(typeof(DocsLayout))]
public sealed partial class ChangelogPage : Component
{
    /// <summary>The page's address.</summary>
    internal const string Address = SiteAddress.Docs + "/changelog";

    /// <summary>The text as Markdown: what the build wrote, or a sentence that there is none.</summary>
    internal static string Source()
    {
        using var stream = typeof(ChangelogPage).Assembly.GetManifestResourceStream("raskdoc/changelog.md");
        if (stream is null)
        {
            return "# Changelog\n\nThe commits are not at hand in this build, so nothing is listed. The hand-written lines are in [CHANGELOG.md](https://github.com/pal-tamas/rask/blob/main/CHANGELOG.md).\n";
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    protected override Component? HeadAssets =>
        PageMeta.For("Changelog — Rask", "What changed in Rask since the hand-written changelog ended: every feature, fix and breaking change, written from the commits of the repository.", Routes.ChangelogPage());

    // As scripts/changelog.cs begins its page.
    private const string Title = "Changelog";
    private const string Lead = "What changed, written from the commits since the hand-written lines of CHANGELOG.md ended. A line that breaks a call site starts with BREAKING and says what to write instead.";

    protected override Component? Render() =>
        PublishedArticle.Title(Title).Lead(Lead).Address(Address).Written(PageTexts.AreFetched ? null : Written());

    private static (Component Text, IReadOnlyList<SiteHeading> Headings) Written() =>
        global::Rask.Site.Markdown.Article(Body(Source()), null, level: 3);

    // Without the title and the sentence, which stand over the page.
    private static string Body(string source) =>
        System.Text.RegularExpressions.Regex.Replace(source, "\\A# [^\\n]*\\n\\n[^\\n]*\\n", "", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
}
