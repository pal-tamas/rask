namespace Rask;

/// <summary>shadcn's <c>Table</c>: a <c>&lt;table&gt;</c> in a box that scrolls sideways where it is too narrow.</summary>
public sealed partial class UiTable : Component
{
    /// <summary>Classes for the table.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class(UiLook.TableContainer).Data("slot", "table-container")[Table.Class(UiLook.Table, Class).Data("slot", "table")[Children ?? []]];
}
