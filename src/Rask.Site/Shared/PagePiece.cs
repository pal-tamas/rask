namespace Rask.Site;

/// <summary>
///     A piece of a page's text, wherever it stands in the page: between two live examples (<c>0</c>, <c>1</c>, …) or inside the box of one, as its code (<c>c0</c>).
///     Drawn within a <see cref="PublishedArticle" /> with a <c>Layout</c>, which has the pieces by then.
/// </summary>
internal sealed partial class PagePiece : Component
{
    /// <summary>The page's address.</summary>
    public required string Address { get; set; }

    /// <summary>The piece's name, once in the page.</summary>
    public required string Name { get; set; }

    /// <summary>What it says, where the app draws it itself; unset where it is fetched.</summary>
    public Component? Written { get; set; }

    private string? _html;

    // Asked for once: a page that stands as the publish wrote it has its text, and keeps an empty piece here from its first frame to its last, though the text is
    // known a moment later. An opaque element is never drawn into.
    /// <inheritdoc />
    protected override async Task OnMount() => _html = Written is null ? PageTexts.FindPieces(Address)?.Pieces.GetValueOrDefault(Name) : null;

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Key(Name).Id(PageTexts.PieceId(Address, Name)).Data("rask-opaque", "")[Written ?? (_html is null ? null : Raw.Value(_html))];
}
