using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     A total of money over rows, in one statement: the aggregate of its amount column, and the least and greatest of its
///     currency column, which must be one — <c>SELECT SUM(local_gross_amount), MIN(local_gross_currency),
///     MAX(local_gross_currency)</c>.
/// </summary>
/// <remarks>
///     The money is any Rask stores: a <see cref="Money" /> of two columns, inside a value object too
///     (<c>t.Local.Gross</c>); an amount of a <see cref="Pricing" />, whose currency is the price's column; one of one
///     currency (<c>builder.Money(…)</c>), whose currency is known without asking. A row whose money is null is left out,
///     as SQL leaves out a NULL; no money at all is null, there being no currency to give a zero. Money of two currencies
///     is refused with <see cref="CurrencyMismatch" />, as adding them is.
/// </remarks>
/// <typeparam name="T">The rows' type.</typeparam>
internal static class MoneyTotals<T>
{
    // Per closed type by design: each is a method of Enumerable closed over the row type T.
#pragma warning disable S2743
    private static readonly MethodInfo Held = new Func<IEnumerable<T>, Func<T, bool>, int>(Enumerable.Count).Method;

    private static readonly MethodInfo Least = new Func<IEnumerable<T>, Func<T, Currency?>, Currency?>(Enumerable.Min<T, Currency?>).Method;

    private static readonly MethodInfo Greatest = new Func<IEnumerable<T>, Func<T, Currency?>, Currency?>(Enumerable.Max<T, Currency?>).Method;
#pragma warning restore S2743

    /// <summary>The <paramref name="total" /> of <paramref name="value" /> over <paramref name="rows" />.</summary>
    /// <param name="model">The model the rows are read by, which knows a column of one currency.</param>
    /// <param name="rows">The rows, filtered as the query says.</param>
    /// <param name="value">The money of each row: <c>t =&gt; t.Local.Gross</c>.</param>
    /// <param name="total">The aggregate.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The total in the money's currency; null when no row holds any.</returns>
    /// <exception cref="CurrencyMismatch">The rows hold money of two currencies.</exception>
    internal static async Task<Money?> Of(
        IModel model, IQueryable<T> rows, Expression<Func<T, Money?>> value, MoneyTotal total, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(value);
        var fixedCurrency = FixedMoneyColumns.Of(model, value.Body);
        var totalled = await rows.GroupBy(static _ => 1).Select(Totals(value, total, fixedCurrency))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return Read(totalled, fixedCurrency);
    }

    /// <summary>
    ///     <c>all =&gt; new MoneyTotalRow(all.Count(r =&gt; amount != null), all.Sum(r =&gt; amount), all.Min(r =&gt; currency),
    ///     all.Max(r =&gt; currency))</c>, the currencies left out for money of one known currency.
    /// </summary>
    internal static Expression<Func<IGrouping<int, T>, MoneyTotalRow>> Totals(Expression<Func<T, Money?>> value, MoneyTotal total, Currency? fixedCurrency)
    {
        ArgumentNullException.ThrowIfNull(value);
        var all = Expression.Parameter(typeof(IGrouping<int, T>), "all");
        var row = value.Parameters[0];
        var amount = Expression.Convert(Expression.Property(value.Body, MoneyMembers.AmountOf), typeof(decimal?));
        var currency = Expression.Lambda<Func<T, Currency?>>(Expression.Property(value.Body, MoneyMembers.CurrencyOf), row);
        var noCurrency = Expression.Constant(null, typeof(Currency));

        return Expression.Lambda<Func<IGrouping<int, T>, MoneyTotalRow>>(
            Expression.New(
                MoneyMembers.RowOf,
                Expression.Call(Held, all, Expression.Lambda<Func<T, bool>>(Expression.NotEqual(amount, Expression.Constant(null, typeof(decimal?))), row)),
                Expression.Call(Aggregate(total), all, Expression.Lambda<Func<T, decimal?>>(amount, row)),
                fixedCurrency is null ? Expression.Call(Least, all, currency) : noCurrency,
                fixedCurrency is null ? Expression.Call(Greatest, all, currency) : noCurrency),
            all);
    }

    private static Money? Read(MoneyTotalRow? totalled, Currency? fixedCurrency)
    {
        if (totalled is not { Held: > 0, Amount: { } amount })
        {
            return null;
        }

        if (fixedCurrency is not null)
        {
            return new Money(amount, fixedCurrency);
        }

        var (low, high) = (totalled.Low!, totalled.High!);
        return low.Equals(high) ? new Money(amount, low) : throw new CurrencyMismatch(low, high);
    }

    private static MethodInfo Aggregate(MoneyTotal total) =>
        total switch
        {
            MoneyTotal.Sum => new Func<IEnumerable<T>, Func<T, decimal?>, decimal?>(Enumerable.Sum).Method,
            MoneyTotal.Average => new Func<IEnumerable<T>, Func<T, decimal?>, decimal?>(Enumerable.Average).Method,
            MoneyTotal.Min => new Func<IEnumerable<T>, Func<T, decimal?>, decimal?>(Enumerable.Min).Method,
            _ => new Func<IEnumerable<T>, Func<T, decimal?>, decimal?>(Enumerable.Max).Method,
        };
}

/// <summary>The reflection handles of <see cref="Money" /> and the total's row, which do not depend on the rows' type.</summary>
internal static class MoneyMembers
{
    internal static readonly PropertyInfo AmountOf = typeof(Money).GetProperty(nameof(Money.Amount))!;

    internal static readonly PropertyInfo CurrencyOf = typeof(Money).GetProperty(nameof(Money.Currency))!;

    internal static readonly ConstructorInfo RowOf =
        ((NewExpression)((Expression<Func<int, decimal?, Currency?, Currency?, MoneyTotalRow>>)(
            (held, amount, low, high) => new MoneyTotalRow(held, amount, low, high))).Body).Constructor!;
}
