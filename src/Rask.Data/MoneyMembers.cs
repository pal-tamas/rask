using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>The reflection handles of <see cref="Money" /> and the total's row, which do not depend on the rows' type.</summary>
internal static class MoneyMembers
{
    internal static readonly PropertyInfo AmountOf = typeof(Money).GetProperty(nameof(Money.Amount))!;

    internal static readonly PropertyInfo CurrencyOf = typeof(Money).GetProperty(nameof(Money.Currency))!;

    internal static readonly ConstructorInfo RowOf =
        ((NewExpression)((Expression<Func<int, decimal?, Currency?, Currency?, MoneyTotalRow>>)(
            (held, amount, low, high) => new MoneyTotalRow(held, amount, low, high))).Body).Constructor!;
}
