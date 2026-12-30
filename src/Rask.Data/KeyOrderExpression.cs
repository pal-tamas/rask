using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     Ordered rows of a model query that are to follow their key where they tie: the key is known once
///     <see cref="ModelQueryBinder" /> has put the context's table under them.
/// </summary>
internal abstract class KeyOrderExpression(Expression rows) : Expression
{
    protected Expression Rows { get; } = rows;

    public override ExpressionType NodeType => ExpressionType.Extension;

    public override bool CanReduce => false;

    /// <summary>The rows, bound by <paramref name="binder" /> and then ordered by their key too.</summary>
    internal abstract Expression Bound(ExpressionVisitor binder);
}

/// <inheritdoc />
internal sealed class KeyOrderExpression<T>(Expression rows) : KeyOrderExpression(rows)
{
    public override Type Type => typeof(IOrderedQueryable<T>);

    public override string ToString() => Rows + ".ThenByKey()";

    internal override Expression Bound(ExpressionVisitor binder) => RowPaging.StableRows<T>(binder.Visit(Rows));

    protected override Expression VisitChildren(ExpressionVisitor visitor) =>
        visitor.Visit(Rows) is var visited && ReferenceEquals(visited, Rows) ? this : new KeyOrderExpression<T>(visited);
}
