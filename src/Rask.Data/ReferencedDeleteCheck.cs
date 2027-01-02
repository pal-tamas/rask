using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Before a delete that is only tried (<see cref="DryRun" />): whether a row still points at what it would remove, through a
///     relationship the database would refuse it by — the sentence a refused delete says (<c>OnDelete(behavior, "…")</c>, else
///     the one of the two types' names), told before the delete is tried.
/// </summary>
/// <remarks>
///     <para>
///         One <c>EXISTS</c> per relationship that does not cascade, over its foreign key's columns, with
///         every filter lifted — the database's key counts another tenant's row and an archived one as well. The first
///         that holds a row answers, as the database answers with the first constraint it trips.
///     </para>
///     <para>
///         A reference that clears (<c>ClearsOnDelete()</c>) refuses only by a row the save does not clear: another tenant's.
///     </para>
///     <para>
///         A relationship whose own rows the delete removes too — which of them stay is the save's to say — asks nothing.
///     </para>
/// </remarks>
internal static class ReferencedDeleteCheck
{
    private static readonly MethodInfo AnyMethod =
        ((MethodCallExpression)((Expression<Func<Task<bool>>>)(() => AnyBesidesAsync<object>(null!, null!, null!, 0, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly FieldInfo BoxedValue = typeof(StrongBox<object?>).GetField(nameof(StrongBox<object?>.Value))!;

    /// <summary>What the delete <paramref name="context" /> tracks would be refused for by a row still pointing at it.</summary>
    internal static async Task<List<FieldFailure>> FailuresAsync(DbContext context, CancellationToken cancellationToken)
    {
        var deleted = context.ChangeTracker.Entries()
            .Where(static e => e.State == EntityState.Deleted)
            .ToList();
        if (deleted.Count == 0)
        {
            return [];
        }

        var types = deleted.Select(static e => e.Metadata).Distinct().ToList();

        foreach (var key in ReferenceProbe.Refusing(types))
        {
            if (types.Exists(type => key.DeclaringEntityType.IsAssignableFrom(type) || type.IsAssignableFrom(key.DeclaringEntityType)))
            {
                continue;
            }

            var rows = deleted.Where(e => key.PrincipalEntityType.IsAssignableFrom(e.Metadata)).ToList();
            if (rows.Count > 0 && await HeldAsync(context, key, rows, cancellationToken).ConfigureAwait(false))
            {
                return [ReferencedDelete.About(ReferencedDelete.SentenceFor(key), key.GetConstraintName())];
            }
        }

        return [];
    }

    // Whether a row of the key's table points at any of the deleted rows, those the save has cleared aside: one EXISTS, the rows OR'd.
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is an entity type of the context's model, which EF Core already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    private static Task<bool> HeldAsync(DbContext context, IForeignKey key, List<EntityEntry> rows, CancellationToken cancellationToken)
    {
        var dependent = Expression.Parameter(key.DeclaringEntityType.ClrType, "row");
        Expression? any = null;

        foreach (var row in rows)
        {
            Expression? same = null;
            for (var i = 0; i < key.Properties.Count; i++)
            {
                var property = key.Properties[i];
                var value = row.OriginalValues[key.PrincipalKey.Properties[i]];
                var stored = StoredProperty.Of(dependent, property);
                var equal = Expression.Equal(
                    stored,
                    Expression.Convert(Expression.Field(Expression.Constant(new StrongBox<object?>(value)), BoxedValue), stored.Type));
                same = same is null ? equal : Expression.AndAlso(same, equal);
            }

            any = any is null ? same : Expression.OrElse(any, same!);
        }

        var cleared = ReferenceClearing.Clears(key)
            ? context.ChangeTracker.Entries().Count(e => key.DeclaringEntityType.IsAssignableFrom(e.Metadata) && ReferenceClearing.Cleared(context, e.Entity))
            : 0;

        return (Task<bool>)AnyMethod.MakeGenericMethod(key.DeclaringEntityType.ClrType)
            .Invoke(null, [context, key.DeclaringEntityType, Expression.Lambda(any!, dependent), cleared, cancellationToken])!;
    }

    private static async Task<bool> AnyBesidesAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, IEntityType type, LambdaExpression held, int cleared, CancellationToken cancellationToken)
        where TEntity : class
    {
        var rows = ISharedRow.SetOf<TEntity>(context, type).AsNoTracking().IgnoreQueryFilters().Where((Expression<Func<TEntity, bool>>)held);
        return cleared == 0
            ? await rows.AnyAsync(cancellationToken).ConfigureAwait(false)
            : await rows.CountAsync(cancellationToken).ConfigureAwait(false) > cleared;
    }
}
