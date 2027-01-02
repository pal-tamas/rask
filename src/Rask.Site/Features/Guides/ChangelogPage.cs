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

    protected override Component? Render()
    {
        var source = Source();
        var title = System.Text.RegularExpressions.Regex.Match(source, "\\A# (?<title>[^\\n]*)\\n\\n(?<lead>[^\\n]*)\\n", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)).Groups;
        var body = source[title[0].Length..];
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        return DocArticle.Title(title["title"].Value).Address(Address).Link(SiteRoutes.Of)
            .Headings([.. global::Rask.Site.Markdown.Headings(body).Select(static h => new SiteHeading(h.Level, h.Id, h.Text))]).Lead(title["lead"].Value)[
            DocBody.Markdown(body).Prose(text => global::Rask.Site.Markdown.RenderProse(text, null, ids))];
    }
}
