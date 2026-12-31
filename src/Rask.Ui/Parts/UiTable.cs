namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>Table</c>: a <c>&lt;table&gt;</c> in a box that scrolls sideways where it is too narrow.</para>
///     <para><b>Data Table</b></para>
///     <para>Sorting, paging and choosing rows are your app's: a component over these parts, written once.</para>
/// </remarks>
public sealed partial class UiTable : UiBlock
{
    /// <inheritdoc />
    protected override IDisposable? EnterChildrenScope() => ContextStack.Push(typeof(TableColumns), null, new TableColumns(TableColumns.Of(Children)));
}
