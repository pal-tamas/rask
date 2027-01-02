using System.Text;
using System.Text.RegularExpressions;
using Rask.Core.Live;

namespace Rask.Site.Features;

/// <summary>
///     The docs as plain Markdown, for AI assistants: <c>/llms.txt</c>, <c>/llms-full.txt</c>, and a <c>.md</c>
///     twin beside every guide.
/// </summary>
/// <remarks>
///     <para>
///         An assistant asked about Rask reads the site the way a crawler does, and a guide page is a quarter
///         of a megabyte of navigation, highlighting spans and boot script around a few kilobytes of prose.
///         <see href="https://llmstxt.org">llms.txt</see> is the convention for handing it the prose instead:
///         an index at the root that names each document with a one-line note, the Markdown of each document
///         at its page's address plus <c>.md</c>, and the whole set in one file for a tool that wants it all
///         at once.
///     </para>
///     <para>
///         <b>Built from the catalog and the embedded docs the pages render</b>, so a guide added to the site
///         is in all three files by the same one edit, and its note in the index is its search description —
///         the sentence already written, reviewed and length-checked to say what the page is.
///     </para>
///     <para>
///         Written by the prerender publish (see <c>Program.cs</c>), the one run that has a publish directory.
///         The <c>llms.txt</c> at the repository's root is the same index (<c>LlmsTextTests</c>).
///     </para>
/// </remarks>
public static partial class LlmsText
{
    /// <summary>The index, at the site root.</summary>
    public const string IndexFileName = "llms.txt";

    /// <summary>Every guide in one file, at the site root.</summary>
    public const string FullFileName = "llms-full.txt";

    private const string Overview =
        "Rask is the full-stack .NET web framework, built on ASP.NET Core and EF Core, for a team of one or "
        + "fifty. One C# codebase carries the whole product: EF Core data with aggregates, pages "
        + "that read again when their data is saved, authentication, background jobs, email, events, cache, file "
        + "storage, push notifications, multi-tenancy and full-text search, on SQLite by default or "
        + "PostgreSQL / SQL Server. The `rask` CLI scaffolds, migrates and deploys it (`rask new`, `rask db`, "
        + "`rask deploy`), and the `/_rask` console shows it running. The UI is plain C# classes written as a "
        + "markup chain (`Div.Class(\"panel\")[Span[\"hi\"]]`), server-rendered and kept live over a "
        + "WebSocket, or run in the browser on WebAssembly. Install the CLI with "
        + "`curl -sSL https://rask.sh/rask.sh | sh`.";

    // The one way a Rask app is written, said before anything else, so an assistant that reads only the top of the
    // index writes app code in it — the domain guide's opening list, in a paragraph.
    private const string Style =
        "Write Rask apps in one style. Every write is one of an aggregate's own methods, run through its generated "
        + "entry (`Product.Reprice(id, version, price)`): one aggregate per transaction, and no service layer. Every "
        + "property is a one-line value object that carries its rule "
        + "(`public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);`) or a typed id, "
        + "generated from the key it names (`Product : Aggregate<ProductId>` writes `ProductId(Guid Value)`; declare one only "
        + "for an `int` key or its documentation). A domain refusal is one line, "
        + "`Conflict.When(Discontinued, KeepsItsPrice);` (a 409, its sentence said by Rask). A form is over the entry's request: "
        + "`Ui.Form.Model(Model).OnSubmit(r => Product.Reprice(Id, r))[r => …]` with `Query<Product.RepriceRequest> Model => Query(() => Product.RepriceRequest.Of(Id));`, "
        + "and a list's create and edit are pages over it (`[Route(\"/products/create\"), Over<ProductsPage>]`). Another aggregate changes from a domain "
        + "event (`On(E)`), never from the same save. No SQL and no provider API. Tests run on SQLite in memory, a "
        + "database per test (`TestDatabase.Start()`, `Assert.ThrowsAnyAsync<Conflict>(…)` and its `Sentence`, "
        + "`Test.FormShows`, `Test.Concurrently`).";

    internal static string Root => PageMeta.Origin + LiveOptions.PathBase;

    /// <summary>The guide's Markdown twin, as a path from the site root: <c>/docs/outbox.md</c>.</summary>
    /// <remarks>
    ///     Beside the page's directory rather than inside it, so the address is the page's own with
    ///     <c>.md</c> on the end — the form the convention names, and the one a person guesses.
    /// </remarks>
    public static string MarkdownPath(string slug) => $"{Routes.GuidePage(slug)}.md";

    /// <summary>The absolute URL of the guide's Markdown twin.</summary>
    public static string MarkdownUrl(string slug) => Root + MarkdownPath(slug);

    /// <summary>The absolute URL of the guide's HTML page — its canonical.</summary>
    public static string PageUrl(string slug) => Root + PageMeta.CanonicalPath(Routes.GuidePage(slug));

