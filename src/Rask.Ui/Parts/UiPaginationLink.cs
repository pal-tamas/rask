namespace Rask;

/// <summary>shadcn's <c>PaginationLink</c>: a page of the list.</summary>
public sealed partial class UiPaginationLink : Component
{
    /// <summary>The page's address.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Whether it is the page shown.</summary>
    public bool? IsActive { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Icon.Variant(IsActive == true ? Ui.ButtonVariant.Outline : Ui.ButtonVariant.Ghost).Href(Href).Drawn("pagination-link", UiLook.PaginationLink)
            .Data("active", IsActive == true ? "true" : "false").Aria("current", IsActive == true ? "page" : null)[Children ?? []];
}
