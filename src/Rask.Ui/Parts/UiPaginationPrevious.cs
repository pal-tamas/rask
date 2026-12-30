namespace Rask;

/// <summary>shadcn's <c>PaginationPrevious</c>.</summary>
public sealed partial class UiPaginationPrevious : Component
{
    /// <summary>The page before; none disables it.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Its words.</summary>
    public string? Text { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Ghost.Href(Href).Disabled(Href is not { Path: not null }).Drawn("pagination-link", UiLook.PaginationPrevious).Aria("label", Text ?? RaskStrings.Get(RaskString.PaginationPreviousLabel, "Go to previous page"))[
            Lucide.ChevronLeft, Span.Class(UiLook.PaginationPreviousText)[Text ?? RaskStrings.Get(RaskString.PaginationPreviousText, "Previous")]];
}
