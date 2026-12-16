using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Values;

namespace Rask.Data;

/// <summary>Stores a <see cref="Money" /> that is always one currency in one column.</summary>
public static class MoneyBuilderExtensions
{
    /// <summary>
    ///     Stores <paramref name="member" /> — money always of <paramref name="currency" /> — as its amount alone, in the
    ///     one column named after the property: <c>builder.Money(s =&gt; s.TotalSumEur, Currency.EUR)</c> keeps
    ///     <c>TotalSumEur</c> a <c>decimal</c> column, with no currency column beside it.
    /// </summary>
    /// <typeparam name="TEntity">The entity.</typeparam>
    /// <param name="builder">The entity's builder, in its <c>Configure</c>.</param>
    /// <param name="member">The property that holds the money: <c>s =&gt; s.TotalSumEur</c>; it may be optional.</param>
    /// <param name="currency">The one currency it is always of.</param>
    /// <returns>The same builder, to chain.</returns>
    /// <remarks>
    ///     A row reads it back in <paramref name="currency" />; a save of money of another currency is refused with
    ///     <see cref="CurrencyMismatch" />, before anything is written. A query reads <c>s.TotalSumEur.Amount</c> as the
    ///     column. Without this call, money is stored in two columns, <c>TotalSumEur_Amount</c> and
    ///     <c>TotalSumEur_Currency</c>.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="member" /> is not a property of the entity.</exception>
    public static EntityTypeBuilder<TEntity> Money<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        this EntityTypeBuilder<TEntity> builder, Expression<Func<TEntity, Money?>> member, Currency currency)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(member);
        ArgumentNullException.ThrowIfNull(currency);

        var name = member.Body is MemberExpression { Member: var property } access && access.Expression == member.Parameters[0]
            ? property.Name
            : throw new ArgumentException($"'{member}' is not a property of the entity: name the one that holds the money, as in s => s.Total.", nameof(member));

        // Mapped as a value object of several values by default (Amount, Currency); here it is one column instead.
        if (builder.Metadata.FindComplexProperty(name) is { } complex)
        {
            builder.Metadata.RemoveComplexProperty(complex);
        }

        var (_, comparer) = PricingColumns.Amount(amount => new Money(amount, currency));
        var converter = OneValueConverters.Part<Money, decimal>(
            money => Checked(money, currency).Amount, amount => new Money(amount, currency), typeof(Money).GetProperty(nameof(Values.Money.Amount)));
        builder.Property<Money>(name).HasConversion(converter, comparer);
        FixedMoneyColumns.Fix(converter, currency);

        // A form's field over this member shows the currency as text, with no select to pick another.
        FixedCurrencies.Fix(typeof(TEntity), name, currency);
        return builder;
    }

    // Only money of its currency is written: another is refused before the row is saved, never stored as this one.
    private static Money Checked(Money money, Currency currency) =>
        money.Currency.Equals(currency) ? money : throw new CurrencyMismatch(currency, money.Currency);
}
