using System.ComponentModel;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>A filter by a value the reader may have left out, on any query of rows: a read face's <c>AsQueryable()</c>, an EF Core set.</summary>
public static class ListQueryableExtensions
{
    /// <summary>What the compiler says of an order named by the address on rows that were not selected.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public const string SelectFirst =
        "The address could name any column here, one the page never shows too, and its order gives hidden values away. "
        + "Select the row the page shows first: Product.Select(p => new ProductRow(…)).OrderBy(Sort, Dir).";

    /// <summary>Refused as it is compiled: select the row the page shows first, off the read face itself.</summary>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <param name="name">What the address names.</param>
    /// <param name="direction">The direction.</param>
    /// <returns>Nothing: it does not compile.</returns>
#pragma warning disable S1133 // refused for good, not on its way out
    [Obsolete(SelectFirst, true)]
#pragma warning restore S1133
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static IOrderedQueryable<T> OrderBy<T>(this IQueryable<T> rows, string? name, SortDirection direction) =>
        throw new NotSupportedException(SelectFirst);

    /// <summary>Page <paramref name="number" /> of the rows, <paramref name="size" /> to a page, and how many there are in all, read from the database.</summary>
    /// <inheritdoc cref="ModelQuery{TEntity}.Paginate(int, int, CancellationToken)" />
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query, in its order; a table's rows that tie on it come in the order of their key.</param>
    /// <param name="number">Which page, counted from one; below one is the first.</param>
    /// <param name="size">How many rows a page holds.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    public static Task<RowPage<T>> Paginate<T>(this IQueryable<T> rows, int number, int size, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var token = Ambient.Or(cancellationToken);
        return RowPaging.Read(number, size, skip => RowPaging.Stable(rows).Skip(skip).Take(size).ToListAsync(token), () => rows.CountAsync(token));
    }

    /// <inheritdoc cref="ModelQuery{TEntity}.Where(string, Expression{Func{TEntity, string, bool}})" />
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <param name="value">The text, as the page read it from its address or a field.</param>
    /// <param name="predicate">Which rows it lets through; the text comes to it trimmed.</param>
    public static IQueryable<T> Where<T>(this IQueryable<T> rows, string? value, Expression<Func<T, string, bool>> predicate) =>
        Narrowed(rows, GivenFilter.OfText(value, predicate));

    /// <inheritdoc cref="ModelQuery{TEntity}.Where{TValue}(TValue, Expression{Func{TEntity, TValue, bool}})" />
    /// <typeparam name="T">A row.</typeparam>
    /// <typeparam name="TValue">The value: a value object, a list, anything held by reference.</typeparam>
    /// <param name="rows">The query.</param>
    /// <param name="value">The value, or null for none.</param>
    /// <param name="predicate">Which rows it lets through.</param>
    public static IQueryable<T> Where<T, TValue>(this IQueryable<T> rows, TValue? value, Expression<Func<T, TValue, bool>> predicate)
        where TValue : class =>
        Narrowed(rows, GivenFilter.Of(value, predicate));

    /// <inheritdoc cref="ModelQuery{TEntity}.Where{TValue}(Nullable{TValue}, Expression{Func{TEntity, TValue, bool}})" />
    /// <typeparam name="T">A row.</typeparam>
    /// <typeparam name="TValue">The value: a number, a date, an enum, a typed id.</typeparam>
    /// <param name="rows">The query.</param>
    /// <param name="value">The value, or null for none.</param>
    /// <param name="predicate">Which rows it lets through.</param>
    public static IQueryable<T> Where<T, TValue>(this IQueryable<T> rows, TValue? value, Expression<Func<T, TValue, bool>> predicate)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Narrowed(rows, value is { } held ? GivenFilter.Of(held, predicate) : null);
    }

    private static IQueryable<T> Narrowed<T>(IQueryable<T> rows, Expression<Func<T, bool>>? given)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return given is null ? rows : rows.Where(given);
    }
}
