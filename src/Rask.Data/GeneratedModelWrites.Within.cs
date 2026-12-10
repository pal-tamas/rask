using System.ComponentModel;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

public static partial class GeneratedModelWrites
{
    /// <summary>
    ///     A unique value's key among the rows its condition keeps: <c>key &amp;&amp; rows</c>, over one row. Called by generated
    ///     code, for a <c>Unique&lt;T, …, Condition&gt;</c>'s <c>CreateOrUpdate</c> and <c>FindOrCreate</c>.
    /// </summary>
    /// <typeparam name="TEntity">The aggregate.</typeparam>
    /// <param name="key">The row holding the key.</param>
    /// <param name="rows">The condition: a <c>UniqueWhen&lt;T&gt;</c>'s rows, or a unique value object's <c>When</c>.</param>
    /// <returns>The row holding the key among the rows the condition keeps.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Expression<Func<TEntity, bool>> Within<TEntity>(Expression<Func<TEntity, bool>> key, LambdaExpression rows)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(rows);

        var kept = ReplacingExpressionVisitor.Replace(rows.Parameters[0], key.Parameters[0], rows.Body);
        return Expression.Lambda<Func<TEntity, bool>>(Expression.AndAlso(key.Body, kept), key.Parameters);
    }
}
