using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     Finds the stored row a refused unique value clashed with, and says the value's own sentence of it
///     (<c>UniqueRefused&lt;THolder&gt;</c>).
/// </summary>
/// <remarks>
///     <para>
///         Two reads, both through the refusing context's connection and its transaction, when it is in one: the clashing
///         row's key, from the aggregate's rows the index holds — its filter and the refused row's own key aside — and then
///         that row's read face, by its key. Where the database has ended the transaction itself (SQL Server under
///         <c>XACT_ABORT ON</c>), both run on a connection of their own.
///     </para>
///     <para>
///         <b>Never another tenant's row.</b> Both reads keep the context's tenant filter, and the first is pinned to the
///         refused row's own tenant besides — so a value unique across every tenant, refused because another tenant holds
///         it, finds no holder and says the catalog's sentence: another tenant's row is never read, let alone named.
///     </para>
/// </remarks>
internal static class UniqueHolders
{
    // Captured from real expressions, as the duplicate check's readers are, then opened to their definitions.
    private static readonly MethodInfo KeyMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, Task<object?[]?>>>)(c => KeyOfAsync<object>(c, null!, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo RowMethod =
        ((MethodCallExpression)((Expression<Func<DbContext, Task<object?>>>)(c => RowOfAsync<object>(c, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    /// <summary>
    ///     The sentence <paramref name="index" />'s value says of the stored row a row holding <paramref name="valueOf" />
    ///     clashes with; null when the value names no row, or no such row of the same tenant can be read.
    /// </summary>
    /// <param name="context">The refusing context — the save's, or a dry run's.</param>
    /// <param name="index">The unique index the row breaks.</param>
    /// <param name="valueOf">The row's value for a property of its entity, by name.</param>
    /// <param name="selfKey">The row's own primary key, so it is not its own holder; null for a new row.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    internal static async Task<string?> SentenceAsync(
        DbContext context, IIndex index, Func<string, object?> valueOf, IReadOnlyList<object?>? selfKey, CancellationToken cancellationToken)
    {
        if (UniqueNaming.HolderOf(index) is not { } sentence)
        {
            return null;
        }

        object? holder;
        try
        {
            holder = await HolderAsync(context, index, sentence.Holder, valueOf, selfKey, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception lookup) when (lookup is DbException or InvalidOperationException)
        {
            // The catalog's sentence is still true: the lookup only adds the name.
            return null;
        }

        return holder is null ? null : sentence.Say(holder);
    }

    private static async Task<object?> HolderAsync(
        DbContext context, IIndex index, Type holder, Func<string, object?> valueOf, IReadOnlyList<object?>? selfKey,
        CancellationToken cancellationToken)
    {
        var entityType = index.DeclaringEntityType;
        if (entityType.FindPrimaryKey() is not { } key ||
            DeclaredUniqueRules.Predicate(entityType, index, valueOf, selfKey) is not { } taken ||
            InTenantOf(entityType, taken, valueOf) is not { } ours)
        {
            return null;
        }

        // SQL Server under XACT_ABORT ON has rolled the whole transaction back on the refused statement: there is no
        // transaction left to read in, so both reads run on a connection of their own, through a fresh context of the
        // refused one's type and options.
        if (context.Database.CurrentTransaction?.GetDbTransaction() is { Connection: null })
        {
            using var left = AmbientTransaction.LeaveIfEnded();
            if (NoOverlapViolation.Fresh(context) is not { } fresh)
            {
                return null;
            }

            await using (fresh.ConfigureAwait(false))
            {
                return await ReadAsync(fresh, holder, ours, key.Properties, cancellationToken).ConfigureAwait(false);
            }
        }

        return await ReadAsync(context, holder, ours, key.Properties, cancellationToken).ConfigureAwait(false);
    }

    // The clashing row's key through context, then its read face through a read context on context's connection.
    private static async Task<object?> ReadAsync(
        DbContext context, Type holder, LambdaExpression ours, IReadOnlyList<IProperty> key, CancellationToken cancellationToken)
    {
        var found = await KeyOf(context, ours.Parameters[0].Type, ours, key, cancellationToken).ConfigureAwait(false);
        if (found is null)
        {
            return null;
        }

        var read = ReadDb.CreateContext();
        await using (read.ConfigureAwait(false))
        {
            OnConnectionOf(read, context);
            if (read.Model.GetEntityTypes().FirstOrDefault(t => t.ClrType == holder) is not { } face || ByKey(face, key, found) is not { } byKey)
            {
                return null;
            }

            return await RowOf(read, holder, byKey, cancellationToken).ConfigureAwait(false);
        }
    }

    // The clash, pinned to the refused row's own tenant on a table that keeps one: whatever the index's key and the
    // context's filter say, another tenant's row is never found. Null for a row of no tenant on such a table.
    private static LambdaExpression? InTenantOf(IEntityType entityType, LambdaExpression taken, Func<string, object?> valueOf)
    {
        if (entityType.FindProperty(Columns.TenantId) is not { } tenant)
        {
            return taken;
        }

        if (valueOf(Columns.TenantId) is not { } value)
        {
            return null;
        }

        var row = taken.Parameters[0];
        var same = Expression.Equal(StoredProperty.Of(row, tenant), QueryParameter.Of(value, tenant.ClrType));
        return Expression.Lambda(Expression.AndAlso(taken.Body, same), row);
    }

    // The read face's row whose key is the holder's: every key column of the aggregate, by name, on the face.
    private static LambdaExpression? ByKey(IEntityType face, IReadOnlyList<IProperty> key, object?[] values)
    {
        var row = Expression.Parameter(face.ClrType, "row");
        Expression? same = null;
        for (var i = 0; i < key.Count; i++)
        {
            if (face.FindProperty(key[i].Name) is not { } column)
            {
                return null;
            }

            var equal = Expression.Equal(StoredProperty.Of(row, column), QueryParameter.Of(values[i], column.ClrType));
            same = same is null ? equal : Expression.AndAlso(same, equal);
        }

        return same is null ? null : Expression.Lambda(same, row);
    }

    // The read context on the refusing context's own connection, in its transaction when it is in one — unless it joined
    // the Db.Transaction in progress already, which is that same one.
    private static void OnConnectionOf(DbContext read, DbContext context)
    {
        if (read.Database.CurrentTransaction is not null)
        {
            return;
        }

        read.Database.SetDbConnection(context.Database.GetDbConnection(), contextOwnsConnection: false);
        if (context.Database.CurrentTransaction is { } transaction)
        {
            read.Database.UseTransaction(transaction.GetDbTransaction());
        }
    }

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is an entity type of the context's model, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    private static Task<object?[]?> KeyOf(
        DbContext context, Type clrType, LambdaExpression taken, IReadOnlyList<IProperty> key, CancellationToken cancellationToken) =>
        (Task<object?[]?>)KeyMethod.MakeGenericMethod(clrType).Invoke(null, [context, taken, key, cancellationToken])!;

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is a read face of the read model, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped read face, always a reference type.")]
    private static Task<object?> RowOf(DbContext read, Type face, LambdaExpression byKey, CancellationToken cancellationToken) =>
        (Task<object?>)RowMethod.MakeGenericMethod(face).Invoke(null, [read, byKey, cancellationToken])!;

    // The first clashing row's key. The context's filters stay on: the tenant's.
    private static async Task<object?[]?> KeyOfAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, LambdaExpression taken, IReadOnlyList<IProperty> key, CancellationToken cancellationToken)
        where TEntity : class
    {
        var row = Expression.Parameter(typeof(TEntity), "row");
        var values = Expression.NewArrayInit(typeof(object), key.Select(p => Expression.Convert(StoredProperty.Of(row, p), typeof(object))));
        return await ISharedRow.SetOf<TEntity>(context, key[0].DeclaringType.ContainingEntityType)
            .AsNoTracking()
            .Where((Expression<Func<TEntity, bool>>)taken)
            .Select(Expression.Lambda<Func<TEntity, object?[]>>(values, row))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<object?> RowOfAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TFace>(
        DbContext read, LambdaExpression byKey, CancellationToken cancellationToken)
        where TFace : class =>
        await read.Set<TFace>()
            .AsNoTracking()
            .FirstOrDefaultAsync((Expression<Func<TFace, bool>>)byKey, cancellationToken)
            .ConfigureAwait(false);
}
