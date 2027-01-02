using Rask.Core.Routing;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Features;

/// <summary>Every guide shows an example that compiles, the rule and the common mistake. New here? Getting started takes ten minutes, and the tutorial builds a whole shop.</summary>
/// <remarks>
///     <para><b>The install</b></para>
///     <para>
///         Nothing preinstalled: the installer brings the .NET SDK with it, under <c>$HOME</c>, with no <c>sudo</c>. On Windows it is
///         <c>irm https://rask.sh/rask.ps1 | iex</c>. Add <c>--template wasm</c> to <c>rask new</c> for a standalone browser app. Accounts and
///         cookie sign-in are already on.
///     </para>
/// </remarks>
/// <example>
///     <code lang="console"><![CDATA[
/// curl -sSL https://rask.sh/rask.sh | sh
/// rask new MyApp
/// cd MyApp && rask dev
///     ]]></code>
/// </example>
/// <page address="/docs" title="Introduction" search="Rask docs: install the CLI and read every guide for a C# web app" />
[Route("")]
[ParentRoute(typeof(DocsLayout))]
public sealed partial class GuidesIndexPage : Component
{
    protected override Component? HeadAssets =>
        PageMeta.For(
            "Docs: guides for building .NET web apps in C# — Rask",
            "Install the CLI and read every guide: components, routing, forms, auth, data, background jobs, "
            + "browser APIs, WebAssembly and deployment in C# and .NET.",
            Routes.GuidesIndexPage());

    /// <summary>The page as Markdown, its twin at <c>/docs.md</c>: what an assistant or "Copy Page" takes. The text is the comment above; the guides are listed by the menu.</summary>
    internal static string MarkdownTwin()
    {
        var text = new System.Text.StringBuilder(Source().TrimEnd()).Append("\n\n## Guides\n");
        foreach (var group in Guides())
        {
            text.Append("\n### ").Append(group.Title).Append("\n\n");
            foreach (var link in group.Links)
            {
                text.Append("- [").Append(link.Name).Append("](").Append(LlmsText.Root).Append(PageMeta.CanonicalPath(link.Address)).Append(")\n");
            }
        }

        return text.ToString();
    }

    // The comment above, which the page's Markdown is written from.
    private const string Lead = "Every guide shows an example that compiles, the rule and the common mistake. New here? Getting started takes ten minutes, and the tutorial builds a whole shop.";

    protected override Component? Render() =>
        PublishedArticle.Title("Introduction").Lead(Lead).Address(SiteAddress.Docs).Written(PageTexts.AreFetched ? null : Written()).Under([
            H2.Id("guides")["Guides"],
            .. Guides().Select(group => Div.Key(group.Title)[
                H3[group.Title],
                Ul[group.Links.Select(link => Li.Key(link.Address)[NavLink.Href(SiteRoutes.Of(link.Address))[link.Name]])]])]);

    private static (Component Text, IReadOnlyList<SiteHeading> Headings) Written()
    {
        var body = System.Text.RegularExpressions.Regex.Replace(Source(), "\\A# [^\\n]*\\n\\n[^\\n]*\\n", "", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1));
        var (text, headings) = global::Rask.Site.Markdown.Article(body, null, level: 3);
        return (text, [.. headings, new SiteHeading(2, "guides", "Guides")]);
    }

    // What pages.cs wrote of the comment above.
    private static string Source() => GuideCatalog.ReadMarkdown("docs")!;

    private static IEnumerable<SiteMenuGroup> Guides() =>
        SiteMenus.Groups().Select(static group => new SiteMenuGroup(group.Title, [.. group.Links.Where(static link => link.Address.StartsWith(SiteAddress.Docs + "/", StringComparison.Ordinal) && !link.Address.StartsWith(SiteAddress.Components, StringComparison.Ordinal))]))
            .Where(static group => group.Links.Count > 0);
}
