namespace Rask;

/// <summary>A column of a <c>Ui.DataTable</c>: its heading, and what a row shows under it.</summary>
/// <typeparam name="TRow">A row.</typeparam>
public sealed class DataTableColumn<TRow>
{
    private readonly MemberText? _member;
    private readonly Func<TRow, object?>? _value;

    internal DataTableColumn(string key, Component? heading, Func<TRow, Component?> cell) => (Key, Heading, Drawn) = (key, heading, cell);

    internal DataTableColumn(MemberText member, Func<TRow, object?> value)
        : this(member.Name, member.Label, row => member.Text(value(row)))
    {
        (_member, _value) = (member, value);
        AtEnd = member.IsNumber;
    }

    internal string Key { get; }

    internal Component? Heading { get; private set; }

    /// <summary>What the menu of columns calls it; null for one that can't be hidden.</summary>
    internal string? Name { get; init; }

    internal Func<TRow, Component?> Drawn { get; private set; }

    internal bool AtEnd { get; private set; }

    internal string? Classes { get; private set; }

    internal bool IsSortable { get; private set; }

    internal Enum? SortsBy { get; private set; }

    /// <summary>The boxes that choose rows, in place of a heading.</summary>
    internal Func<IReadOnlyList<TRow>, Component?>? HeadingOver { get; init; }

    internal Func<TRow, bool>? IsChosen { get; init; }

    internal object? ValueOf(TRow row) => _value is null ? null : MemberText.Unwrapped(_value(row));

    internal bool HasValue => _member is not null;

    /// <summary>What a row shows here, in place of the member's own text.</summary>
    /// <param name="cell">Draws it from the row.</param>
    /// <returns>This column.</returns>
    public DataTableColumn<TRow> Cell(Func<TRow, Component?> cell)
    {
        Drawn = cell;
        return this;
    }

    /// <summary>The words over it, in place of the member's own name.</summary>
    /// <param name="heading">The words.</param>
    /// <returns>This column.</returns>
    public DataTableColumn<TRow> Header(string heading) => new(Key, heading, Drawn, this);

    /// <summary>Classes for its heading and its cells: a width, or <c>max-sm:hidden</c>.</summary>
    /// <param name="classes">The classes.</param>
    /// <returns>This column.</returns>
    public DataTableColumn<TRow> Class(string classes)
    {
        Classes = classes;
        return this;
    }

    /// <summary>Its values keep to the end of the column, as a number's do by themselves.</summary>
    /// <returns>This column.</returns>
    public DataTableColumn<TRow> End()
    {
        AtEnd = true;
        return this;
    }

    /// <summary>A press on its heading sorts the rows the table holds, and the next one turns them round.</summary>
    /// <returns>This column.</returns>
    public DataTableColumn<TRow> Sortable()
    {
        IsSortable = true;
        return this;
    }

    /// <summary>A press on its heading sorts by <paramref name="column" />, a member of the page's own enum: see <c>SortIn</c>.</summary>
    /// <typeparam name="TSort">The page's enum of columns.</typeparam>
    /// <param name="column">The column the page's query orders by.</param>
    /// <returns>This column.</returns>
    public DataTableColumn<TRow> Sortable<TSort>(TSort column) where TSort : struct, Enum
    {
        (IsSortable, SortsBy) = (true, column);
        return this;
    }

    private DataTableColumn(string key, string heading, Func<TRow, Component?> cell, DataTableColumn<TRow> of)
        : this(key, heading, cell)
    {
        (_member, _value, Name, AtEnd, Classes, IsSortable, SortsBy) = (of._member, of._value, heading, of.AtEnd, of.Classes, of.IsSortable, of.SortsBy);
    }
}
