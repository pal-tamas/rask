using System.ComponentModel;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Maps a <see cref="Pricing" /> as six columns — <c>Supplier_Gross</c>, <c>Supplier_Net</c>, <c>Supplier_Vat</c>,
///     <c>Supplier_GrossUnit</c>, <c>Supplier_NetUnit</c> and the one <c>Supplier_Currency</c> — and a
///     <see cref="Money" /> of one currency as one. Called by generated code and by
///     <see cref="MoneyBuilderExtensions.Money{TEntity}" />.
/// </summary>
/// <remarks>
///     Each amount is a column of its own, read through by a query: <c>t.Supplier.Vat.Amount</c> is
///     <c>Supplier_Vat</c>, so a sum, a filter and an order run in SQL. The amounts of a price hold no currency of their
///     own; the price gives them its one.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class PricingColumns
{
    private static readonly string[] Amounts =
        [nameof(Pricing.Gross), nameof(Pricing.Net), nameof(Pricing.Vat), nameof(Pricing.GrossUnit), nameof(Pricing.NetUnit)];

    /// <summary>Stores the price <paramref name="price" /> maps in the six columns named after <paramref name="column" />.</summary>
    /// <param name="price">The complex property that holds the price.</param>
    /// <param name="column">What its columns are named after: the property's own name, <c>Supplier</c>.</param>
    /// <returns>The same builder.</returns>
    public static ComplexPropertyBuilder<Pricing> Map(ComplexPropertyBuilder<Pricing> price, string column)
    {
        ArgumentNullException.ThrowIfNull(price);
        ArgumentException.ThrowIfNullOrEmpty(column);

        ValueObjectColumn.Held(
            ValueObjectColumn.Map(price.Property(p => p.Currency), static (Currency c) => c.Code),
            column + "_" + nameof(Pricing.Currency));

        // An amount is read back in no currency: the price's getter gives it the price's.
        var (converter, comparer) = Amount(static amount => new Money(amount, Currency.XXX));
        foreach (var amount in Amounts)
        {
            // EF Core first takes an amount for a money of its own, two columns; it is one column here.
            price.Ignore(amount);
            var property = price.Property<Money>(amount);
            property.HasConversion(converter, comparer);
            ValueObjectColumn.Held(property, column + "_" + amount);
        }

        return price;
    }

    /// <summary>The converter and comparer of a money column that holds only the amount, built back in one currency.</summary>
    internal static (ValueConverter<Money, decimal> Converter, ValueComparer<Money> Comparer) Amount(
        Expression<Func<decimal, Money>> build) =>
        (OneValueConverters.Part<Money, decimal>(static m => m.Amount, build),
            new ValueComparer<Money>(
                static (a, b) => a == null ? b == null : b != null && a.Amount == b.Amount,
                static m => m == null ? 0 : m.Amount.GetHashCode(),
                static m => m));
}
