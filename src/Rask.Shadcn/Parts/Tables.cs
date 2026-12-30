namespace Rask.Shadcn;

/// <summary>shadcn's <c>Table</c>: a <c>&lt;table&gt;</c> in a box that scrolls sideways where it is too narrow.</summary>
public sealed partial class UiTable : Component
{
    /// <summary>Classes for the table.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class(Look.TableContainer).Data("slot", "table-container")[Table.Class(Look.Table, Class).Data("slot", "table")[Children ?? []]];
}

/// <summary>shadcn's <c>PaginationLink</c>: a page of the list.</summary>
public sealed partial class UiPaginationLink : Component
{
    /// <summary>The page's address.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Whether it is the page shown.</summary>
    public bool? IsActive { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Icon.Variant(IsActive == true ? Ui.ButtonVariant.Outline : Ui.ButtonVariant.Ghost).Href(Href).Drawn("pagination-link", Look.PaginationLink)
            .Data("active", IsActive == true ? "true" : "false").Aria("current", IsActive == true ? "page" : null)[Children ?? []];
}

/// <summary>shadcn's <c>PaginationPrevious</c>.</summary>
public sealed partial class UiPaginationPrevious : Component
{
    /// <summary>The page before; none disables it.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Its words.</summary>
    public string? Text { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Ghost.Href(Href).Disabled(Href is not { Path: not null }).Drawn("pagination-link", Look.PaginationPrevious).Aria("label", Text ?? "Go to previous page")[
            Lucide.ChevronLeft, Span.Class(Look.PaginationPreviousText)[Text ?? "Previous"]];
}

/// <summary>shadcn's <c>PaginationNext</c>.</summary>
public sealed partial class UiPaginationNext : Component
{
    /// <summary>The page after; none disables it.</summary>
    public RouteUrl? Href { get; set; }

    /// <summary>Its words.</summary>
    public string? Text { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Button.Ghost.Href(Href).Disabled(Href is not { Path: not null }).Drawn("pagination-link", Look.PaginationNext).Aria("label", Text ?? "Go to next page")[
            Span.Class(Look.PaginationNextText)[Text ?? "Next"], Lucide.ChevronRight];
}

/// <summary>shadcn's <c>PaginationEllipsis</c>.</summary>
public sealed partial class UiPaginationEllipsis : Component
{
    /// <inheritdoc />
    protected override Component? Render() => Span.Aria("hidden", "true").Class(Look.PaginationEllipsis).Data("slot", "pagination-ellipsis")[Lucide.Ellipsis];
}
