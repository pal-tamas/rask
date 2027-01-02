namespace Rask.Site.Tests.Guides;

/// <summary>A page that writes a piece and hands it to what draws it, as a page of the docs hands its layout to <see cref="PublishedArticle" />.</summary>
internal sealed partial class HeldPiecePage : Component
{
    public required string Address { get; set; }

    public bool Stands { get; set; }

    protected override Component? Render() => HeldPiece.Address(Address).Stands(Stands).Layout(PagePiece.Address(Address).Name("0"));
}
