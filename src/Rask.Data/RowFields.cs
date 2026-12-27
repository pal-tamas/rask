using System.Globalization;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     How a failure of one of many rows names its fields: <c>[17].Number</c> for row 17's <c>Number</c>, <c>[17]</c> for the
///     row as a whole — put on (<see cref="Under" />) and taken off again (<see cref="ByRow" />).
/// </summary>
internal static class RowFields
{
    /// <summary>What leads to a field of row <paramref name="index" />: <c>[17].</c></summary>
    internal static string Place(int index) => string.Create(CultureInfo.InvariantCulture, $"[{index}].");

    /// <summary><paramref name="failure" />, its fields named under row <paramref name="index" />.</summary>
    internal static FieldFailure Under(int index, FieldFailure failure)
    {
        var place = Place(index);
        return failure with
        {
            Fields = failure.Fields.Count == 0 ? [place[..^1]] : [.. failure.Fields.Select(Named)],
            Marked = failure.Marked is null ? null : [.. failure.Marked.Select(Named)],
        };

        // `[17].Lines[2].Quantity`, and `[17][2].Number` for a row that is a list itself.
        string Named(string field) => field.StartsWith('[') ? place[..^1] + field : place + field;
    }

    /// <summary>
    ///     The failures of a save of many rows, by the row each is about, its fields as that row's own form names them. One
    ///     about several rows is told to each. Null when a failure names no row, so the refusal is nobody's to split.
    /// </summary>
    internal static SortedDictionary<int, List<FieldFailure>>? ByRow(IReadOnlyList<FieldFailure> failures)
    {
        var rows = new SortedDictionary<int, List<FieldFailure>>();
        foreach (var failure in failures)
        {
            var fields = failure.Fields.Select(Split).ToList();
            var marked = (failure.Marked ?? []).Select(Split).ToList();
            if (fields.Count == 0 || fields.Concat(marked).Any(static f => f.Row is null))
            {
                return null;
            }

            foreach (var row in fields.Concat(marked).Select(static f => f.Row!.Value).Distinct())
            {
                if (!rows.TryGetValue(row, out var told))
                {
                    rows[row] = told = [];
                }

                List<string> own = [.. Of(marked, row)];
                told.Add(failure with { Fields = [.. Of(fields, row)], Marked = own.Count > 0 ? own : null });
            }
        }

        return rows;
    }

    private static IEnumerable<string> Of(IEnumerable<(int? Row, string Field)> fields, int row) =>
        fields.Where(f => f.Row == row && f.Field.Length > 0).Select(static f => f.Field);

    // `[17].Number` → (17, "Number"), `[17]` → (17, ""), anything else → no row.
    private static (int? Row, string Field) Split(string field)
    {
        var end = field.StartsWith('[') ? field.IndexOf(']', StringComparison.Ordinal) : -1;
        return end > 1 && int.TryParse(field.AsSpan(1, end - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var row)
            ? (row, field[(end + 1)..].TrimStart('.'))
            : (null, field);
    }
}
