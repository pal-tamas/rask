using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     <c>b.Operation(s =&gt; s.Distribute, manyAggregates: "…", forUpdate: s =&gt; s.Parts)</c> — how an operation of an
///     aggregate runs: why it writes more than one aggregate, and what it locks. Who may run it is the method's
///     <c>[Authorize]</c>.
/// </summary>
public static class OperationBuilderExtensions
{
    /// <summary>The id of the warning roles named in <c>Configure</c> raise, whose quick-fix moves them to <c>[Authorize]</c>.</summary>
    internal const string RolesObsoleteId = "RASK215";

    private const string RolesObsolete =
        "Who may write an aggregate is its [Authorize]: [Authorize(Roles = …)] on the aggregate for every write, on a step or a factory for that one (its quick-fix moves it).";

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

#pragma warning disable S1133 // Deprecated on purpose: RASK215's quick-fix moves the roles to [Authorize]; these go at the next release.
    /// <summary>Obsolete: the roles of one operation — <c>[Authorize(Roles = …)]</c> on the method says it now.</summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="operation">The public method the entry runs.</param>
    /// <param name="roles">The roles that admit, comma-separated; any one is enough. Still asked until they are moved.</param>
    /// <param name="manyAggregates">Why the operation writes more than one aggregate, a constant.</param>
    /// <param name="forUpdate">Locks the aggregate's row before the entry loads it.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="operation" /> names no method of the aggregate.</exception>
    [Obsolete(RolesObsolete, DiagnosticId = RolesObsoleteId, UrlFormat = "https://github.com/pal-tamas/rask/blob/main/docs/diagnostics.md#rask215")]
    [OverloadResolutionPriority(1)]
    public static EntityTypeBuilder<TAggregate> Operation<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        this EntityTypeBuilder<TAggregate> aggregate,
        Expression<Func<TAggregate, Delegate>> operation,
        string? roles,
        string? manyAggregates = null,
        bool forUpdate = false)
        where TAggregate : class, IAggregate =>
        aggregate.Operation(operation, manyAggregates: manyAggregates, forUpdate: forUpdate);

    /// <summary>Obsolete: the roles of one operation that locks child rows — <c>[Authorize(Roles = …)]</c> on the method says it now.</summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="operation">The public method the entry runs.</param>
    /// <param name="forUpdate">The child collection whose rows are locked.</param>
    /// <param name="roles">The roles that admit, comma-separated; any one is enough. Still asked until they are moved.</param>
    /// <param name="manyAggregates">Why the operation writes more than one aggregate, a constant.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="operation" /> names no method of the aggregate, or <paramref name="forUpdate" /> no member.
    /// </exception>
    [Obsolete(RolesObsolete, DiagnosticId = RolesObsoleteId, UrlFormat = "https://github.com/pal-tamas/rask/blob/main/docs/diagnostics.md#rask215")]
    [OverloadResolutionPriority(1)]
    public static EntityTypeBuilder<TAggregate> Operation<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        this EntityTypeBuilder<TAggregate> aggregate,
        Expression<Func<TAggregate, Delegate>> operation,
        Expression<Func<TAggregate, IEnumerable<object>>> forUpdate,
        string? roles,
        string? manyAggregates = null)
        where TAggregate : class, IAggregate =>
        aggregate.Operation(operation, forUpdate, manyAggregates: manyAggregates);

    /// <summary>Obsolete: the roles of one write by its name — <c>[Authorize(Roles = …)]</c> on the factory, or on the aggregate, says it now.</summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="operation">The write's name, a constant.</param>
    /// <param name="roles">The roles that admit, comma-separated; any one is enough. Still asked until they are moved.</param>
    /// <param name="manyAggregates">Why the factory writes more than one aggregate, a constant.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="operation" /> is empty.</exception>
    [Obsolete(RolesObsolete, DiagnosticId = RolesObsoleteId, UrlFormat = "https://github.com/pal-tamas/rask/blob/main/docs/diagnostics.md#rask215")]
    [OverloadResolutionPriority(1)]
    public static EntityTypeBuilder<TAggregate> Operation<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        this EntityTypeBuilder<TAggregate> aggregate, string operation, string? roles, string? manyAggregates = null)
        where TAggregate : class, IAggregate =>
        aggregate.Operation(operation, manyAggregates: manyAggregates);

    /// <summary>Obsolete: the roles of every write — <c>[Authorize(Roles = …)]</c> on the aggregate says it now.</summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="aggregate">The aggregate's builder, in its <c>Configure</c>.</param>
    /// <param name="roles">The roles that admit, comma-separated; any one is enough. Still asked until they are moved.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="roles" /> is empty.</exception>
    [Obsolete(RolesObsolete, DiagnosticId = RolesObsoleteId, UrlFormat = "https://github.com/pal-tamas/rask/blob/main/docs/diagnostics.md#rask215")]
    public static EntityTypeBuilder<TAggregate> Writes<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        this EntityTypeBuilder<TAggregate> aggregate, string roles)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentException.ThrowIfNullOrWhiteSpace(roles);

        return aggregate;
    }
#pragma warning restore S1133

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
