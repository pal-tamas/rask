using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;

namespace Rask.Background;

/// <summary>
///     <c>b.Prune(s =&gt; s.ExpiresAt &lt; Clock.Now).Daily.At(3, 0)</c> — an aggregate's old rows deleted on a schedule, declared
///     in its own <c>Configure</c>.
/// </summary>
public static class PruneBuilderExtensions
{
    /// <summary>The rows one prune batch deletes, unless the declaration names another number.</summary>
    internal const int DefaultBatchSize = 1000;

    /// <summary>The most rows one prune batch may delete.</summary>
    internal const int MaxBatchSize = 100_000;

    /// <summary>
    ///     Deletes, on the schedule the next step names, every row <paramref name="which" /> matches:
    ///     <c>b.Prune(s =&gt; s.ExpiresAt &lt; Clock.Now).Daily.At(3, 0)</c>,
    ///     <c>b.Prune(f =&gt; f.Done &amp;&amp; f.DoneAt &lt; Clock.Now - 30.Days).Every(1.Hour)</c>.
    /// </summary>
    /// <typeparam name="T">The aggregate whose rows are pruned.</typeparam>
    /// <param name="builder">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="which">
    ///     Which rows, translated to the database's SQL on every run — so <c>Clock.Now</c> in it is the time of the run, not
    ///     of the model's build. It sees every tenant's rows, and a soft-deleted aggregate's stamped rows too.
    /// </param>
    /// <param name="batchSize">How many rows one statement deletes, each in a transaction of its own; 1 to 100 000.</param>
    /// <returns>The schedule's steps: <c>.Daily.At(3, 0)</c>, <c>.Every(1.Hour)</c>, <c>.Weekly.On(…).At(…)</c>.</returns>
    /// <remarks>
    ///     <para>
    ///         Rask.Jobs runs it as a recurring job named <c>Prune:{Aggregate}</c>, on the same schedules and in the same zone
    ///         as <c>o.Run&lt;T&gt;()</c>, and the operator console lists it beside them. Each run deletes the rows in batches,
    ///         oldest key first, through the same statement as <c>X.DeleteWhere</c>: the pages showing them hear of it, and a
    ///         row another still refers to fails the run as it fails that statement.
    ///     </para>
    ///     <para>
    ///         It is infrastructure: it runs across every tenant, and it deletes for good — an <see cref="ISoftDeletes" />
    ///         aggregate's rows are removed, not stamped, so say <c>x =&gt; x.DeletedAt &lt; Clock.Now - 90.Days</c> to clear
    ///         only the retired ones. A rule Rask asks of each row — <c>ValidateDelete()</c>, <c>OnDelete()</c>, a
    ///         <c>LockedBy</c> on the aggregate or a child — is one a statement would skip, so the app refuses to start.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is outside 1 to 100 000.</exception>
    public static RecurringJob Prune<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        this EntityTypeBuilder<T> builder, Expression<Func<T, bool>> which, int batchSize = DefaultBatchSize)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(which);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, MaxBatchSize);

        // Rask's conventions move it onto the built model, where the job reads it, and off a migration's snapshot.
        var declared = new PruneDeclaration<T>(builder.Metadata.Name, which, batchSize);
        builder.Metadata.SetAnnotation(BulkPrune.DeclaredAnnotation, declared);
        return declared.Schedule;
    }
}