    /// <summary>The text of <c>/llms.txt</c>.</summary>
    public static string Index()
    {
        var sb = new StringBuilder();
        sb.Append("# ").Append(SiteIdentity.Name).Append("\n\n");
        sb.Append("> ").Append(SiteIdentity.Description).Append("\n\n");
        sb.Append(Overview).Append("\n\n");
        sb.Append(Style).Append("\n\n");
        sb.Append("Each link below is the Markdown source of one guide; the same guide as a web page is at that ")
            .Append("address without `.md`, ending in a slash. All of them in one file: ")
            .Append(Root).Append('/').Append(FullFileName).Append('\n');

        foreach (var group in GuideCatalog.ReadingOrder().GroupBy(guide => guide.Group, StringComparer.Ordinal))
        {
            sb.Append("\n## ").Append(group.Key).Append("\n\n");
            foreach (var guide in group)
            {
                sb.Append("- [").Append(guide.Title).Append("](").Append(MarkdownUrl(guide.Slug)).Append("): ")
                    .Append(guide.Description).Append('\n');
            }
        }

        AppendUiPages(sb);
        return sb.ToString();
    }

    // The kit's pages, each with its Markdown twin, as the guides have.
    private static void AppendUiPages(StringBuilder sb)
    {
        sb.Append("\n## UI components (Rask.Ui)\n\n")
            .Append("shadcn/ui's components in C#, one page each: its examples as they compile, and every step of its parts.\n\n");
        foreach (var page in Kit.KitPages.All)
        {
            sb.Append("- [").Append(page.Title).Append("](").Append(Root).Append(Components.KitDocs.MarkdownPath(page.Address))
                .Append("): ").Append(page.Description).Append('\n');
        }
    }

    /// <summary>The text of <c>/llms-full.txt</c>: every guide, in reading order.</summary>
    public static string Full()
    {
        var guides = GuideCatalog.ReadingOrder()
            .Select(guide => (Guide: guide, Markdown: GuideCatalog.ReadMarkdown(guide.Slug)))
            .Where(pair => pair.Markdown is not null)
            .ToList();

        var sb = new StringBuilder();
        sb.Append("# ").Append(SiteIdentity.Name).Append(" — every guide in one file\n\n");
        sb.Append("> ").Append(SiteIdentity.Description).Append("\n\n");
        sb.Append(guides.Count).Append(" guides, in reading order. Each starts with a `Source:` line naming its ")
            .Append("page; the index is ").Append(Root).Append('/').Append(IndexFileName).Append('\n');

        foreach (var (guide, markdown) in guides)
        {
            sb.Append("\n---\n\nSource: ").Append(PageUrl(guide.Slug)).Append("\n\n");
            sb.Append(Twin(markdown!, GuideCatalog.SourcePath(guide.Slug)).Trim()).Append('\n');
        }

        return sb.ToString();
    }

    /// <summary>
    ///     A guide's Markdown as it is published: links that resolve off the repository, and no demo markers.
    /// </summary>
    /// <param name="markdown">The doc's source.</param>
    /// <param name="sourcePath">The doc's path under <c>docs/</c>, which its relative links are relative to.</param>
    /// <remarks>
    ///     <para>
    ///         Every relative link goes through <see cref="DocLinks" />, the same resolver the guide pages use,
    ///         so a page and its twin cannot send a reader to two different places.
    ///     </para>
    ///     <para>
    ///         A code fence and an inline code span are left alone: they show text, and "correcting"
    ///         <c>handlers[0](context)</c> into a GitHub URL changes the example.
    ///     </para>
    /// </remarks>
    public static string Twin(string markdown, string sourcePath)
    {
        var sb = new StringBuilder(markdown.Length);
        var fenced = false;

        foreach (var line in markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var trimmed = line.TrimStart();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
                sb.Append(line).Append('\n');
                continue;
            }

            if (fenced)
            {
                sb.Append(line).Append('\n');
                continue;
            }

            // A demo marker mounts a live component on the site. In Markdown it is an HTML comment naming a
            // registry key, which tells a reader nothing — drop the line rather than ship the key.
            if (DemoMarker().IsMatch(line) && DemoMarker().Replace(line, "").Trim().Length == 0)
            {
                continue;
            }

            sb.Append(RewriteLine(line, sourcePath)).Append('\n');
        }

