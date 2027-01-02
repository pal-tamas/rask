using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>The kit's pages inside the documentation's frame.</summary>
[Route("components")]
[ParentRoute(typeof(DocsLayout))]
public sealed partial class KitDocsLayout : Component
{
    /// <inheritdoc />
    protected override Component? Render() => KitFrame[Outlet];
}
