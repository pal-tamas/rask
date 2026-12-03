using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>
///     The condition a <c>Problem.When(() =&gt; HeldBy != null, "…")</c> carries, turned from a question about the one
///     aggregate it was written in into a predicate over every row of its type, for a query.
/// </summary>
internal static class RefusalCondition
{
    /// <summary>
    ///     <paramref name="condition" />, read off <paramref name="instance" /> — the aggregate whose rules wrote it — as a
    ///     predicate over any row of <typeparamref name="T" />: <c>() =&gt; HeldBy != null</c> becomes <c>row =&gt; row.HeldBy != null</c>.
    /// </summary>
    /// <param name="condition">The condition, as the rules wrote it.</param>
    /// <param name="instance">The aggregate the rules were asked of.</param>
    /// <param name="row">The predicate's parameter: one shared by every rule of the type, so they combine.</param>
    internal static Expression<Func<T, bool>> Over<T>(Expression<Func<bool>> condition, T instance, ParameterExpression row)
        where T : class =>
        Expression.Lambda<Func<T, bool>>(new Replace(instance, row).Visit(condition.Body), row);

    // Every reach of the instance — `this` as a constant, or a closure's field holding it — made the row.
    private sealed class Replace(object instance, ParameterExpression row) : ExpressionVisitor
    {
        protected override Expression VisitConstant(ConstantExpression node) =>
            ReferenceEquals(node.Value, instance) ? Typed(node.Type) : node;

        protected override Expression VisitMember(MemberExpression node) =>
            node is { Member: FieldInfo field, Expression: ConstantExpression { Value: { } closure } } &&
            ReferenceEquals(field.GetValue(closure), instance)
                ? Typed(node.Type)
                : base.VisitMember(node);

        private Expression Typed(Type type) => type == row.Type ? row : Expression.Convert(row, type);
    }
}
