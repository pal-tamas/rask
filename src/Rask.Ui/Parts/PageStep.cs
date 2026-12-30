namespace Rask;

/// <summary>What the links of a row of pages share: an address to go to, or something to run where the page stands. With neither there is no page that way.</summary>
internal static class PageStep
{
    internal static UiButton Of(UiButton button, RouteUrl? href, Callback pressed, string? classes, string look)
    {
        var step = button.Class(classes).Disabled(href is not { Path: not null } && !pressed.HasValue).Drawn("pagination-link", look);
        step = href is { Path: not null } ? step.Href(href) : step;
        return pressed.HasValue ? step.OnClick(pressed) : step;
    }
}
