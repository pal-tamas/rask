using Rask.Core.Routing;
using Rask.Site.Frame;
using Rask.Site.Kit;

namespace Rask.Site.Pages;

/// <summary>The cards of the home page, each over the code that draws it.</summary>
[Route("/ui/cards")]
public sealed partial class CardsPage : Component
{
    protected override Component? HeadAssets => PageMeta.For("The cards of the home page in C#" + PageMeta.TitleSuffix, "Sixteen cards drawn with Rask.Ui, shadcn/ui's components in C#, each over the code that draws it, ready to copy into your app.", Routes.CardsPage());

    protected override Component? Render() => Div.Data("kit", "")[
        Div.Class("min-h-dvh bg-background text-foreground")[
            SiteBar.Address(SiteRoutes.Of).Menu(false),
            Main.Class("mx-auto flex max-w-3xl flex-col gap-8 px-4 py-10")[H1.Class("font-sans! text-3xl font-semibold tracking-tight")["The cards, and their code"], KitCardCodes]]];
}
