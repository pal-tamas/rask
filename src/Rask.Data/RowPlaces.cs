using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>
///     Where each row of one save sits on its aggregate's form — <c>""</c> for the root, <c>"Parts[2]."</c> for a child —
///     and the order the form shows them in: what decides which of two rows a refusal between them is told under.
/// </summary>
/// <remarks>Each aggregate's places are read once (<see cref="RowPaths" />), however many of its rows are asked about.</remarks>
/// <param name="context">The context being saved.</param>
internal sealed class RowPlaces(DbContext context)
{
    private readonly Dictionary<object, RowPaths> _roots = new(ReferenceEqualityComparer.Instance);

    /// <summary>The form's order of two places: the root first, a child by its place — <c>Parts[10]</c> after <c>Parts[9]</c>.</summary>
    internal static IComparer<string> Order { get; } = new PlaceOrder();

    /// <summary>The place of <paramref name="row" />; <c>""</c> for a root, or a row no tracked aggregate holds — each under its row in a save of many.</summary>
    internal string Of(EntityEntry row)
    {
        if (row.Entity is IAggregate)
        {
            return SavedRows.PlaceOf(context, row.Entity);
        }

        if (AuditingInterceptor.RootOf(context, row) is not { } root)
        {
            return "";
        }

        if (!_roots.TryGetValue(root.Entity, out var paths))
        {
            _roots[root.Entity] = paths = RowPaths.Of(root.Metadata, root.Entity);
        }

        return SavedRows.PlaceOf(context, root.Entity) + paths.Of(row.Entity);
    }

    // Character by character, a run of digits as the number it is.
    private sealed class PlaceOrder : IComparer<string>
    {
        public int Compare(string? x, string? y)
        {
            if (x is null || y is null)
            {
                return string.CompareOrdinal(x, y);
            }

            var (i, j) = (0, 0);
            while (i < x.Length && j < y.Length)
            {
                if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
                {
                    var compared = Number(x, ref i).CompareTo(Number(y, ref j));
                    if (compared != 0)
                    {
                        return compared;
                    }

                    continue;
                }

                if (x[i] != y[j])
                {
                    return x[i].CompareTo(y[j]);
                }

                (i, j) = (i + 1, j + 1);
            }

            return (x.Length - i).CompareTo(y.Length - j);
        }

        private static long Number(string text, ref int at)
        {
            long number = 0;
            for (; at < text.Length && char.IsAsciiDigit(text[at]); at++)
            {
                number = unchecked((number * 10) + (text[at] - '0'));
            }

            return number;
        }
    }
}
