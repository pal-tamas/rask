using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

/// <summary>A filter by a value the reader may have left out: <c>.Where(Name, (d, name) =&gt; d.Name.Value.Contains(name))</c>.</summary>
internal static class GivenFilter
{
    /// <summary>The rows <paramref name="predicate" /> lets through with <paramref name="value" />; null when there is no value to filter by.</summary>
    /// <remarks>The value is a parameter of the SQL, as a captured variable is, so one plan serves every value.</remarks>
    internal static Expression<Func<T, bool>>? Of<T, TValue>(TValue? value, Expression<Func<T, TValue, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (value is null || value is IEnumerable items and not string && !items.Cast<object?>().Any())
        {
            return null;
        }

        var held = Expression.Field(Expression.Constant(new StrongBox<TValue>(value)), Box<TValue>.Value);
        return Expression.Lambda<Func<T, bool>>(
            ReplacingExpressionVisitor.Replace(predicate.Parameters[1], held, predicate.Body), predicate.Parameters[0]);
    }

    /// <summary><see cref="Of{T, TValue}" /> for a text, handed on trimmed; one of only spaces is no text.</summary>
    internal static Expression<Func<T, bool>>? OfText<T>(string? value, Expression<Func<T, string, bool>> predicate) =>
        Of(string.IsNullOrWhiteSpace(value) ? null : value.Trim(), predicate);

    private static class Box<TValue>
    {
        internal static readonly FieldInfo Value = typeof(StrongBox<TValue>).GetField(nameof(StrongBox<TValue>.Value))!;
    }
}
