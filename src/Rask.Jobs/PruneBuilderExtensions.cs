using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Data;

namespace Rask.Background;

/// <summary>
///     <c>b.Prune(s =&gt; s.ExpiresAt &lt; Clock.Now)</c>, <c>b.Prune((f, keep) =&gt; f.DoneAt &lt; Clock.Now - keep, keep: 30.Days)</c>
///     — an aggregate's old rows deleted on a schedule, declared in its own <c>Configure</c>, and configured by the app
///     (<see cref="JobsOptions.Prune" />).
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
    /// <returns>
    ///     The schedule's steps: <c>.Daily.At(3, 0)</c>, <c>.Every(1.Hour)</c>, <c>.Weekly.On(…).At(…)</c>. Without one it runs
    ///     daily at 03:00; <c>Rask:Jobs:Prune:{Aggregate}:At</c> or <c>…:Every</c> moves it, <c>…:Off</c> stops it.
    /// </returns>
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

        return Declare(builder, new PruneDeclaration<T>(builder.Metadata.Name, which, batchSize));
    }

    /// <summary>
    ///     Deletes, on the schedule the next step names, every row <paramref name="which" /> matches with how long a row is
    ///     kept in it — <paramref name="keep" />, unless the app configures another:
    ///     <c>b.Prune((f, keep) =&gt; f.Done &amp;&amp; f.DoneAt &lt; Clock.Now - keep, keep: 30.Days)</c>, and
    ///     <c>Rask:Jobs:Prune:QueuedFile:Keep</c> is <c>60.00:00:00</c> where the files are kept two months.
    /// </summary>
    /// <typeparam name="T">The aggregate whose rows are pruned.</typeparam>
    /// <param name="builder">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="which">
    ///     Which rows, given how long a row is kept: translated to the database's SQL on every run, with that run's
    ///     <c>keep</c> sent as a parameter — so a changed setting applies on the next run, and <c>Clock.Now</c> is the time of
    ///     the run. It sees every tenant's rows, and a soft-deleted aggregate's stamped rows too.
    /// </param>
    /// <param name="keep">How long a row is kept when the app configures nothing: the default its <c>Keep</c> overrides.</param>
    /// <param name="batchSize">How many rows one statement deletes, each in a transaction of its own; 1 to 100 000.</param>
    /// <returns>
    ///     The schedule's steps, as for <see cref="Prune{T}(EntityTypeBuilder{T}, Expression{Func{T, bool}}, int)" />: daily
    ///     at 03:00 without one.
    /// </returns>
    /// <remarks>The same job, across the same tenants, refused at boot for the same rules, as the prune without a <c>keep</c>.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="keep" /> is negative, or <paramref name="batchSize" /> is outside 1 to 100 000.
    /// </exception>
    public static RecurringJob Prune<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        this EntityTypeBuilder<T> builder, Expression<Func<T, TimeSpan, bool>> which, TimeSpan keep, int batchSize = DefaultBatchSize)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(which);
        ArgumentOutOfRangeException.ThrowIfLessThan(keep, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, MaxBatchSize);

        return Declare(builder, new PruneDeclaration<T>(builder.Metadata.Name, which, keep, batchSize));
    }

    /// <summary>
    ///     Deletes, on the schedule the next step names, every row <paramref name="which" /> matches given the rows of
    ///     <typeparamref name="TOther" /> — an orphan whose parent is gone:
    ///     <c>b.Prune&lt;Passkey, User&gt;((p, users) =&gt; !users.Any(u =&gt; u.Id == p.UserId))</c>.
    /// </summary>
    /// <typeparam name="T">The aggregate whose rows are pruned.</typeparam>
    /// <typeparam name="TOther">The aggregate the predicate reads, as a query it can join or test with <c>Any</c>.</typeparam>
    /// <param name="builder">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="which">
    ///     Which rows, given every <typeparamref name="TOther" /> row: translated with them to one statement on every run,
    ///     on the context the batch runs on. It sees every tenant's rows.
    /// </param>
    /// <param name="batchSize">How many rows one statement deletes, each in a transaction of its own; 1 to 100 000.</param>
    /// <returns>
    ///     The schedule's steps, as for <see cref="Prune{T}(EntityTypeBuilder{T}, Expression{Func{T, bool}}, int)" />: daily
    ///     at 03:00 without one.
    /// </returns>
    /// <remarks>The same job, across the same tenants, refused at boot for the same rules, as the prune of one table.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is outside 1 to 100 000.</exception>
    public static RecurringJob Prune<[DynamicallyAccessedMembers(DataTrimming.Entity)] T, [DynamicallyAccessedMembers(DataTrimming.Entity)] TOther>(
        this EntityTypeBuilder<T> builder, Expression<Func<T, IQueryable<TOther>, bool>> which, int batchSize = DefaultBatchSize)
        where T : class, IAggregate
        where TOther : class
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(which);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, MaxBatchSize);

        return Declare(builder, new PruneDeclaration<T>(
            builder.Metadata.Name, (context, _) => Task.FromResult(Among(which, context.Set<TOther>())), batchSize));
    }

    /// <summary>
    ///     Deletes, on the schedule the next step names, every row the predicate <paramref name="which" /> works out before
    ///     each batch matches — for a rule one statement cannot say, such as which rows' parent is gone when the parent's key
    ///     is stored another way than the reference to it: <c>b.Prune(async (db, ct) =&gt; …)</c>.
    /// </summary>
    /// <typeparam name="T">The aggregate whose rows are pruned.</typeparam>
    /// <param name="builder">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="which">
    ///     Reads what it needs through the batch's own context — in its transaction, across every tenant — and answers the
    ///     predicate that batch deletes by. Called again before every batch.
    /// </param>
    /// <param name="batchSize">How many rows one statement deletes, each in a transaction of its own; 1 to 100 000.</param>
    /// <returns>The schedule's steps: daily at 03:00 without one.</returns>
    /// <remarks>The same job, across the same tenants, refused at boot for the same rules, as the prune of one predicate.</remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="batchSize" /> is outside 1 to 100 000.</exception>
    public static RecurringJob Prune<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        this EntityTypeBuilder<T> builder,
        Func<DbContext, CancellationToken, Task<Expression<Func<T, bool>>>> which,
        int batchSize = DefaultBatchSize)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(which);
        ArgumentOutOfRangeException.ThrowIfLessThan(batchSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(batchSize, MaxBatchSize);

        return Declare(builder, new PruneDeclaration<T>(builder.Metadata.Name, which, batchSize));
    }

    // The other rows in place of the predicate's second parameter, read through a closure as a captured query is, so EF
    // inlines the query root into the one statement.
    private static Expression<Func<T, bool>> Among<T, TOther>(Expression<Func<T, IQueryable<TOther>, bool>> which, IQueryable<TOther> rows)
    {
        Expression<Func<IQueryable<TOther>>> captured = () => rows;
        var body = new Replacing(which.Parameters[1], captured.Body).Visit(which.Body);
        return Expression.Lambda<Func<T, bool>>(body, which.Parameters[0]);
    }

    private sealed class Replacing(ParameterExpression parameter, Expression value) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? value : node;
    }

    // Rask's conventions move it onto the built model, where the job reads it, and off a migration's snapshot.
    private static RecurringJob Declare(EntityTypeBuilder builder, PruneDeclaration declared)
    {
        builder.Metadata.SetAnnotation(BulkPrune.DeclaredAnnotation, declared);
        return declared.Schedule;
    }
}
