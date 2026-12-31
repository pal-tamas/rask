using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using Rask.Values;

namespace Rask;

/// <summary>What a list page does to rows it holds in memory, in the words of a query: the order its address names, and one page of them.</summary>
public static class RowListExtensions
{
    /// <summary>
    ///     The rows by the member the address names, <c>?sort=name</c>, whichever the reader chose:
    ///     <c>rates.OrderBy(Sort, Dir).ThenBy(r =&gt; r.Code)</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Texts, countries and currencies come in the order of the visitor's language (<see cref="TextOrder.Current" />), countries and
    ///         currencies by their names; a value object by the value it holds.
    ///     </para>
    ///     <para>
    ///         No name, or one the row has no such member for, leaves the rows as they come: a <c>ThenBy</c> after it is their order, or decides
    ///         between equal ones where an <c>OrderBy</c> came before.
    ///     </para>
    /// </remarks>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The rows.</param>
    /// <param name="name">A member of the row, in any case, as the page's <c>[QueryParam] string? Sort</c> holds it.</param>
    /// <param name="direction">The direction, as the page's <c>[QueryParam] SortDirection Dir</c> holds it.</param>
    /// <returns>The rows, ordered.</returns>
    public static IOrderedEnumerable<T> OrderBy<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(
        this IEnumerable<T> rows, string? name, SortDirection direction)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (direction is not (SortDirection.Ascending or SortDirection.Descending))
        {
            throw new ArgumentOutOfRangeException(nameof(direction), direction, "A sort runs SortDirection.Ascending or SortDirection.Descending.");
        }

        var member = string.IsNullOrEmpty(name)
            ? null
            : Array.Find(typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance), property => Orders(property, name));
        if (member is null)
        {
            return rows as IOrderedEnumerable<T> ?? rows.OrderBy(static _ => 0);
        }

        var order = new KeyOrder(TextOrder.Current);
        return direction == SortDirection.Descending
            ? rows.OrderByDescending(row => KeyOf(member.GetValue(row)), order)
            : rows.OrderBy(row => KeyOf(member.GetValue(row)), order);
    }

    /// <summary>Page <paramref name="number" /> of the rows, <paramref name="size" /> to a page, and how many there are in all: <c>rates.OrderBy(Sort, Dir).Paginate(Page, 15)</c>.</summary>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The rows, in their order.</param>
    /// <param name="number">Which page, counted from one; below one is the first, past the last the last.</param>
    /// <param name="size">How many rows a page holds.</param>
    /// <returns>The page: its rows, the total, its number and its size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size" /> is below one.</exception>
    public static RowPage<T> Paginate<T>(this IEnumerable<T> rows, int number, int size)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        var all = rows as IReadOnlyList<T> ?? [.. rows];
        var last = Math.Max(1, (int)(((long)all.Count + size - 1) / size));
        var page = Math.Clamp(number, 1, last);
        return new RowPage<T>([.. all.Skip((page - 1) * size).Take(size)], all.Count, page, size);
    }

    private static bool Orders(PropertyInfo property, string name)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        return string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)
               && property.GetIndexParameters().Length == 0
               && (typeof(IComparable).IsAssignableFrom(type) || typeof(Value).IsAssignableFrom(type) || type == typeof(Country) || type == typeof(Currency));
    }

    // What a value is ordered by: a text the reader sees, or the value itself.
    private static object? KeyOf(object? value) => value switch
    {
        Country country => country.DisplayName(),
        Currency currency => currency.DisplayName(),
        Value and IConvertible held => held.GetTypeCode() switch
        {
            TypeCode.Object => value is IComparable ? value : value.ToString(),
            TypeCode.String => held.ToString(CultureInfo.InvariantCulture),
            TypeCode.DateTime => held.ToDateTime(CultureInfo.InvariantCulture),
            TypeCode.Boolean => held.ToBoolean(CultureInfo.InvariantCulture),
            _ => held.ToDecimal(CultureInfo.InvariantCulture),
        },
        _ => value,
    };

    private sealed class KeyOrder(StringComparer texts) : IComparer<object?>
    {
        public int Compare(object? x, object? y) => x is string one && y is string other ? texts.Compare(one, other) : Comparer<object?>.Default.Compare(x, y);
    }
}
