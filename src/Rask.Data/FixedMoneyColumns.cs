using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     The currency of each money column that holds only its amount — <c>builder.Money(s =&gt; s.TotalEur, Currency.EUR)</c>
///     — by the converter it is stored through, which the read face's property shares: a total of such a column knows its
///     currency without asking the database for one.
/// </summary>
internal static class FixedMoneyColumns
{
    private static readonly ConditionalWeakTable<ValueConverter, Currency> Currencies = new();

    /// <summary>Records that a column stored through <paramref name="converter" /> is always <paramref name="currency" />.</summary>
    internal static void Fix(ValueConverter converter, Currency currency) => Currencies.AddOrUpdate(converter, currency);

    /// <summary>
    ///     The one currency <paramref name="money" /> — a property of the row, <c>s =&gt; s.TotalEur</c> — is always in, or
    ///     null when it is stored with a currency of its own (a <see cref="Money" />'s two columns, a price's amount).
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "The row type is a parameter's type of an expression over a model entity, which the model keeps; this runs server-side in EF paths only.")]
    internal static Currency? Of(IModel model, Expression money) =>
        money is MemberExpression { Expression: ParameterExpression row, Member: var member }
        && model.FindEntityType(row.Type)?.FindProperty(member.Name)?.GetValueConverter() is { } converter
        && Currencies.TryGetValue(converter, out var currency)
            ? currency
            : null;
}