        return sb.ToString().TrimEnd('\n') + "\n";
    }

    /// <summary>
    ///     Writes the index, the full file and every guide's twin under <paramref name="root" />.
    /// </summary>
    /// <returns>How many guide twins were written.</returns>
    public static int WriteAll(string root)
    {
        File.WriteAllText(Path.Combine(root, IndexFileName), Index());
        File.WriteAllText(Path.Combine(root, FullFileName), Full());

        File.WriteAllText(Path.Combine(root, "docs.md"), GuidesIndexPage.MarkdownTwin());
        Directory.CreateDirectory(Path.Combine(root, "docs"));
        File.WriteAllText(Path.Combine(root, "docs", "changelog.md"), ChangelogPage.Source());
        var written = 2;
        var twins = GuideCatalog.All
            .Select(guide => (guide.Slug, Markdown: GuideCatalog.ReadMarkdown(guide.Slug)))
            .Where(twin => twin.Markdown is not null);
        foreach (var (slug, markdown) in twins)
        {
            var file = Path.Combine([root, .. MarkdownPath(slug).TrimStart('/').Split('/')]);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, Twin(markdown!, GuideCatalog.SourcePath(slug)));
            written++;
        }

        // The kit's pages; the marks of their examples say nothing to whoever reads the code under them.
        foreach (var name in Kit.KitPages.All.Select(static page => page.Address))
        {
            var file = Path.Combine([root, .. Components.KitDocs.MarkdownPath(name).TrimStart('/').Split('/')]);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, KitTwin(name));
            written++;
        }

        // Said out loud, like the prerender pass's own counts: a missing llms.txt is invisible in a browser.
        Console.WriteLine(
            $"[Rask.Site] wrote {IndexFileName}, {FullFileName} and {written} Markdown guide(s) to {root}");
        return written;
    }

    /// <summary>A page of the kit as it is published: no marks of its examples, and links that resolve anywhere.</summary>
    internal static string KitTwin(string name) =>
        KitLink().Replace(KitMark().Replace(Kit.KitPages.Markdown(name), ""), m => $"]({Root}{Components.KitDocs.MarkdownPath(m.Groups["name"].Value)})");

    // The line with its links rewritten everywhere but inside `code spans`: splitting on the backtick leaves
    // prose at the even indexes and code at the odd ones. A reference definition can only open the line.
    private static string RewriteLine(string line, string sourcePath)
    {
        var parts = line.Split('`');
        for (var i = 0; i < parts.Length; i += 2)
        {
            var relativeDone = InlineLink().Replace(parts[i], m =>
                $"]({Url(sourcePath, m.Groups["path"].Value)}{m.Groups["frag"].Value}{m.Groups["title"].Value})");

            // Site-rooted — "/docs/ui/actions". It resolves on rask.sh, but llms-full.txt is read out of context,
            // where a path with no host resolves against nothing.
            parts[i] = RootedLink().Replace(relativeDone, m => $"]({Root}{m.Groups["path"].Value})");
        }

        parts[0] = ReferenceLink().Replace(parts[0], m =>
            $"{m.Groups["lead"].Value}{Url(sourcePath, m.Groups["path"].Value)}{m.Groups["frag"].Value}");

        return string.Join('`', parts);
    }

    private static string Url(string sourcePath, string link)
    {
        var target = DocLinks.Resolve(sourcePath, link);
        // A file the site serves — a guide's screenshot — is linked where the site serves it, so a reader of the twin
        // gets the picture rather than GitHub's page about it.
        return target switch
        {
            { GuideSlug: { } slug } => PageUrl(slug),
            { SitePath: { } sitePath } => $"{Root}/{sitePath}",
            _ => target.GitHubUrl,
        };
    }

    // No match timeout on these, for Markdown.cs's reason: they read the repository's own guides a line at a time,
    // and a wall-clock budget on trusted text fails a slow machine without guarding anything.
    //
    // ](/path) — rooted on the site, but not protocol-relative (//host).
    [GeneratedRegex(@"\]\((?<path>/(?!/)[^)\s]*)\)", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex RootedLink();

    [GeneratedRegex(@"<!--\s*demo:\s*[a-z0-9][a-z0-9-]*\s*-->", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex DemoMarker();

    // ](path#frag "title") — relative only: not a scheme, not rooted, not a bare fragment. Any target, not just
    // Markdown: ../tests/Rask.Tests is as dead on the site as ../cli.md was.
    [GeneratedRegex("""\]\((?<path>(?![a-zA-Z][a-zA-Z0-9+.-]*:|/|#)[^)\s#]+)(?<frag>#[^)\s]*)?(?<title>\s+"[^"]*")?\)""", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex InlineLink();

    // [label]: path#frag — a reference-style link definition.
    [GeneratedRegex(@"^(?<lead>\s*\[[^\]]+\]:\s*)(?<path>(?![a-zA-Z][a-zA-Z0-9+.-]*:|/|#)[^\s#]+)(?<frag>#\S*)?", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex ReferenceLink();

    [GeneratedRegex("^<!-- (example|block):[^>]+ -->\n\n", RegexOptions.Multiline | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex KitMark();

    [GeneratedRegex("\\]\\((?<name>[\\w-]+)\\.md\\)", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex KitLink();
}
