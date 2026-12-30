namespace Rask;

/// <summary>shadcn's <c>PaginationNext</c>.</summary>
public sealed partial class UiPaginationNext : Component
{
    /// <summary>The page after; none disables it.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Its words.</summary>
    public string? Text { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Ghost.Href(Href).Disabled(Href is not { Path: not null }).Drawn("pagination-link", UiLook.PaginationNext).Aria("label", Text ?? "Go to next page")[
            Span.Class(UiLook.PaginationNextText)[Text ?? "Next"], Lucide.ChevronRight];
}
