using System.Globalization;
using Rask.Core.Components;
using Rask.Site.Features;

namespace Rask.Site;

// The narrative-guide chrome around a single guide's prose. Given a slug it reads docs/{slug}.md and
// lays it out as a classic docs page: a slim version/source banner, a numbered "Chapters" table of
// contents built from the guide's headings, the guide body (Markdown, which mounts any inline demos),
// a sticky "On this page" rail that scroll-spies the current section, and prev/next book-navigation
// following the GuideCatalog order. Both tables of contents are NavLinks to sections of this page: the
// framework's section spy (data-rask-nav-spy) lights the one being read, a click is the browser's own
// fragment move, and the scroll is smooth by CSS (GuideChrome.css) — no script of the site's own and no
// round trip on either transport.
public sealed partial class GuideChrome : Component
{
    // Slug is a required factory param (non-nullable, no initializer) assigned by Rask after
    // construction, so the CS8618 on the property is expected — same shape as CodeSample.
#pragma warning disable CS8618
    // Required positional param: the guide slug, e.g. "routing".
    public string Slug { get; set; }
#pragma warning restore CS8618

    protected override Component? Render()
    {
        if (GuideCatalog.Elsewhere.TryGetValue(Slug, out var place))
        {
            return
            [
                BackLink(),
                P[
                    "This page is gone. Its subject is in ",
                    GuideCatalog.Find(place) is { } guide
                        ? NavLink.Href(PageMeta.LinkTo(Routes.GuidePage(place)))[guide.Title]
                        : A.Href($"{SiteIdentity.Repository}/blob/main/{place}")[place],
                    "."
                ]
            ];
        }

        var source = GuideCatalog.ReadMarkdown(Slug);
        if (source is null)
        {
            return
            [
                BackLink(),
                Ui.Callout.Warning.Icon(Ui.IconName.ExclamationCircle).Role("alert").Heading($"No guide found for “{Slug}”.")
            ];
        }

        // Qualified: `Markdown` the entry is in scope here and wins the simple name, so the static
        // helper on the component type has to be named through its namespace.
        var headings = global::Rask.Site.Markdown.Headings(source);
        var (prev, next) = Adjacent(Slug);

        return Div.Class("guide")[
            Banner(),
            BackLink(),
            Chapters(headings),
            Div.Class("guide-layout")[
                // The doc's own path, which its relative links are relative to.
                Div.Class("guide-content")[Markdown.Source(source).SourcePath(GuideCatalog.SourcePath(Slug))],
                OnThisPage(headings)
            ],
            PrevNext(prev, next)
        ];
    }

    private static Component BackLink() =>
        NavLink
            .Href(PageMeta.LinkTo(Routes.GuidesIndexPage()))
            .ActiveClass("")
            .Class("inline-flex items-center mb-3 no-underline text-sm guide-backlink")[
            Ui.Icon.Name(Ui.IconName.ArrowLeft).Class("size-5 me-1"), "All guides"
        ];

    private Component Banner() =>
        Div.Class("guide-banner")[
            Ui.Icon.Name(Ui.IconName.InformationCircle).Class("size-5 me-2"),
            Span[$"You're reading the Rask v{RaskVersion.Current} guides.", Updated()],
            A
                .Href($"{SiteIdentity.Repository}/blob/main/{Features.GuideCatalog.RepositoryPath(Slug)}")
                .Target("_blank")
                .Rel("noopener")
                .Class("guide-banner-src")[
                Ui.Icon.Name(Ui.IconName.CodeBracket).Class("size-5 me-1"), "View source"
            ]
        ];

