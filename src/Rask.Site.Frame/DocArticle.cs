namespace Rask.Site.Frame;

/// <summary>
///     A page of the documentation as shadcn's own site sets it: the title and its one sentence, the page's text, the pages before and after it, and "On This Page"
///     beside it. What the page says goes between the brackets.
/// </summary>
public sealed partial class DocArticle : Component
{
    private const string Text =
        "[&_pre:not([tabindex])]:my-5 [&_pre:not([tabindex])]:overflow-x-auto [&_pre:not([tabindex])]:rounded-xl [&_pre:not([tabindex])]:border [&_pre:not([tabindex])]:bg-muted/40 [&_pre:not([tabindex])]:p-4 [&_pre:not([tabindex])]:font-mono [&_pre:not([tabindex])]:text-[0.8125rem] [&_pre:not([tabindex])]:leading-6 "
        + "[&_h2]:mt-10 [&_h2]:scroll-mt-20 [&_h2]:text-xl [&_h2]:font-semibold [&_h2]:tracking-tight [&_h3]:mt-8 [&_h3]:scroll-mt-20 [&_h3]:font-semibold [&_h3]:tracking-tight "
        + "[&_p]:leading-7 [&_p]:mb-4 [&_ul]:mb-4 [&_ul]:ml-6 [&_ul]:list-disc [&_ol]:mb-4 [&_ol]:ml-6 [&_ol]:list-decimal [&_li]:mt-1.5 [&_a]:font-medium [&_a]:underline [&_a]:underline-offset-4 "
        + "[&_:not(pre)>code]:rounded-md [&_:not(pre)>code]:bg-muted [&_:not(pre)>code]:px-[0.3rem] [&_:not(pre)>code]:py-[0.2rem] [&_:not(pre)>code]:font-mono [&_:not(pre)>code]:text-[0.8rem] "
        + "[&_table]:my-4 [&_table]:block [&_table]:overflow-x-auto [&_table]:text-sm [&_tr]:border-b [&_th]:px-3 [&_th]:py-2 [&_th]:text-left [&_th]:font-medium [&_td]:px-3 [&_td]:py-2 [&_td]:align-top";

    /// <summary>The page's name.</summary>
    public required string Title { get; set; }

    /// <summary>What it is, in one sentence.</summary>
    public required string Lead { get; set; }

    /// <summary>Its sections, for "On This Page".</summary>
    public IReadOnlyList<SiteHeading>? Headings { get; set; }

    /// <summary>What stands beside the page in place of <see cref="Headings" />: their list, written already.</summary>
    public Component? Sections { get; set; }

    /// <summary>The page's own address, as <see cref="Link" /> takes it: a link to one of its sections and to its Markdown go under it.</summary>
    public required string Address { get; set; }

    /// <summary>The link to one of the site's addresses, as <see cref="SiteTabs.Address" /> takes it.</summary>
    public required Func<string, RouteUrl> Link { get; set; }

    /// <summary>The page before this one, if any.</summary>
    public SiteLink? Before { get; set; }

    /// <summary>The page after this one, if any.</summary>
    public SiteLink? After { get; set; }

    /// <summary>Whether the page's own text is drawn by the page (the kit's, which set their own), and not styled here.</summary>
    public bool? Plain { get; set; }

    // Once per page. Works before the app is alive, as the theme button does: fetches the page's Markdown and puts it on the clipboard.
    private const string Copies = """
        (function(){if(window.raskCopyPage)return;window.raskCopyPage=true;
        document.addEventListener('click',function(e){
          var b=e.target.closest&&e.target.closest('[data-copy-page]');if(!b)return;
          fetch(b.dataset.copyPage).then(function(r){return r.text();}).then(function(t){return navigator.clipboard.writeText(t);}).then(function(){
            b.setAttribute('data-copied','');setTimeout(function(){b.removeAttribute('data-copied');},1500);});
        });})();
        """;

    /// <inheritdoc />
    protected override Component? HeadAssets => Script[Raw.Value(Copies)];

    // Keyed, so that another page is another element: in one that stayed, a lead of a line less above the reader would move him by that line as he comes back,
    // for the browser holds on to what it knows (scroll anchoring).
    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Key(Address).Class("flex min-w-0 flex-1 gap-10 lg:pl-8")[
            Article.Class("mx-auto min-w-0 max-w-[40rem] flex-1 pt-6 pb-24 xl:pt-10")[
                Header.Class("flex flex-col gap-2")[
                    Div.Class("flex items-start justify-between gap-4")[
                        H1.Class("text-3xl font-semibold tracking-tight")[Title],
                        Div.Class("flex shrink-0 gap-2 pt-1 max-sm:hidden")[
                            Ui.Button.Secondary.Sm.Data("copy-page", Link(Address).Path.TrimEnd('/') + ".md")[
                                Lucide.Copy.Class("in-data-copied:hidden"), Lucide.Check.Class("hidden in-data-copied:block"), "Copy Page"],
                            Step(Before, Lucide.ArrowLeft, "Previous"), Step(After, Lucide.ArrowRight, "Next")]],
                    P.Class("text-[0.9375rem] text-muted-foreground sm:text-base")[Lead]],
                Div.Class(Plain == true ? "mt-8" : "mt-8 text-[0.9375rem]").Class(Plain == true ? null : Text)[Children ?? []],
                Nav.Class("mt-14 flex justify-between gap-4").Aria("label", "Pages before and after")[
                    Before is null ? Span : Ui.Button.Secondary.Sm.Href(Link(Before.Address))[Lucide.ArrowLeft, Before.Name],
                    After is null ? null : Ui.Button.Secondary.Sm.Href(Link(After.Address))[After.Name, Lucide.ArrowRight]]],
            Aside.Class("sticky top-14 h-[calc(100svh-3.5rem)] w-52 shrink-0 self-start overflow-y-auto pt-10 text-sm max-xl:hidden")[
                Sections ?? (Headings is null ? null : DocSections.Headings(Headings).Address(Address).Link(Link))]];

    private Component? Step(SiteLink? to, LucideIcon icon, string word) =>
        to is null ? null : Ui.Button.Secondary.IconSm.Href(Link(to.Address)).Aria("label", $"{word}: {to.Name}")[icon];
}
