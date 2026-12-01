using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;

namespace Rask.Data;

/// <summary>
///     What a query asks, as a value: the expressions it is made of, and every value they close over as it is when the
///     question is taken — so two queries a page builds in two renders are equal when they would read the same rows, and
///     not once a list they filter by holds other ids, even when it is the same list filled in between.
/// </summary>
/// <remarks>
///     A captured collection is compared by its items, a captured query by its own question, anything else by
///     <see cref="object.Equals(object?)" />.
/// </remarks>
internal sealed class QueryQuestion : IEquatable<QueryQuestion>
{
    private readonly string _shape;
    private readonly object?[] _values;

    private QueryQuestion(string shape, object?[] values) => (_shape, _values) = (shape, values);

    /// <summary>The question <paramref name="parts" /> ask together, taken now; a null part is one that is not there.</summary>
    /// <param name="parts">The query's expression, and the lambdas read over its rows.</param>
    /// <returns>The question.</returns>
    internal static QueryQuestion Of(params ReadOnlySpan<Expression?> parts)
    {
        var shape = new StringBuilder();
        var values = new QuestionValues();
        foreach (var part in parts)
        {
            shape.Append(part?.ToString() ?? "-").Append('\n');
            if (part is not null)
            {
                values.Visit(part);
            }
        }

        return new QueryQuestion(shape.ToString(), [.. values.Taken]);
    }

    /// <inheritdoc />
    public bool Equals(QueryQuestion? other) =>
        other is not null && string.Equals(_shape, other._shape, StringComparison.Ordinal) && Same(_values, other._values);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as QueryQuestion);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_shape);

    private static bool Same(object?[] one, object?[] other)
    {
        if (one.Length != other.Length)
        {
            return false;
        }

        for (var i = 0; i < one.Length; i++)
        {
            if (!Same(one[i], other[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool Same(object? one, object? other) =>
        one is object?[] items && other is object?[] others ? Same(items, others) : Equals(one, other);

    // Every value the expressions read from outside their rows: a constant, or a member chain over one (a closure's
    // captured local, a component's field), read as it is now.
    private sealed class QuestionValues : ExpressionVisitor
    {
        internal List<object?> Taken { get; } = [];

        protected override Expression VisitConstant(ConstantExpression node)
        {
            Taken.Add(Held(node.Value));
            return node;
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (!Captured(node, out var value))
            {
                return base.VisitMember(node);
            }

            Taken.Add(Held(value));
            return node;
        }

        // A member read off a constant or a static, through any members between: its value, or null where one is null.
        private static bool Captured(MemberExpression node, out object? value)
        {
            value = null;
            object? target;
            switch (node.Expression)
            {
                case null:
                    target = null;
                    break;
                case ConstantExpression constant:
                    target = constant.Value;
                    break;
                case MemberExpression inner when Captured(inner, out var innerValue):
                    target = innerValue;
                    break;
                default:
                    return false;
            }

            if (target is null && node.Expression is not null)
            {
                return true;
            }

            value = node.Member switch
            {
                FieldInfo field => field.GetValue(target),
                PropertyInfo property => property.GetValue(target),
                _ => null,
            };
            return true;
        }

        // A value as it is now: a collection by its items (a query is never run for its rows), a query by its question.
        private static object? Held(object? value) => value switch
        {
            null or string => value,
            IAskedQuery query => Of(query.Asked),
            IQueryable => value,
            IEnumerable items => items.Cast<object?>().Select(Held).ToArray(),
            _ => value,
        };
    }
}
