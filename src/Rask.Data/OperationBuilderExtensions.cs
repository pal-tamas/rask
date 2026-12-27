using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     <c>b.Operation(s =&gt; s.Distribute, manyAggregates: "…", forUpdate: s =&gt; s.Parts)</c> — how an operation of an
///     aggregate runs: why it writes more than one aggregate, and what it locks. Who may run it is the method's
///     <c>[Authorize]</c>.
/// </summary>
public static class OperationBuilderExtensions
{
    /// <summary>
    ///     Says how one operation of the aggregate runs: why its generated entry — <c>await Supply.Distribute(id,
    ///     version, plan)</c> — writes more than one aggregate, and whether it locks the aggregate's row first.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="operation">The public method the entry runs: <c>s =&gt; s.Distribute</c>.</param>
    /// <param name="manyAggregates">
    ///     Why the operation writes more than one aggregate, a constant: the entry runs in
    ///     <c>Db.Transaction(…, manyAggregates: "…")</c> (<see cref="RaskDataOptions.OneAggregatePerTransaction" />).
    /// </param>
    /// <param name="forUpdate">
    ///     Locks the aggregate's row before the entry loads it, to the end of its transaction — so two operations on one
    ///     aggregate run one after the other rather than the second refused as stale.
    /// </param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     Read from the source of the aggregate's own static <c>Configure</c> by the generator that writes the entry, as
    ///     <c>KeepEmpty</c> and <c>IsUnique</c> are. Who may run it is the method's own <c>[Authorize]</c>, else the
    ///     aggregate's.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="operation" /> names no method of the aggregate.</exception>
    public static EntityTypeBuilder<TAggregate> Operation<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        this EntityTypeBuilder<TAggregate> aggregate,
        Expression<Func<TAggregate, Delegate>> operation,
        string? manyAggregates = null,
        bool forUpdate = false)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentNullException.ThrowIfNull(operation);

        _ = MethodOf(operation);
        return aggregate;
    }

    /// <summary>
    ///     Names the child rows one operation locks before its entry loads the aggregate —
    ///     <c>b.Operation(s =&gt; s.Distribute, forUpdate: s =&gt; s.Parts)</c> — and, as the overload above, why it
    ///     writes more than one aggregate.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="operation">The public method the entry runs: <c>s =&gt; s.Distribute</c>.</param>
    /// <param name="forUpdate">
    ///     The child collection whose rows are locked to the end of the entry's transaction: <c>s =&gt; s.Parts</c>. On
    ///     SQL Server the range is held too, so no part is added under it.
    /// </param>
    /// <param name="manyAggregates">Why the operation writes more than one aggregate, a constant.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="operation" /> names no method of the aggregate, or <paramref name="forUpdate" /> no member.
    /// </exception>
    public static EntityTypeBuilder<TAggregate> Operation<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        this EntityTypeBuilder<TAggregate> aggregate,
        Expression<Func<TAggregate, Delegate>> operation,
        Expression<Func<TAggregate, IEnumerable<object>>> forUpdate,
        string? manyAggregates = null)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(forUpdate);

        _ = MethodOf(operation);
        RefuseNoMember(forUpdate);
        return aggregate;
    }

    /// <summary>
    ///     Says why one factory of the aggregate writes more than one aggregate, by its name — the form a factory takes,
    ///     whose method group has two members once its entry is generated: <c>b.Operation(nameof(Register),
    ///     manyAggregates: "…")</c>.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="operation">The method's name, a constant: <c>nameof(Register)</c>.</param>
    /// <param name="manyAggregates">Why the factory writes more than one aggregate, a constant.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="operation" /> is empty.</exception>
    public static EntityTypeBuilder<TAggregate> Operation<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        this EntityTypeBuilder<TAggregate> aggregate, string operation, string? manyAggregates = null)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);

        return aggregate;
    }

    // TRequest is the operation's name: the generator reads it from the source, and nothing runs on it at run time.
#pragma warning disable S2326
    /// <summary>The request form, for an operation a lambda cannot name.</summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    extension<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(EntityTypeBuilder<TAggregate> aggregate)
        where TAggregate : class, IAggregate
    {
        /// <summary>
        ///     Says how one operation runs, naming it by its entry's request —
        ///     <c>b.Operation&lt;GasRefundCase.UpdateRequest&gt;(forUpdate: true)</c> — the form that binds where
        ///     <c>b.Operation(c =&gt; c.Update, …)</c> cannot: an aggregate that writes its own <c>Update(…)</c> beside the base's
        ///     <c>Update(object)</c> makes <c>c.Update</c> a group of two, which no lambda can name. A request names one entry.
        /// </summary>
        /// <typeparam name="TRequest">The entry's request: the generated <c>{Operation}Request</c> of the aggregate.</typeparam>
        /// <param name="manyAggregates">Why the operation writes more than one aggregate, a constant.</param>
        /// <param name="forUpdate">Locks the aggregate's row before the entry loads it, to the end of its transaction.</param>
        /// <returns>The same builder.</returns>
        /// <remarks>Read from the source of the aggregate's own static <c>Configure</c> by the generator that writes the entry.</remarks>
        public EntityTypeBuilder<TAggregate> Operation<TRequest>(string? manyAggregates = null, bool forUpdate = false)
            where TRequest : class
        {
            ArgumentNullException.ThrowIfNull(aggregate);
            return aggregate;
        }

        /// <summary>
        ///     Names the child rows one operation locks, the operation named by its entry's request —
        ///     <c>b.Operation&lt;Supply.DistributeRequest&gt;(forUpdate: s =&gt; s.Parts)</c>.
        /// </summary>
        /// <typeparam name="TRequest">The entry's request: the generated <c>{Operation}Request</c> of the aggregate.</typeparam>
        /// <param name="forUpdate">The child collection whose rows are locked to the end of the entry's transaction.</param>
        /// <param name="manyAggregates">Why the operation writes more than one aggregate, a constant.</param>
        /// <returns>The same builder.</returns>
        /// <exception cref="ArgumentException"><paramref name="forUpdate" /> names no member.</exception>
        public EntityTypeBuilder<TAggregate> Operation<TRequest>(
            Expression<Func<TAggregate, IEnumerable<object>>> forUpdate, string? manyAggregates = null)
            where TRequest : class
        {
            ArgumentNullException.ThrowIfNull(aggregate);
            ArgumentNullException.ThrowIfNull(forUpdate);

            RefuseNoMember(forUpdate);
            return aggregate;
        }
    }
#pragma warning restore S2326

    private static void RefuseNoMember<TAggregate>(Expression<Func<TAggregate, IEnumerable<object>>> forUpdate)
    {
        if ((forUpdate.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : forUpdate.Body)
            is not MemberExpression { Expression: ParameterExpression })
        {
            throw new ArgumentException(
                $"Name a child collection of {typeof(TAggregate).Name} the way Configure does: b.Operation(x => x.Distribute, forUpdate: x => x.Parts).",
                nameof(forUpdate));
        }
    }

    // `s => s.Distribute` is a method group converted to a delegate: CreateDelegate called on the MethodInfo constant.
    private static MethodInfo MethodOf<TAggregate>(Expression<Func<TAggregate, Delegate>> operation)
    {
        var body = operation.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : operation.Body;

        return body is MethodCallExpression { Object: ConstantExpression { Value: MethodInfo method } } &&
               method.DeclaringType?.IsAssignableFrom(typeof(TAggregate)) == true
            ? method
            : throw new ArgumentException(
                $"Name a method of {typeof(TAggregate).Name} the way Configure does: b.Operation(x => x.Distribute, forUpdate: true).",
                nameof(operation));
    }
}
