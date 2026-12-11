using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>
///     A numbering's lambdas as text the migration snapshot can keep and compare (<see cref="NumberedMigration" />): the
///     same rules read the same whatever the lambdas' parameters are called, and a captured local reads as its value — the
///     compiler's name for the closure that holds it changes from build to build.
/// </summary>
internal static class NumberingRules
{
    /// <summary><paramref name="lambda" /> as text: <c>p0 =&gt; p0.Pistol</c>.</summary>
    internal static string Text(LambdaExpression lambda) => new Plain().Visit(lambda).ToString();

    /// <summary><paramref name="expression" /> with every captured local read as the constant it holds.</summary>
    internal static Expression Inlined(Expression expression) => new Captured().Visit(expression);

    private class Captured : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node) =>
            node.Expression is ConstantExpression closure
                ? Expression.Constant(ValueOf(node, closure.Value), node.Type)
                : base.VisitMember(node);

        // The value a closure's field or property holds now: the lambda was handed it in the model's Configure.
        private static object? ValueOf(MemberExpression member, object? closure) => member.Member switch
        {
            FieldInfo field => field.GetValue(closure),
            PropertyInfo property => property.GetValue(closure),
            _ => throw new NotSupportedException($"{member} is neither a field nor a property."),
        };
    }

    private sealed class Plain : Captured
    {
        private readonly Dictionary<ParameterExpression, ParameterExpression> _named = [];

        protected override Expression VisitParameter(ParameterExpression node)
        {
            if (!_named.TryGetValue(node, out var named))
            {
                named = Expression.Parameter(node.Type, "p" + _named.Count.ToString(CultureInfo.InvariantCulture));
                _named[node] = named;
            }

            return named;
        }
    }
}
