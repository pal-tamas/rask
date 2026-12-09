using System.Diagnostics.CodeAnalysis;
using Rask.Data;

namespace Rask.Testing;

/// <summary>
///     <c>database.Rows&lt;OrderRead&gt;()</c>: every row the table holds, as its read face — every tenant's, the
///     soft-deleted ones too — for a test to assert on what the database has.
/// </summary>
/// <remarks>
///     <para>
///         Laravel's <c>assertDatabaseHas</c>, Rails' <c>without_tenant { Order.with_discarded }</c>: the check after a
///         write that a row is there, gone, marked deleted, or in the tenant it belongs to — which the app's own reads,
///         filtered by the tenant and the soft delete, are built not to show.
///     </para>
///     <para>
///         Only reads: the rows come back untracked, a read face has nothing to save, and the query composes and runs as
///         <c>Order.Where(…)</c> does. It is the test's — an app crosses a tenant with <c>Order.Across("why")</c> and lists
///         deleted rows with <c>IgnoreQueryFilters()</c>, each said where a reviewer reads it.
///     </para>
/// </remarks>
public static class TestRows
{
    extension(TestDatabase database)
    {
        /// <summary>
        ///     Every <typeparamref name="TRead" /> row, with no filter — every tenant's, soft-deleted ones too — read-only:
        ///     <c>await database.Rows&lt;OrderRead&gt;().Where(o =&gt; o.Number == "A-1").Single()</c>.
        /// </summary>
        /// <typeparam name="TRead">
        ///     The read face — <c>OrderRead</c> for <c>Order</c>; one a package declares with <c>RaskReadFacesOnly</c> too.
        /// </typeparam>
        /// <returns>The query, not run yet; it opens its context when awaited.</returns>
        public ModelQuery<TRead> Rows<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>()
            where TRead : class, IReadModel
        {
            ArgumentNullException.ThrowIfNull(database);
            return GeneratedReadQuery.Of<TRead>().Unfiltered();
        }
    }
}
