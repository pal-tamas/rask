namespace Rask;

/// <summary>shadcn's <c>PaginationPrevious</c>.</summary>
public sealed partial class UiPaginationPrevious : Component
{
    /// <summary>The page before; none disables it.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Its words.</summary>
    public string? Text { get; set; }

    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <summary>Runs when it is pressed, for a page that turns its rows where it stands.</summary>
    public Callback OnClick { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        PageStep.Of(Ui.Button.Ghost, Href, OnClick, Class, UiLook.PaginationPrevious).Aria("label", Text ?? RaskStrings.Get(RaskString.PaginationPreviousLabel, "Go to previous page"))[
            Lucide.ChevronLeft, Span.Class(UiLook.PaginationPreviousText)[Text ?? RaskStrings.Get(RaskString.PaginationPreviousText, "Previous")]];
}
