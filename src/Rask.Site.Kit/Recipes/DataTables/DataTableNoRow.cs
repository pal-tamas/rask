namespace Rask.Site.Kit;

/// <summary>What a list says without a row: that there is none yet, or that what the address narrows it by leaves none.</summary>
public sealed partial class DataTableNoRow(RouteState route) : Component
{
    /// <summary>The query parameters that narrow nothing: the order, the page and its size.</summary>
    public required IReadOnlyList<string?> Own { get; set; }

    public Component? NothingYet { get; set; }

    public Component? NoMatch { get; set; }

    protected override Component? Render() =>
        (route.Query.Any(q => !string.IsNullOrEmpty(q.Value) && !Own.Contains(q.Key, StringComparer.OrdinalIgnoreCase)) ? NoMatch : null) ?? NothingYet ?? DataTableWords.NoRow;
}
