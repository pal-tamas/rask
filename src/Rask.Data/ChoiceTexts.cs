using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>
///     A picker's words read off a value object of text — <c>c =&gt; c.Name</c>, a <c>DriverName</c> — as the text it holds:
///     <c>c =&gt; c.Name.Value</c>, which a query reads straight from the column.
/// </summary>
internal static class ChoiceTexts
{
    private static readonly PropertyInfo HeldText = typeof(Text).GetProperty(nameof(Text.Value))!;

    /// <summary><paramref name="text" />, reading the text its value object holds.</summary>
    /// <typeparam name="TRow">The read face.</typeparam>
    /// <param name="text">The value object a row shows: <c>c =&gt; c.Name</c>.</param>
    /// <returns><c>c =&gt; c.Name.Value</c>.</returns>
    public static Expression<Func<TRow, string>> Held<TRow>(Expression<Func<TRow, Text>> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Expression.Lambda<Func<TRow, string>>(Expression.Property(Unconverted(text.Body), HeldText), text.Parameters);
    }

    /// <summary><paramref name="detail" />, reading the text its value object holds; null for none.</summary>
    /// <typeparam name="TRow">The read face.</typeparam>
    /// <param name="detail">The value object under the words: <c>c =&gt; c.City</c>, or null.</param>
    /// <returns><c>c =&gt; c.City.Value</c>, or null.</returns>
    public static Expression<Func<TRow, string?>>? HeldOrNone<TRow>(Expression<Func<TRow, Text?>>? detail) =>
        detail is null
            ? null
            : Expression.Lambda<Func<TRow, string?>>(Expression.Property(Unconverted(detail.Body), HeldText), detail.Parameters);

    // `(Text)c.Name` is c.Name: the column the query reads the text of.
    private static Expression Unconverted(Expression body) =>
        body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.TypeAs } convert && typeof(Text).IsAssignableFrom(convert.Operand.Type)
            ? Unconverted(convert.Operand)
            : body;
}
