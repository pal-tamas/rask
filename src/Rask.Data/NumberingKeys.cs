using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>The rows of a numbering whose column names one of a set of keys: a <c>Same</c>'s parts of the fills renumbered.</summary>
internal static class NumberingKeys
{
    // Among<TKey>, opened from a real delegate, so the trimmer can follow it.
    private static readonly MethodInfo AmongMethod =
        ((Func<IEnumerable<object>, Expression, Expression>)Among<object>).Method.GetGenericMethodDefinition();

    /// <summary><c>wanted.Contains(column)</c>, the keys one parameter.</summary>
    internal static Expression Among<TKey>(IEnumerable<object> keys, Expression column)
    {
        var wanted = keys.Select(static key => (TKey)key).ToList();
        Expression<Func<TKey, bool>> named = value => wanted.Contains(value);
        return NumberingOrder.Rebind.To(named, column);
    }

    /// <summary>As <see cref="Among{TKey}" />, for a column of <paramref name="key" />, a reference's.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Closed over a reference's column type, a key type of the model, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "As above: the type argument is a mapped column's type.")]
    internal static Expression Among(Type key, IEnumerable<object> keys, Expression column) =>
        (Expression)AmongMethod.MakeGenericMethod(key).Invoke(null, [keys, column])!;
}
