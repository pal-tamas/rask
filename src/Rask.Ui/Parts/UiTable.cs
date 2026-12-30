namespace Rask;

/// <summary>shadcn's <c>Table</c>: a <c>&lt;table&gt;</c> in a box that scrolls sideways where it is too narrow.</summary>
/// <remarks>
///     <para><b>Data Table</b></para>
///     <para>Sorting, paging and choosing rows are your app's: a component over these parts, written once.</para>
/// </remarks>
public sealed partial class UiTable : Component
{
    /// <summary>Classes for the table.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Div.Class(UiLook.TableContainer).Data("slot", "table-container")[Table.Class(UiLook.Table, Class).Data("slot", "table")[Children ?? []]];
}
