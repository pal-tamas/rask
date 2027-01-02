using System.Collections;
using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     A stand-in for a table that a query's operators compose over, and that is never read: what
///     <see cref="IAskedQuery" /> builds its expression over, so a query says what it asks without opening a context.
/// </summary>
/// <typeparam name="T">The rows' type.</typeparam>
internal sealed class QuestionRows<T> : IOrderedQueryable<T>, IQueryProvider
{
    private QuestionRows(Expression? expression) => Expression = expression ?? Expression.Constant(this);

    /// <summary>The table every query of <typeparamref name="T" /> starts from: one, so two questions start alike.</summary>
    internal static QuestionRows<T> Table { get; } = new(null);

    /// <inheritdoc />
    public Type ElementType => typeof(T);

    /// <inheritdoc />
    public Expression Expression { get; }

    /// <inheritdoc />
    public IQueryProvider Provider => this;

    /// <inheritdoc />
    public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new QuestionRows<TElement>(expression);

    /// <inheritdoc />
    public IQueryable CreateQuery(Expression expression) => throw Unread();

    /// <inheritdoc />
    public object? Execute(Expression expression) => throw Unread();

    /// <inheritdoc />
    public TResult Execute<TResult>(Expression expression) => throw Unread();

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator() => throw Unread();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static NotSupportedException Unread() => new("A query's question is never run: it stands for the table only.");
}
