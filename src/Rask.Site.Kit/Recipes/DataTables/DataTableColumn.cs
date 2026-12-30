namespace Rask.Site.Kit;

/// <summary>A column of the app's table: its heading, and what a row shows under it.</summary>
public sealed record DataTableColumn<TRow>(string Key, string? Heading, Func<TRow, Component?> Cells)
{
    /// <summary>What the menu of columns calls it; null for one that can't be hidden.</summary>
    internal string? Name { get; init; }

    internal string? Classes { get; init; }

    internal bool IsSortable { get; init; }

    internal Enum? SortsBy { get; init; }

    /// <summary>What a row's member holds, to sort the rows at hand by.</summary>
    internal Func<TRow, object?>? Value { get; init; }

    /// <summary>In place of a heading, over the rows of the page: the box that chooses them all.</summary>
    internal Func<IReadOnlyList<TRow>, Component?>? HeadingOver { get; init; }

    internal Func<TRow, bool>? IsChosen { get; init; }

    /// <summary>What a row shows here, in place of the member's own text.</summary>
    public DataTableColumn<TRow> Cell(Func<TRow, Component?> cell) => this with { Cells = cell };

    /// <summary>The words over it, in place of the member's own name.</summary>
    public DataTableColumn<TRow> Header(string heading) => this with { Heading = heading, Name = heading };

    /// <summary>Classes for its heading and its cells: a width, or <c>max-sm:hidden</c>.</summary>
    public DataTableColumn<TRow> Class(string classes) => this with { Classes = Classes is null ? classes : Classes + " " + classes };

    /// <summary>A press on its heading sorts the rows at hand, and the next one turns them round.</summary>
    public DataTableColumn<TRow> Sortable() => this with { IsSortable = true };

    /// <summary>A press on its heading sorts by a member of the page's own enum, which the page's query orders by.</summary>
    public DataTableColumn<TRow> Sortable<TSort>(TSort column) where TSort : struct, Enum => this with { IsSortable = true, SortsBy = column };
}
