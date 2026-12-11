using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Rask.Data;

namespace Rask.Testing;

/// <summary>
///     <c>Order.IgnoreQueryFilters()</c> and <c>Order.Where(…).IgnoreQueryFilters()</c> in a test: every row the table
///     holds — every tenant's, the soft-deleted ones, past the app's own filters — read-only, for a test to assert on what
///     the database has.
/// </summary>
/// <remarks>
///     <para>
///         Rails' <c>Order.unscoped</c>, Laravel's <c>Order::withoutGlobalScopes()</c>: the check after a write that a row
///         is there, is gone, is marked deleted or is in the tenant it belongs to — which the app's own reads, filtered by
///         the tenant and the soft delete, are built not to show.
///     </para>
///     <para>
///         Only in a test project: the static <c>Order.IgnoreQueryFilters()</c> is generated into the assembly that
///         references Rask.Testing.Data, and the chained form is this package's, so the app's own code has neither. An app
///         crosses a tenant with <c>Order.Across("why")</c>, deliberately and visibly.
///     </para>
/// </remarks>
public static class TestQueryFilters
{
    extension<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(ModelQuery<TRead> query)
        where TRead : class
    {
        /// <summary>
        ///     The same query with no query filter: every tenant's rows, the soft-deleted ones too, untracked —
        ///     <c>await Order.Where(o =&gt; o.Number == "A-1").IgnoreQueryFilters().Single()</c>.
        /// </summary>
        /// <returns>The query, not run yet.</returns>
        public ModelQuery<TRead> IgnoreQueryFilters()
        {
            ArgumentNullException.ThrowIfNull(query);
            return query.Unfiltered();
        }
    }

    /// <summary>Every <typeparamref name="TRead" /> row with no query filter — the door the generated <c>Order.IgnoreQueryFilters()</c> comes through.</summary>
    /// <typeparam name="TRead">The read face.</typeparam>
    /// <returns>The query, not run yet.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static ModelQuery<TRead> Of<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>()
        where TRead : class, IReadModel =>
        GeneratedReadQuery.Of<TRead>().Unfiltered();
}
