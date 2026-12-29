using System.Collections;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Rask.Core;

namespace Rask.Data;

/// <summary>
///     What a query asks, as a value: the expressions it is made of, and every value they close over as it is when the
///     question is taken — so two queries a page builds in two renders are equal when they would read the same rows, and
///     not once a list they filter by holds other ids, even when it is the same list filled in between.
/// </summary>
/// <remarks>
///     A captured collection or tuple is compared by its items, a captured query and a captured expression by their own
///     question — an <c>Expression&lt;Func&lt;…&gt;&gt;</c> a method hands out is a new object every time it is called, and
///     asks the same thing —, anything else by <see cref="object.Equals(object?)" />.
/// </remarks>
internal sealed class QueryQuestion : IEquatable<QueryQuestion>, IComparedQuestion
{
    // An expression may close over itself, or over one that does: past this deep it is compared as an object.
    private const int Deepest = 16;

    private readonly string _shape;
    private readonly object?[] _values;

    // Where each value was read, for the log to name: written out only when it is asked.
    private readonly Expression[] _read;

    private QueryQuestion(string shape, object?[] values, Expression[] read) => (_shape, _values, _read) = (shape, values, read);

    /// <summary>The question <paramref name="parts" /> ask together, taken now; a null part is one that is not there.</summary>
    /// <param name="parts">The query's expression, and the lambdas read over its rows.</param>
    /// <returns>The question.</returns>
    internal static QueryQuestion Of(params ReadOnlySpan<Expression?> parts) => Of(0, parts);

    private static QueryQuestion Of(int depth, params ReadOnlySpan<Expression?> parts)
    {
        var shape = new StringBuilder();
        var values = new QuestionValues(depth);
        foreach (var part in parts)
        {
            shape.Append(part?.ToString() ?? "-").Append('\n');
            if (part is not null)
            {
                values.Visit(part);
            }
        }

        return new QueryQuestion(shape.ToString(), [.. values.Taken], [.. values.Read]);
    }

    /// <inheritdoc />
    public string? DiffersFrom(object? before)
    {
        if (before is not QueryQuestion other)
        {
            return null;
        }

        if (!string.Equals(_shape, other._shape, StringComparison.Ordinal) || _values.Length != other._values.Length)
        {
            return "the query itself";
        }

        for (var i = 0; i < _values.Length; i++)
        {
            if (!Same(_values[i], other._values[i]))
            {
                var name = Written(_read[i]);
                return (_values[i] as QueryQuestion)?.DiffersFrom(other._values[i]) is { } inner ? $"{inner}, in {name}" : name;
            }
        }

        return null;
    }

    // A value's place as the page wrote it: `Clock.Now`, a captured variable, a member of one.
    private static string Written(Expression read)
    {
        List<string> names = [];
        var at = read;
        while (at is MemberExpression member)
        {
            // The compiler keeps `this` in a closure under a name of its own.
            if (!member.Member.Name.StartsWith('<'))
            {
                names.Insert(0, member.Member.Name);
            }

            if (member.Expression is null && member.Member.DeclaringType is { } type)
            {
                names.Insert(0, type.Name);
            }

            at = member.Expression;
        }

        return names.Count == 0 ? "a value it holds" : string.Join('.', names);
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
    private sealed class QuestionValues(int depth) : ExpressionVisitor
    {
        internal List<object?> Taken { get; } = [];

        internal List<Expression> Read { get; } = [];

        protected override Expression VisitConstant(ConstantExpression node)
        {
            Take(node, node.Value);
            return node;
        }

        protected override Expression VisitMember(MemberExpression node)
        {
            if (!Captured(node, out var value))
            {
                return base.VisitMember(node);
            }

            Take(node, value);
            return node;
        }

        private void Take(Expression from, object? value)
        {
            Taken.Add(Held(value));
            Read.Add(from);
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

        // A value as it is now: a collection and a tuple by their items (a query is never run for its rows), a query and
        // an expression by their question.
        private object? Held(object? value) => value switch
        {
            null or string => value,
            _ when depth >= Deepest => value,
            IAskedQuery query => Of(depth + 1, query.Asked),
            Expression expression => Of(depth + 1, expression),
            IQueryable query => Table(query) ? value : Of(depth + 1, query.Expression),
            ITuple tuple => Enumerable.Range(0, tuple.Length).Select(at => Held(tuple[at])).ToArray(),
            IDictionary pairs => new[] { Held(pairs.Keys), Held(pairs.Values) },
            IEnumerable items => items.Cast<object?>().Select(Held).ToArray(),
            _ => value,
        };

        // A query that stands for its rows themselves: its expression is the query, and asks nothing more.
        private static bool Table(IQueryable query) => query.Expression is ConstantExpression { Value: { } itself } && ReferenceEquals(itself, query);
    }
}
