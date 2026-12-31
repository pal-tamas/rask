using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Markdig;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Rask.Core.Live;
using Rask.Site.Kit;

namespace Rask.Site;

// A reusable Markdown renderer: pass it markdown Source and it renders to HTML with Markdig and injects
// the result via Raw() inside a .markdown-body wrapper, typeset by Tailwind's `prose` (mapped onto the kit's
// palette in Styles/app.css — the Raw HTML carries no scope id, so those rules can't be component-scoped).
// An inline demo is `not-prose`: it is a real component with its own utilities, and prose's element rules
// would otherwise restyle its headings, lists and code. The rendered HTML is cached
// per source, so Markdig parses once. This is the showcase's prose component; it also rewrites the docs'
// relative links so they work on the site: resolved against the doc's own folder (SourcePath), a link that
// lands on another guide becomes a SPA-routed guide anchor (data-rask-nav), and any other relative link —
// ../README.md, ../tests/Rask.Tests — points at that file on GitHub. See DocLinks.
//
// Guides can also embed a live demo inline with an HTML-comment marker — `<!-- demo:key -->`. When any
// marker is present the source is split at the markers: each prose run renders as its own Raw() HTML
// chunk and the demo (resolved from DemoRegistry) is mounted as a real child component between them, so
// the demo participates in the live diff like any other node. The marker is invisible when the same
// docs/*.md renders on GitHub, so the guides stay dual-purpose (repo docs + on-site).
public sealed partial class Markdown : Component
{
    // The advanced extensions cover tables, fenced code, task lists, etc. — the Markdown the guides
    // actually use — and bring AutoIdentifiers, which gives every heading an id. Thread-safe, reused.
    // Internal so GuideChrome extracts headings through the *same* pipeline, guaranteeing the ids it
    // links to match the ids stamped on the rendered <h2>/<h3>.
    //
    // The ids are then RESTAMPED GitHub-style. The docs under docs/ are authored and reviewed on GitHub,
    // and their in-page links are written against GitHub's anchors — which differ from Markdig's wherever
    // a heading holds punctuation, because GitHub deletes the character and keeps the space around it
    // ("Context & DI" → context--di) while Markdig collapses the run (context-di). Rendering Markdig's ids
    // meant 62 links across the docs still navigated and silently landed the reader at the top of the page.
    // Markdig's own AutoIdentifierOptions.GitHub does NOT close this gap (verified: identical output), so
    // the slug is ours. Subscribed AFTER UseAdvancedExtensions so this runs after AutoIdentifiers and wins.
    internal static readonly MarkdownPipeline Pipeline = BuildPipeline();

    private static MarkdownPipeline BuildPipeline()
    {
        var builder = new MarkdownPipelineBuilder().UseAdvancedExtensions();
        builder.DocumentProcessed += StampGitHubHeadingIds;
        builder.DocumentProcessed += DropCommentBlocks;
        return builder.Build();
    }

    // An HTML comment on its own in a doc is a note to whoever edits the Markdown (elements.md explains its
    // MDN link table in one) — GitHub hides it, and the site shipped it in every page's body instead. Only a
    // block that is nothing BUT one comment goes: a comment inside a fenced sample is a CodeBlock and is
    // shown as code, and a comment block with markup after its `-->` keeps that markup.
    private static void DropCommentBlocks(MarkdownDocument document)
    {
        var comments = document.Descendants<HtmlBlock>().Where(IsCommentOnly).ToList();
        foreach (var block in comments)
        {
            block.Parent?.Remove(block);
        }
    }

    private static bool IsCommentOnly(HtmlBlock block)
    {
        if (block.Type != HtmlBlockType.Comment)
        {
            return false;
        }

        var text = block.Lines.ToString().Trim();
        var close = text.IndexOf("-->", StringComparison.Ordinal);
        return close == text.Length - 3;
    }

