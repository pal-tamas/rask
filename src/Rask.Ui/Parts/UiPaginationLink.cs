namespace Rask;

/// <summary>shadcn's <c>PaginationLink</c>: a page of the list.</summary>
public sealed partial class UiPaginationLink : Component
{
    /// <summary>The page's address.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Whether it is the page shown.</summary>
    public bool? IsActive { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Runs when it is pressed, for a page that turns its rows where it stands.</summary>
    public Callback OnClick { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        PageStep.Of(Ui.Button.Icon.Variant(IsActive == true ? Ui.ButtonVariant.Outline : Ui.ButtonVariant.Ghost), Href, OnClick, Class, UiLook.PaginationLink)
            .Data("active", IsActive == true ? "true" : "false").Aria(Pairs.Of(Pairs.When(IsActive == true, "current", "page")))[Children ?? []];
}
