using System.Linq.Expressions;
using System.Reflection;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Reads an amount of a <see cref="Pricing" /> in a query as the price's own currency: <c>Select(t =&gt; t.Supplier.Net)</c>
///     is <c>new Money(t.Supplier.Net.Amount, t.Supplier.Currency)</c>, both columns read in SQL.
/// </summary>
/// <remarks>
///     A price's amounts are columns of no currency (<see cref="PricingColumns" />): the price's getter gives a loaded one
///     its currency, and this does the same where a query reads an amount on its own instead of the price. An amount's
///     <c>.Amount</c> is left as it is: that is the column itself, which a filter, a sum and an order read; its
///     <c>.Currency</c> is the price's currency column.
/// </remarks>
internal sealed class PricingQueryRewrite : ExpressionVisitor
{
    internal static readonly PricingQueryRewrite Instance = new();

    private static readonly ConstructorInfo MoneyOf = typeof(Money).GetConstructor([typeof(decimal), typeof(Currency)])!;

    private static readonly PropertyInfo AmountOf = typeof(Money).GetProperty(nameof(Money.Amount))!;

    private static readonly PropertyInfo CurrencyOf = typeof(Pricing).GetProperty(nameof(Pricing.Currency))!;

    private static readonly PropertyInfo MoneyCurrency = typeof(Money).GetProperty(nameof(Money.Currency))!;

    private PricingQueryRewrite()
    {
    }

    protected override Expression VisitMember(MemberExpression node)
    {
        // t.Supplier.Vat.Amount: the column, as it is.
        if (node.Member == AmountOf && node.Expression is MemberExpression amount && IsAmount(amount))
        {
            return node.Update(amount.Update(Visit(amount.Expression)));
        }

        // t.Supplier.Vat.Currency: the price's currency column, the one its amounts are in.
        if (node.Member == MoneyCurrency && node.Expression is MemberExpression priced && IsAmount(priced))
        {
            return Expression.Property(Visit(priced.Expression)!, CurrencyOf);
        }

        // t.Supplier.Vat: the column's amount, in the price's currency.
        if (IsAmount(node))
        {
            var price = Visit(node.Expression)!;
            return Expression.New(MoneyOf, Expression.Property(node.Update(price), AmountOf), Expression.Property(price, CurrencyOf));
        }

        return base.VisitMember(node);
    }

    private static bool IsAmount(MemberExpression member) =>
        member is { Member: PropertyInfo { DeclaringType: var declaring } property, Expression: not null } &&
        declaring == typeof(Pricing) && property.PropertyType == typeof(Money);
}
