using Rask.Site.Kit;

namespace Parcels.Docs;

/// <summary>A page of the kit, as the site draws it: what the pictures and the journeys go over.</summary>
[Route("/docs/{Name}")]
public sealed partial class DocPage : Component
{
    public required string Name { get; set; }

    protected override Component? Render() => Main.Class("p-4 md:p-6")[KitPage.Name(Name).Address(name => Routes.DocPage(name)).View(name => Routes.DocView(name))];
}

/// <summary>The kit's first page, and its menu.</summary>
[Route("/docs")]
public sealed partial class DocIndex : Component
{
    protected override Component? Render() =>
        Main.Class("flex gap-10 p-4 md:p-6")[Aside.Class("w-56 shrink-0 max-md:hidden")[KitMenu.Address(name => Routes.DocPage(name))], KitIndex.Address(name => Routes.DocPage(name))];
}

/// <summary>An example alone.</summary>
[Route("/view/{Name}")]
public sealed partial class DocView : Component
{
    public required string Name { get; set; }

    protected override Component? Render() => Div.Data("example", Name)[KitExampleOf.Name(Name)];
}
