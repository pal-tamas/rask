using System.Linq.Expressions;

namespace Rask.Values;

/// <summary>
///     The rows a <see cref="Unique{T}" /> holds among, given as its type argument: only the rows the condition keeps are in
///     the unique index, and a row outside it never clashes.
/// </summary>
/// <remarks>
///     <code>
/// public sealed class WaitingForDistribution() : UniqueWhen&lt;QueuedFile&gt;(p =&gt; p.Api == Distribution &amp;&amp; p.State == QueuedFileState.Waiting);
///
/// public Unique&lt;CompanyId, Tenant, WaitingForDistribution&gt;? Company { get; private set; }
///     </code>
///     The build reads the condition where it is written, and makes it the index's filter — a filtered index on SQL Server,
///     a partial one on PostgreSQL and SQLite — so it says what an index filter can: the row's columns compared with
///     constants, joined by <c>&amp;&amp;</c>. Any other is a build error (RASK324).
/// </remarks>
/// <typeparam name="TAggregate">The entity the unique value is on.</typeparam>
/// <param name="rows">The rows the unique index holds.</param>
public abstract class UniqueWhen<TAggregate>(Expression<Func<TAggregate, bool>> rows)
    where TAggregate : class
{
    /// <summary>The rows the unique index holds.</summary>
    public Expression<Func<TAggregate, bool>> Rows { get; } = rows ?? throw new ArgumentNullException(nameof(rows));
}
