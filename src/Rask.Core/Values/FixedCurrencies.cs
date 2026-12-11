using System.Collections.Concurrent;
using System.Reflection;
using Rask.Core.Forms;

namespace Rask.Values;

// The money that is always of one currency — builder.Money(s => s.TotalSumEur, Currency.EUR) — by the aggregate and
// the member that holds it, so a form's field over that member shows the currency as text instead of a select.
// Filled as the data model is built; the kit reads it when it draws a Money field.
internal static class FixedCurrencies
{
    private static readonly ConcurrentDictionary<(Type Entity, string Member), Currency> Fixed = new();

    /// <summary>Records that <paramref name="entity" />'s <paramref name="member" /> is always <paramref name="currency" />.</summary>
    internal static void Fix(Type entity, string member, Currency currency) => Fixed[(entity, member)] = currency;

    /// <summary>
    ///     The one currency a field of <paramref name="model" /> named <paramref name="member" /> is always in: the
    ///     model's own member's, or the member of that name on the aggregate a form over an entry is over.
    /// </summary>
    internal static Currency? Of(Type model, string member)
    {
        if (Fixed.IsEmpty)
        {
            return null;
        }

        for (var type = model; type is not null; type = type.BaseType)
        {
            if (Fixed.TryGetValue((type, member), out var currency))
            {
                return currency;
            }
        }

        return model.GetCustomAttribute<FormOverAttribute>() is { Aggregate: var aggregate } && aggregate != model
            ? Of(aggregate, member)
            : null;
    }
}
