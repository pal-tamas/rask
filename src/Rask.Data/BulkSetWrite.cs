using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     <c>X.Where(…).ExecuteUpdate(…)</c> and <c>X.Where(…).ExecuteDelete()</c>: one statement over every row the query matches, inside a
///     <c>Db.Transaction</c>, holding to what the aggregate declares about such a write.
/// </summary>
/// <remarks>
///     <para>
///         Each runs in a <c>Db.Transaction</c> of its own, or joins the one in progress: the declared locks
///         (<c>LockedBy</c>) are asked in the same transaction as the statement, the data-changed notices go out after
///         the commit, and the write counts once — as <c>Pairing (set)</c> — toward
///         <see cref="RaskDataOptions.OneAggregatePerTransaction" />.
///     </para>
///     <para>
///         The statement keeps what the save keeps: the tenant's query filter, <c>UpdatedAt</c>,
///         <c>Version</c>, and an archived row read-only. What it cannot keep it refuses: a
///         <c>Deleting()</c>, <c>Saving()</c> or <c>Updating(changed)</c> asks each row in C#, so a type that overrides one is deleted
///         (<c>X.Delete(id)</c>) or changed (<c>X.Where(…).ForEach(…)</c>) row by row instead.
///     </para>
/// </remarks>
internal static class BulkSetWrite
{
    internal static Task<int> Delete<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] T, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        ModelQuery<TRead> query, CancellationToken cancellationToken)
        where T : class, IAggregate
        where TRead : class, IReadModel
    {
        RefuseLeftOut<T, TRead>(query, "ExecuteDelete()");
        cancellationToken = Ambient.Or(cancellationToken);
        if (!ConventionRegistry.IsDeletable(typeof(T)))
        {
            throw new InvalidOperationException(
                $"{typeof(T).Name} declares no public Delete(), so ExecuteDelete() has nothing it may do; " +
                "retire the rows through a method of their own (Cancel, Archive) instead.");
        }

        TenantInFlight.DemandForWrite(typeof(T));
        return Db.Transaction(async () =>
        {
            var context = Db.CreateContext();
            await using var contextScope = context.ConfigureAwait(false);
            var type = context.Model.FindEntityType(typeof(T))!;
            RefuseRowByRowRules(type);

            var written = 0;
            await foreach (var rows in Matched<T, TRead>(query, context, "ExecuteDelete()", cancellationToken).ConfigureAwait(false))
            {
                await RefuseLocked(context, type, rows, LockedWriteKind.Delete, touched: null, cancellationToken).ConfigureAwait(false);
                await RefuseArchived(context, rows, cancellationToken).ConfigureAwait(false);
                written += await rows.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
            }

            Written(context, type, written);
            return written;
        }, cancellationToken: cancellationToken);
    }

    internal static Task<int> Update<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] T, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        ModelQuery<TRead> query, Action<UpdateSettersBuilder<T>> set, CancellationToken cancellationToken)
        where T : class, IAggregate
        where TRead : class, IReadModel
    {
        ArgumentNullException.ThrowIfNull(set);
        RefuseLeftOut<T, TRead>(query, "ExecuteUpdate(…)");
        cancellationToken = Ambient.Or(cancellationToken);
        TenantInFlight.DemandForWrite(typeof(T));

        return Db.Transaction(async () =>
        {
            var context = Db.CreateContext();
            await using var contextScope = context.ConfigureAwait(false);
            var type = context.Model.FindEntityType(typeof(T))!;
            RefuseRuledUpdate(type);
            var touched = BulkSetters.Touched(set);
            RefuseTenantMove(type, touched);
            var references = ReferencedTenantCheck.SetByStatement(type, touched);

            var written = 0;
            await foreach (var rows in Matched<T, TRead>(query, context, "ExecuteUpdate(…)", cancellationToken).ConfigureAwait(false))
            {
                written += await Update(context, type, rows, set, touched, references, cancellationToken).ConfigureAwait(false);
            }

            Written(context, type, written);
            return written;
        }, cancellationToken: cancellationToken);
    }

    private static async Task<int> Update<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        DbContext context, IEntityType type, IQueryable<T> rows, Action<UpdateSettersBuilder<T>> set, IReadOnlyCollection<string>? touched,
        IForeignKey[] references, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        await RefuseArchived(context, rows, cancellationToken).ConfigureAwait(false);
        var locked = !ParentLocks.Of(typeof(T)).IsEmpty;

        // A row locked where it is now is refused before the statement; one the statement moved into a locked parent, or
        // pointed at a row the tenant in flight does not read, after it — by the keys read first, still inside the
        // transaction, so the refusal rolls the statement back.
        if (locked)
        {
            await RefuseLocked(context, type, rows, LockedWriteKind.Change, touched, cancellationToken).ConfigureAwait(false);
        }

        var keys = locked || references.Length > 0
            ? await BulkKeys.Read(rows, BulkKeys.Of<T>(context, "ExecuteUpdate")).ToListAsync(cancellationToken).ConfigureAwait(false)
            : null;

        var now = Now(context);
        var written = await rows.ExecuteUpdateAsync(s =>
        {
            BelongsToSetters.Apply(set, s);
            Stamp(s, type, now);
        }, cancellationToken).ConfigureAwait(false);

        if (keys is not { Count: > 0 })
        {
            return written;
        }

        var key = type.FindPrimaryKey()!.Properties[0];
        foreach (var chunk in keys.Chunk(500))
        {
            var changed = ParentRead<T>.Touched(context, key, chunk);
            if (locked)
            {
                await RefuseLocked(context, type, changed, LockedWriteKind.Move, touched, cancellationToken).ConfigureAwait(false);
            }

            if (references.Length > 0)
            {
                await ReferencedTenantCheck.RefuseWrittenAsync(context, references, changed, cancellationToken).ConfigureAwait(false);
            }
        }

        return written;
    }

    // The aggregate's rows the query matches: all of them as one query where its filters can be said of the aggregate, else those of the ids it
    // matches, read first under the update lock, 500 to a statement.
    private static async IAsyncEnumerable<IQueryable<T>> Matched<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] T, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        ModelQuery<TRead> query, DbContext context, string write, [EnumeratorCancellation] CancellationToken cancellationToken)
        where T : class
        where TRead : class, IReadModel
    {
        if (SetRows.Of<T, TRead>(query, context) is { } rows)
        {
            yield return rows;
            yield break;
        }

        var key = BulkKeys.Of<T>(context, write);
        var ids = await query.ForUpdate().Read(
            (read, matched, token) => BulkKeys.Read(matched, BulkKeys.Of<TRead>(read, write)).ToListAsync(token), cancellationToken).ConfigureAwait(false);
        foreach (var chunk in ids.Chunk(500))
        {
            yield return ParentRead<T>.Touched(context, key, chunk);
        }
    }

    // A filter that may be left out makes a missing value every row there is: no write is worth that.
    private static void RefuseLeftOut<T, TRead>(ModelQuery<TRead> query, string write)
        where TRead : class
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.LeavesOut)
        {
            var name = typeof(T).Name;
            throw new InvalidOperationException(
                $"{write} runs over no filter that may be left out: with no value, Where(value, …) is every {name} there is. " +
                $"Write what must be met: {name}.Where(x => …), or {name}.All for every one.");
        }

        if (ReadsAcross(((IAskedQuery)query).Asked))
        {
            throw new InvalidOperationException(
                $"{write} writes one tenant's rows, and this query reads every tenant's. Leave Across(…) out of it, or open the work itself: " +
                "using (Tenant.Across()).");
        }
    }

    private static bool ReadsAcross(Expression asked)
    {
        while (asked is MethodCallExpression { Arguments.Count: > 0 } step)
        {
            if (step.Method.Name is nameof(EntityFrameworkQueryableExtensions.IgnoreQueryFilters))
            {
                return true;
            }

            asked = step.Arguments[0];
        }

        return false;
    }

    // What the save would stamp on a change: UpdatedAt, and the Version bumped, so a form read before it is refused.
    private static void Stamp<T>(UpdateSettersBuilder<T> setters, IEntityType type, DateTime now)
        where T : class
    {
        if (type.FindProperty(Columns.UpdatedAt) is { } updated)
        {
            if (updated.ClrType == typeof(Moment))
            {
                setters.SetProperty(e => EF.Property<Moment>(e, Columns.UpdatedAt), Moment.Create(now));
            }
            else if (updated.ClrType == typeof(DateTime))
            {
                setters.SetProperty(e => EF.Property<DateTime>(e, Columns.UpdatedAt), now);
            }
            else if (updated.ClrType == typeof(DateTime?))
            {
                setters.SetProperty(e => EF.Property<DateTime?>(e, Columns.UpdatedAt), now);
            }
        }

        // "Version" + 1 in the statement (RowVersionTranslatorPlugin): a RowVersion has no arithmetic of its own.
        if (typeof(IAggregate).IsAssignableFrom(type.ClrType) && type.FindProperty(Columns.Version) is { ClrType: var version } &&
            version == typeof(RowVersion))
        {
            setters.SetProperty(e => EF.Property<RowVersion>(e, Columns.Version), e => EF.Property<RowVersion>(e, Columns.Version).Next());
        }
    }

    // A rule that asks each row in C# is no rule a statement can ask: the aggregate's own Deleting(), or a child's
    // rule or lock, which a cascade would delete past.
    private static void RefuseRowByRowRules(IEntityType type)
    {
        foreach (var held in Held(type, 0))
        {
            if (WhyRowByRow(type, held) is not { } why)
            {
                continue;
            }

            var named = held == type ? type.ClrType.Name : $"{type.ClrType.Name}'s {held.ClrType.Name}";
            throw new InvalidOperationException(
                $"{type.ClrType.Name}'s ExecuteDelete() cannot ask the rules of each row: {named} {why}, which a single DELETE " +
                $"statement would skip. Delete each one through {type.ClrType.Name}.Delete(id), which asks them.");
        }
    }

    // The aggregate's own Saving() and Updating(changed) ask each row in C# — whether a filed return holds it, what the
    // change touches — so a statement that loads no row would write past them: such an aggregate changes through its own
    // steps, Where(…).ForEach(…).
    private static void RefuseRuledUpdate(IEntityType type)
    {
        if (GeneratedDomainRules.Of(type.ClrType) is not { } rules ||
            (rules.Saving is null && rules.Updating is null))
        {
            return;
        }

        var name = type.ClrType.Name;
        var hook = rules.Saving is not null ? "Saving()" : "Updating(changed)";
        throw new InvalidOperationException(
            $"{name}'s ExecuteUpdate(…) cannot ask the rules of each row: {name} overrides {hook}, which a single UPDATE " +
            $"statement would skip. Change them through {name}.Where(where).ForEach(x => x.Step(…)), which loads each one, " +
            "runs its step and asks its rules.");
    }

    // The query filter scopes the statement to the tenant in flight, so the one way it could reach another tenant is by
    // setting the column itself — what a save refuses of a single row (AuditingInterceptor.RefuseTenantChange).
    private static void RefuseTenantMove(IEntityType type, IReadOnlyCollection<string>? touched)
    {
        if (touched is null || !touched.Contains(Columns.TenantId, StringComparer.Ordinal) || !ConventionRegistry.IsPerTenant(type.ClrType) ||
            type.FindProperty(Columns.TenantId) is null)
        {
            return;
        }

        var name = type.ClrType.Name;
        throw new InvalidOperationException(
            $"{name}'s ExecuteUpdate(…) would move rows to another tenant: it sets {Columns.TenantId}. A row belongs to the tenant " +
            "it was created in; copy it into the other tenant instead of reassigning it.");
    }

    private static string? WhyRowByRow(IEntityType type, IEntityType held)
    {
        if (GeneratedDomainRules.Of(held.ClrType)?.Deleting is not null)
        {
            return "overrides Deleting()";
        }

        // A reference that clears is cleared row by row, each referencing aggregate raising its XUpdated.
        if (held.GetReferencingForeignKeys().Any(ReferenceClearing.Clears))
        {
            return "is named by a reference that ClearsOnDelete()";
        }

        return held != type && !ParentLocks.Of(held.ClrType).IsEmpty ? "declares LockedBy" : null;
    }

    // The type and what it holds: its children, and theirs, as a cascade reaches them.
    internal static IEnumerable<IEntityType> Held(IEntityType type, int depth)
    {
        yield return type;
        if (depth >= 4)
        {
            yield break;
        }

        foreach (var child in type.GetReferencingForeignKeys().Where(static k => k.IsOwnership || ModelBuilderExtensions.IsChildKey(k)))
        {
            foreach (var below in Held(child.DeclaringEntityType, depth + 1))
            {
                yield return below;
            }
        }
    }

    private static async Task RefuseLocked<T>(
        DbContext context, IEntityType type, IQueryable<T> rows, LockedWriteKind kind, IReadOnlyCollection<string>? touched,
        CancellationToken cancellationToken)
        where T : class
    {
        var failures = new List<FieldFailure>();
        foreach (var rule in ParentLocks.Of(typeof(T)))
        {
            if (await rule.CheckSet(context, type, rows, kind, touched, cancellationToken).ConfigureAwait(false) is { } failure)
            {
                failures.Add(failure);
            }
        }

        if (failures.Count > 0)
        {
            throw new FieldsRefused(failures);
        }
    }

    /// <summary>
    ///     What a save tells of a statement that wrote <paramref name="rows" /> of <paramref name="type" />: the policy counts
    ///     it as one write, and the pages showing them hear of it after the commit.
    /// </summary>
    internal static void Written(DbContext context, IEntityType type, int rows)
    {
        if (rows == 0)
        {
            return;
        }

        BulkInterceptors.Of<OneAggregatePerTransactionInterceptor>(context)?.CountSet(context, type);
        BulkInterceptors.Of<DataChangesInterceptor>(context)?.SetWritten(context, type);
    }

    // An archived row is read-only to a statement as to a save: one among the rows refuses them all, before anything is written.
    private static async Task RefuseArchived<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(DbContext context, IQueryable<T> rows, CancellationToken cancellationToken)
        where T : class
    {
        var archived = ArchivedRowsFilter.Apply(rows, context, ArchivedRows.Only);
        if (!ReferenceEquals(archived, rows) && await archived.AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            throw ArchivedWrite.Refusal();
        }
    }

    // The clock AuditingInterceptor stamps with, so a frozen test clock is the same one either way.
    private static DateTime Now(DbContext context) => BulkInsertWriter.ResolveTimeProvider(context).GetUtcNow().UtcDateTime;
}
