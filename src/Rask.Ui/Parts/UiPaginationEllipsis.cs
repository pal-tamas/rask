namespace Rask;

/// <summary>shadcn's <c>PaginationEllipsis</c>.</summary>
public sealed partial class UiPaginationEllipsis : Component
{
    /// <inheritdoc />
    protected override Component? Render() => Span.Aria("hidden", "true").Class(UiLook.PaginationEllipsis).Data("slot", "pagination-ellipsis")[Lucide.Ellipsis];
}
