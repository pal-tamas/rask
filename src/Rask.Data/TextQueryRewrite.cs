using System.Linq.Expressions;
using System.Reflection;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Reads a <see cref="Text" />'s own <c>Contains</c>, <c>StartsWith</c> and <c>EndsWith</c> in a query as its value's:
///     <c>Driver.Where(d =&gt; d.Name.Contains(typed))</c> is <c>d.Name.Value.Contains(typed)</c>, the column's
///     <c>LIKE</c> — as <c>Loosely()</c> is read as the column's collation.
/// </summary>
/// <remarks>
///     The value is the column (<see cref="ValueObjectMemberTranslator" />), so the text's search is the database's on
///     every provider, by the column's collation, as a <c>string</c> column's is.
/// </remarks>
internal sealed class TextQueryRewrite : ExpressionVisitor
{
    /// <summary>The one instance: it holds nothing.</summary>
    public static readonly TextQueryRewrite Instance = new();

    private static readonly PropertyInfo Value = typeof(Text).GetProperty(nameof(Text.Value))!;

    // string's own one-argument searches: the very calls EF Core translates to LIKE.
    private static readonly MethodInfo Contains = typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!;

    private static readonly MethodInfo StartsWith = typeof(string).GetMethod(nameof(string.StartsWith), [typeof(string)])!;

    private static readonly MethodInfo EndsWith = typeof(string).GetMethod(nameof(string.EndsWith), [typeof(string)])!;

    private TextQueryRewrite()
    {
    }

    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node is { Object: { } text, Arguments: [var typed] } && node.Method.DeclaringType == typeof(Text) &&
            Searched(node.Method.Name) is { } search)
        {
            return Expression.Call(Expression.Property(Visit(text), Value), search, Visit(typed));
        }

        return base.VisitMethodCall(node);
    }

    private static MethodInfo? Searched(string name) => name switch
    {
        nameof(Text.Contains) => Contains,
        nameof(Text.StartsWith) => StartsWith,
        nameof(Text.EndsWith) => EndsWith,
        _ => null,
    };
}
