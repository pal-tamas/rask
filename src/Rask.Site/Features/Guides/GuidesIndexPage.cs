using Rask.Core.Routing;
using Rask.Site.Frame;

namespace Rask.Site.Features;

// The repo's user guides (docs/*.md) rendered on-site, grouped as cards. Each card links to
// /docs/{slug}, where GuidePage renders the markdown with Markdig.
//
// The index of the showcase, at ShowcaseLayout's root — which is /docs. Same URL it has always had:
// this used to be a separate app published under /docs/, and rooting the layout there rather than at /
// is what let the landing page take the site root without changing a single published link.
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

    private const string Lead = "Every guide shows an example that compiles, the rule and the common mistake. New here? Getting started takes ten minutes, and the tutorial builds a whole shop.";

    private const string Commands = "$ curl -sSL https://rask.sh/rask.sh | sh\n$ rask new MyApp\n$ cd MyApp && rask dev";

    /// <summary>The page as Markdown, its twin at <c>/docs.md</c>: what an assistant or "Copy Page" takes.</summary>
    internal static string MarkdownTwin()
    {
        var text = new System.Text.StringBuilder()
            .Append("# Introduction\n\n").Append(Lead).Append("\n\n## Start a project\n\n")
            .Append("Nothing preinstalled: the installer brings the .NET SDK with it, under `$HOME`, with no `sudo`.\n\n```bash\n").Append(Commands).Append("\n```\n\n")
            .Append("Windows: `irm https://rask.sh/rask.ps1 | iex`. Add `--template wasm` for a standalone browser app. Accounts and cookie sign-in are already on.\n\n## Guides\n");
        foreach (var group in SiteMenus.Groups().Where(static group => group.Links.Any(static link => !link.Address.StartsWith(SiteAddress.Components, StringComparison.Ordinal))))
        {
            text.Append("\n### ").Append(group.Title).Append("\n\n");
            foreach (var link in group.Links.Where(static link => !string.Equals(link.Address, SiteAddress.Docs, StringComparison.Ordinal)))
            {
                text.Append("- [").Append(link.Name).Append("](").Append(LlmsText.Root).Append(PageMeta.CanonicalPath(link.Address)).Append(")\n");
            }
        }

        return text.ToString();
    }

    protected override Component? Render() =>
        DocArticle.Title("Introduction").Address(SiteAddress.Docs).Link(SiteRoutes.Of).Headings([new(2, "start-a-project", "Start a project"), new(2, "guides", "Guides")])
            .Lead(Lead)[
            H2.Id("start-a-project")["Start a project"],
            P["Nothing preinstalled: the installer brings the .NET SDK with it, under ", Code["$HOME"], ", with no ", Code["sudo"], "."],
            Pre.Class("overflow-x-auto rounded-lg border bg-muted/40 p-4 font-mono text-[0.8125rem] leading-6")[
                Code[Commands]],
            P.Class("text-sm text-muted-foreground")[
                "Windows: ", Code["irm https://rask.sh/rask.ps1 | iex"], ". Add ", Code["--template wasm"], " for a standalone browser app. Accounts and cookie sign-in are already on."],
            H2.Id("guides")["Guides"],
            SiteMenus.Groups().Where(static group => group.Links.Any(static link => link.Address.StartsWith(SiteAddress.Docs + "/", StringComparison.Ordinal) && !link.Address.StartsWith(SiteAddress.Components, StringComparison.Ordinal)))
                .Select(group => Div.Key(group.Title)[
                    H3[group.Title],
                    Ul[group.Links.Where(static link => !string.Equals(link.Address, SiteAddress.Docs, StringComparison.Ordinal)).Select(link => Li.Key(link.Address)[NavLink.Href(SiteRoutes.Of(link.Address))[link.Name]])]])];
}
