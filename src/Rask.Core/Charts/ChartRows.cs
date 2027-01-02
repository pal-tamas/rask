namespace Rask.Core.Components;

/// <summary>The rows a chart draws, whatever they are.</summary>
public sealed class ChartRows
{
    internal ChartRows(IReadOnlyList<object?> all) => All = all;

    internal IReadOnlyList<object?> All { get; }

    internal static ChartRows Of<TRow>(IEnumerable<TRow> rows) => new([.. rows.Select(static row => (object?)row)]);
}
