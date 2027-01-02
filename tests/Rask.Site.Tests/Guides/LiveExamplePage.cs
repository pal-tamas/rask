using Rask.Site.Frame;

namespace Rask.Site.Tests.Guides;

/// <summary>A page of the docs with a live example between its text, and the example's code inside the example's box.</summary>
internal sealed partial class LiveExamplePage : Component
{
    private const string Address = "/docs/components/drawn";

    private int _pressed;

    protected override Component? Render() =>
        PublishedArticle.Title("Drawn").Lead("A page.").Address(Address).Plain(true).Headings([new SiteHeading(2, "usage", "Usage")]).Layout(
        [
            PagePiece.Address(Address).Name("0").Written(P["first"]),
            Div.Class("box")[
                Button.OnClick(() => _pressed++)[$"live {_pressed}"],
                PagePiece.Address(Address).Name("c0").Written(Div["code"])],
            PagePiece.Address(Address).Name("1").Written(P["second"])
        ]);
}
