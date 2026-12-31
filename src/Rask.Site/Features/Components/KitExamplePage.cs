using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>An example alone: what the frame of a page shows of one that needs a window of its own.</summary>
[Route("/ui/view/{name}")]
public sealed partial class KitExamplePage : Component
{
    public string Name { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override Component? HeadAssets => [Title[Name], Meta.Name("robots").Content("noindex")];

    /// <inheritdoc />
    protected override Component? Render() => Div.Data("kit", "")[Div.Class("min-h-svh bg-background text-foreground")[KitExampleOf.Name(Name)]];
}
