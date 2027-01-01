using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Pages;

/// <summary>A block alone, as the frame of its preview shows it.</summary>
[Route("/blocks/view/{name}")]
public sealed partial class BlockPage : Component
{
    /// <summary>Its name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override Component? HeadAssets => [Title[Name], Meta.Name("robots").Content("noindex")];

    /// <inheritdoc />
    protected override Component? Render() => Div.Data("kit", "")[Div.Class("min-h-svh bg-background text-foreground [&_:is(h1,h2,h3)]:font-sans!")[ // the site's own headings have a face of their own
        KitBlockOf.Name(Name)]];
}
