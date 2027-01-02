using Rask.Site.Frame;

namespace Rask.Site.Kit;

/// <summary>A card of the front page, with the way to its code in its corner: shown as the pointer or the keyboard is at it, and always where there is no pointer.</summary>
public sealed partial class KitCard : Component
{
    /// <summary>What its code is found under.</summary>
    public required string Name { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class("group/code relative w-full")[
            Children ?? [],
            Ui.Button.Outline.Xs.Class("absolute -top-2.5 right-3 z-10 bg-background opacity-0 shadow-xs transition-opacity group-hover/code:opacity-100 focus-visible:opacity-100 pointer-coarse:opacity-100").Href(SiteAddress.Link("/ui/cards") + "#" + Name)[
                Lucide.CodeXml, "View code"]];
}
