namespace Rask;

/// <summary>shadcn's <c>PaginationNext</c>.</summary>
public sealed partial class UiPaginationNext : Component
{
    /// <summary>The page after; none disables it.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Its words.</summary>
    public string? Text { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Runs when it is pressed, for a page that turns its rows where it stands.</summary>
    public Callback OnClick { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        PageStep.Of(Ui.Button.Ghost, Href, OnClick, Class, UiLook.PaginationNext).Aria("label", Text ?? RaskStrings.Get(RaskString.PaginationNextLabel, "Go to next page"))[
            Span.Class(UiLook.PaginationNextText)[Text ?? RaskStrings.Get(RaskString.PaginationNextText, "Next")], Lucide.ChevronRight];
}