    private static void StampGitHubHeadingIds(MarkdownDocument document)
    {
        // Per document, because GitHub disambiguates repeats within one page.
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            var slug = GitHubSlug(InlineText(heading.Inline));
            if (slug.Length == 0)
            {
                continue;
            }

            if (seen.TryGetValue(slug, out var count))
            {
                seen[slug] = count + 1;
                slug = $"{slug}-{count}";
            }
            else
            {
                seen[slug] = 1;
            }

            heading.GetAttributes().Id = slug;
        }
    }

    /// <summary>
    /// GitHub's heading slug: lower-case, drop everything that isn't a letter, digit, hyphen or
    /// underscore, and turn each remaining whitespace character into a hyphen.
    /// </summary>
    /// <remarks>
    /// The load-bearing detail is what it does NOT do: it never collapses the hyphens that result. A
    /// dropped "&amp;" or em dash leaves the spaces on either side of it, so they become two hyphens —
    /// which is why the docs are full of anchors like <c>#rask-db--ef-core-migrations</c>. Leading digits
    /// survive too (<c>#1-two-way-binding</c>), where Markdig strips them.
    /// </remarks>
    private static string GitHubSlug(string headingText)
    {
        var sb = new StringBuilder(headingText.Length);
        foreach (var ch in headingText)
        {
            if (char.IsWhiteSpace(ch))
            {
                sb.Append('-');
            }
            else if (char.IsLetterOrDigit(ch) || ch is '-' or '_')
            {
                sb.Append(char.ToLowerInvariant(ch));
            }
        }

        return sb.ToString();
    }

    // Keyed by the doc's path AS WELL AS its text: a relative link resolves against the folder of the doc it
    // is written in, so the same Markdown renders different hrefs from docs/ and from docs/apis/. A tuple key,
    // so a lookup allocates nothing on the render path.
    private static readonly ConcurrentDictionary<(string? SourcePath, string Text), string> HtmlCache = new();

    // Non-nullable + no initializer ⇒ the factory generator emits Source as a required positional
    // parameter (mirrors CodeSample.Files). Rask assigns it after construction, so CS8618 is expected.
#pragma warning disable CS8618
    public string Source { get; set; }