    // When this guide last changed, in words and as a <time> — the same date the structured data's
    // dateModified and the sitemap's <lastmod> carry. A machine-readable date with no visible one beside it is
    // the combination search engines are told to distrust, and a reader deciding whether a page is stale
    // wants the answer too. Nothing at all when the build could not ask git: no date beats an invented one.
    private Component? Updated() =>
        GuideHistory.LastModified(Slug) is { } date
            ?
            [
                " Updated ",
                Time.DateTime(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))[
                    date.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)
                ],
                "."
            ]
            : null;

    // The numbered Chapters TOC: each ## is a chapter; the ### under it become a nested sub-list. Mirrors
    // the "Chapters" box at the top of each guide.
    private Component? Chapters(IReadOnlyList<Markdown.Heading> headings)
    {
        if (headings.Count == 0)
        {
            return null;
        }

        var chapters = new List<Component>();
        for (var i = 0; i < headings.Count; i++)
        {
            if (headings[i].Level != 2)
            {
                continue;
            }

            var subs = new List<Component>();
            for (var j = i + 1; j < headings.Count && headings[j].Level == 3; j++)
            {
                subs.Add(Li.Key(headings[j].Id)[Anchor(headings[j], "guide-chapter-sublink")]);
            }

            chapters.Add(Li.Key(headings[i].Id)[
                subs.Count == 0
                    ? Anchor(headings[i], "guide-chapter-link")
                    : [
                        Anchor(headings[i], "guide-chapter-link"),
                        Ol.Class("guide-chapters-sub")[subs]
                    ]
            ]);
        }

        return Nav.Class("guide-chapters").Aria("label", "Chapters")[
            Div.Class("guide-chapters-title")["Chapters"],
            Ol.Class("guide-chapters-list")[chapters]
        ];
    }

    // The sticky secondary rail; the section spy marks the link of the section being read `.active`.
    private Component? OnThisPage(IReadOnlyList<Markdown.Heading> headings)
    {
        if (headings.Count == 0)
        {
            return null;
        }

        return Aside.Class("guide-onthispage")[
            Nav
                .Class("guide-onthispage-inner")
                .Aria("label", "On this page")[
                Div.Class("guide-onthispage-title")["On this page"],
                Ul.Class("guide-onthispage-list")[
                    headings.Select(h => Li
                        .Key(h.Id)
                        .Class(h.Level == 3 ? "guide-onthispage-sub" : null)[
                        Anchor(h, "guide-onthispage-link")
                    ])
                ]
            ]
        ];
    }

    // A link to a section of this guide, by the page's own address: a bare "#id" would resolve against the
    // document's <base href>, not the page. NavLink hands its active class to the section spy.
    private Component Anchor(Markdown.Heading h, string cssClass) =>
        NavLink.Href($"{PageMeta.LinkTo(Routes.GuidePage(Slug))}#{h.Id}").Class(cssClass)[h.Text];

    private static Component? PrevNext(GuideEntry? prev, GuideEntry? next)
    {
        if (prev is null && next is null)
        {
            return null;
        }

        return Nav
            .Class("guide-prevnext")
            .Aria("label", "Guide navigation")[
            prev is null
                ? Span.Class("guide-prevnext-spacer")
                : NavLink
                    .Href(PageMeta.LinkTo(Routes.GuidePage(prev.Slug)))
                    .ActiveClass("")
                    .Class("guide-prevnext-link guide-prevnext-prev")[
                    Ui.Icon.Name(Ui.IconName.ArrowLeft).Class("size-5 me-2"),
                    Span.Class("guide-prevnext-body")[
                        Span.Class("guide-prevnext-label")["Previous"],
                        Span.Class("guide-prevnext-title")[prev.Title]
                    ]
                ],
            next is null
                ? Span.Class("guide-prevnext-spacer")
                : NavLink
                    .Href(PageMeta.LinkTo(Routes.GuidePage(next.Slug)))
                    .ActiveClass("")
                    .Class("guide-prevnext-link guide-prevnext-next")[
                    Span.Class("guide-prevnext-body")[
                        Span.Class("guide-prevnext-label")["Next"],
                        Span.Class("guide-prevnext-title")[next.Title]
                    ],
                    Ui.Icon.Name(Ui.IconName.ArrowRight).Class("size-5 ms-2")
                ]
        ];
    }

    // The previous/next guide in reading order: GuideCatalog.All flattened by GroupOrder. Kept here (not
    // in GuideCatalog) so the ordering logic sits with the chrome that uses it, and stays unit-testable.
    internal static (GuideEntry? Prev, GuideEntry? Next) Adjacent(string slug)
    {
        var ordered = ReadingOrder();
        var index = -1;
        for (var i = 0; i < ordered.Count; i++)
        {
            if (string.Equals(ordered[i].Slug, slug, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            return (null, null);
        }

        return (index > 0 ? ordered[index - 1] : null,
            index < ordered.Count - 1 ? ordered[index + 1] : null);
    }

    // The guides in reading order: by GroupOrder, then original catalog order within a group. A guide in
    // no known group sorts after the known groups but keeps its relative order.
    internal static IReadOnlyList<GuideEntry> ReadingOrder()
    {
        var order = GuideCatalog.GroupOrder;
        return GuideCatalog.All
            .Select((entry, i) => (entry, i))
            .OrderBy(t =>
            {
                var g = Array.IndexOf(order, t.entry.Group);
                return g < 0 ? order.Length : g;
            })
            .ThenBy(t => t.i)
            .Select(t => t.entry)
            .ToArray();
    }
}
