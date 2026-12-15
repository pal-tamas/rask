using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

public static partial class GeneratedModelWrites
{
    /// <summary>
    ///     A unique value's key among the rows its condition keeps: <c>key &amp;&amp; rows</c>, over one row. Called by generated
    ///     code, for a conditioned unique value's <c>CreateOrUpdate</c> and <c>FindOrCreate</c>.
    /// </summary>
    /// <typeparam name="TEntity">The aggregate.</typeparam>
    /// <param name="key">The row holding the key.</param>
    /// <param name="rows">The condition: the value object's <c>UniqueWhen&lt;T&gt;.When</c>.</param>
    /// <returns>The row holding the key among the rows the condition keeps.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static Expression<Func<TEntity, bool>> Within<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(Expression<Func<TEntity, bool>> key, LambdaExpression rows)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(rows);

        var kept = ReplacingExpressionVisitor.Replace(rows.Parameters[0], key.Parameters[0], rows.Body);
        return Expression.Lambda<Func<TEntity, bool>>(Expression.AndAlso(key.Body, kept), key.Parameters);
    }
}