#pragma warning restore CS8618

    /// <summary>
    ///     The doc's path under <c>docs/</c> — <c>apis/geolocation.md</c> — which its relative links are relative
    ///     to. Unset reads as a doc at the top of <c>docs/</c>.
    /// </summary>
    public string? SourcePath { get; set; }

    protected override Component? Render() =>
        DemoMarkerRegex().IsMatch(Source)
            ? Div.Class("markdown-body prose")[Segments()]
            : Div.Class("markdown-body prose")[Raw.Value(HtmlCache.GetOrAdd((SourcePath, Source), static key => RenderHtml(key)))];

    // Renders the split segments: prose runs become Raw() HTML chunks (each rendered and cached
    // independently) and each demo segment becomes the resolved demo component. An unknown key renders a
    // visible warning rather than silently vanishing (the registry-integrity test keeps guides from
    // shipping one).
    private IEnumerable<Component> Segments()
    {
        var index = 0;
        foreach (var segment in Split(Source))
        {
            if (!segment.IsDemo)
            {
                yield return Raw.Value(HtmlCache.GetOrAdd((SourcePath, segment.Value), static key => RenderHtml(key)));
                continue;
            }

            yield return Div.Class("guide-demo not-prose").Key($"demo-{index}")[
                DemoRegistry.Contains(segment.Value)
                    ? Demo.Name(segment.Value)
                    : Ui.Callout.Warning.Icon(Ui.IconName.ExclamationCircle).Role("alert").Heading($"Unknown demo “{segment.Value}”.")
            ];
            index++;
        }
    }

    // A parsed piece of a guide: either a prose run (IsDemo == false, Value is the raw markdown chunk)
    // or a demo reference (IsDemo == true, Value is the demo key).
    internal readonly record struct Segment(bool IsDemo, string Value);

    // Splits markdown at every `<!-- demo:key -->` marker into alternating prose/demo segments, in order.
    // Markers always sit on their own blank-line-separated line, so each prose chunk is a self-contained
    // block that renders independently. Blank prose runs (e.g. between two adjacent markers) are dropped.
    // Pure and static so the segmentation is unit-testable without a render context.
    internal static IReadOnlyList<Segment> Split(string source)
    {
        var segments = new List<Segment>();
        var pos = 0;
        foreach (Match m in DemoMarkerRegex().Matches(source))
        {
            var prose = source[pos..m.Index];
            if (prose.Trim().Length > 0)
            {
                segments.Add(new Segment(false, prose));
            }

            segments.Add(new Segment(true, m.Groups["key"].Value));
            pos = m.Index + m.Length;
        }

        var tail = source[pos..];
        if (tail.Trim().Length > 0)
        {
            segments.Add(new Segment(false, tail));
        }

        return segments;
    }

    // The demo keys a guide references, in document order — used by the registry-integrity test.
    internal static IReadOnlyList<string> DemoKeys(string source) =>
        Split(source).Where(s => s.IsDemo).Select(s => s.Value).ToArray();

    internal static string RenderHtml((string? SourcePath, string Text) doc) =>
        HighlightCodeBlocks(RewriteImages(RewriteLinks(global::Markdig.Markdown.ToHtml(doc.Text, Pipeline), doc.SourcePath), doc.SourcePath));

    // Every relative image, resolved like a link. A picture the site serves itself — one under src/Rask.Site/wwwroot,
    // which is how a guide links it so GitHub can render it too — is served from the site; any other file is GitHub's
    // raw copy, since a blob page is not an image. Lazy, because a guide's pictures are below its opening paragraphs.
    internal static string RewriteImages(string html, string? sourcePath) =>
        DocImageRegex().Replace(html, m =>
        {
            var target = DocLinks.Resolve(sourcePath, m.Groups["path"].Value);
            var src = target.SitePath is { } sitePath
                ? $"{LiveOptions.PathBase}/{sitePath}"
                : $"{SiteIdentity.Repository}/raw/main/{target.RepositoryPath}";
            return $"<img src=\"{src}\" loading=\"lazy\" decoding=\"async\"";
        });

    // Markdig renders a fenced ```lang block as <pre><code class="language-{lang}">{HTML-encoded source}
    // </code></pre> with NO highlighting. Tokenize the known languages server-side with the shared
    // ColorCode highlighter so guide prose code reads the same as the CodeSample demo panes (coloured by
    // the .markdown-body pre token rules in global.css); unknown languages pass through untouched.
    internal static string HighlightCodeBlocks(string html) =>
        CodeBlockRegex().Replace(html, m =>
        {
            var language = SyntaxHighlighter.LanguageFor(m.Groups["lang"].Value);
            if (language is null)
            {
                return m.Value;
            }

            var source = System.Net.WebUtility.HtmlDecode(m.Groups["body"].Value);
            // Keep Markdig's original language class (e.g. language-csharp); the token colours come from
            // the descendant .markdown-body pre span rules, so the class is just a label.
            return $"<pre><code class=\"language-{m.Groups["lang"].Value}\">"
                + SyntaxHighlighter.Highlight(source, language) + "</code></pre>";
        });

    // Every relative href, resolved by DocLinks against the doc's own folder — the resolver the Markdown twins
    // use too, so a page and its twin cannot disagree. It used to handle ".md" targets only, and read every
    // "../" as the repository root: the 51 "../browser-capabilities.md" links on the browser-API pages became
    // GitHub 404s, a benchmark's "../tests/…/README.md" became the repository's README, and a link to anything
    // that was not Markdown — "../tests/Rask.Tests" — stayed relative and 404ed on the site. Dead links on
    // the page, and the links between guides a crawler follows to find them sent off-site.
    private static string RewriteLinks(string html, string? sourcePath) =>
        DocLinkRegex().Replace(html, m =>
        {
            var target = DocLinks.Resolve(sourcePath, m.Groups["path"].Value);
            var fragment = m.Groups["frag"].Value;

            // The generated route, not a literal "/guides/{slug}". It WAS a literal, and the day the
            // showcase moved from / to /docs every in-doc link in every guide pointed at a URL that no
            // longer existed — silently, because a dead href renders exactly like a live one.
            return target.GuideSlug is { } slug
                ? $"href=\"{PageMeta.LinkTo(Routes.GuidePage(slug))}{fragment}\" data-rask-nav"
                : $"href=\"{target.GitHubUrl}{fragment}\"";
        });

    // A guide heading surfaced in the Chapters TOC / on-this-page rail: its level (2 or 3), plain text,
    // and the anchor id Markdig's AutoIdentifiers stamps on the rendered element.
    internal readonly record struct Heading(int Level, string Text, string Id);

    // Extracts the ## / ### headings from a guide's markdown, in document order, through the shared
    // Pipeline so the ids line up with the rendered anchors. Demo markers are HTML comments, so Markdig
    // ignores them and they never pollute the chapter list.
    internal static IReadOnlyList<Heading> Headings(string source)
    {
        var doc = global::Markdig.Markdown.Parse(source, Pipeline);
        var headings = new List<Heading>();
        foreach (var block in doc.Descendants<HeadingBlock>())
        {
            if (block.Level is not (2 or 3))
            {
                continue;
            }

            var id = block.GetAttributes().Id;
            if (string.IsNullOrEmpty(id))
            {
                continue;
            }

            headings.Add(new Heading(block.Level, InlineText(block.Inline), id));
        }

        return headings;
    }

    // Flattens a heading's inline content to plain text (literal runs + inline `code` spans), dropping
    // emphasis/link markup — enough for a TOC label.
    private static string InlineText(ContainerInline? inline)
    {
        if (inline is null)
        {
            return "";
        }

        var sb = new StringBuilder();
        foreach (var node in inline.Descendants())
        {
            switch (node)
            {
                case LiteralInline literal:
                    sb.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    sb.Append(code.Content);
                    break;
            }
        }

        return sb.ToString().Trim();
    }

    // No match timeout on any of the four. Their input is the repository's own guides and Markdig's output for
    // them, never a visitor's text, and none can backtrack past the run it is scanning: no quantifier is nested
    // in another, and each one is followed by a character its own class leaves out. A timeout guarded nothing
    // and measured the machine instead — one Replace is ONE budget, which its evaluator spends too, so a second
    // covered highlighting every sample in a guide, and a busy core failed a render that was only slow.
    //
    // Matches an HTML-comment demo marker, e.g. `<!-- demo:binding-typed -->` (whitespace-tolerant).
    [GeneratedRegex(@"<!--\s*demo:\s*(?<key>[a-z0-9][a-z0-9-]*)\s*-->", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex DemoMarkerRegex();

    // Matches a relative href="path" with an optional "#fragment": not a scheme (https:, mailto:), not rooted,
    // not a bare "#fragment" — which needs no rewriting.
    [GeneratedRegex("href=\"(?![a-zA-Z][a-zA-Z0-9+.-]*:|/)(?<path>[^\"#]+)(?<frag>#[^\"]*)?\"", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex DocLinkRegex();

    // Markdig's image output, <img src="path" — relative only: not a scheme, not rooted, not a data: URI.
    [GeneratedRegex("<img src=\"(?![a-zA-Z][a-zA-Z0-9+.-]*:|/)(?<path>[^\"]+)\"", RegexOptions.None, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex DocImageRegex();

    // Markdig fenced-code output: <pre><code class="language-{info}">{HTML-encoded body}</code></pre>.
    // Non-greedy body; the body is HTML-encoded so a literal </code> can never appear inside it.
    [GeneratedRegex("<pre><code class=\"language-(?<lang>[^\"]+)\">(?<body>.*?)</code></pre>", RegexOptions.Singleline, matchTimeoutMilliseconds: Timeout.Infinite)]
    private static partial Regex CodeBlockRegex();
}
