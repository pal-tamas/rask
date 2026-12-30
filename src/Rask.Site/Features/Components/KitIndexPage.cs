using Rask.Core.Routing;
using Rask.Site.Kit;

namespace Rask.Site.Features.Components;

/// <summary>The UI tab's front page: what the kit is, and every component of it.</summary>
[Route("")]
[ParentRoute(typeof(KitDocsLayout))]
public sealed partial class KitIndexPage : Component
{
    /// <inheritdoc />
    protected override Component? HeadAssets => PageMeta.For(
        "Rask.Ui: shadcn/ui components in C#" + PageMeta.TitleSuffix,
        "shadcn/ui's components as typed C# for ASP.NET Core and WebAssembly: the same parts, names, look and examples, with no npm and no JavaScript to write.",
        Routes.KitIndexPage());

    /// <inheritdoc />
    protected override Component? Render() => KitIndex.Address(KitDocs.Page);
}
