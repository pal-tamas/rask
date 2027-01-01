namespace Rask.Site.Kit;

/// <summary>The kit's first page: what it is and how it is written, from its own C#, and every component by name.</summary>
public sealed partial class KitIndex : Component
{
    /// <summary>The address of a page of the kit by its name.</summary>
    public required Func<string, RouteUrl> Address { get; set; }

    protected override Component? Render() =>
        Article.Class("mx-auto min-w-0 max-w-[40rem] flex-1 pt-6 pb-24 xl:pt-10 lg:pl-8")[
            H1.Class("mb-2 text-3xl font-semibold tracking-tight")[KitPages.Introduction.Title],
            P.Class("mb-8 text-muted-foreground sm:text-base")[KitPages.Introduction.Description],
            KitDocument.Name(KitPages.Introduction.Address).Markdown(KitPages.Body(KitPages.Introduction.Address)).Address(Address).View(Address),
            H2.Class("mt-10 mb-4 text-xl font-medium tracking-tight").Id("components")["Components"],
            Ul.Class("grid gap-x-8 gap-y-3 sm:grid-cols-2 md:grid-cols-3")[
                KitPages.All.Where(static page => page.IsComponent).Select(page => Li.Key(page.Address)[Ui.Button.Link.Class("h-auto p-0 text-base").Href(Address.Invoke(page.Address))[page.Title]])]
        ];
}
