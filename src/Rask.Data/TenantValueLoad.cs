using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     Fills a loaded shared aggregate's <see cref="BelongsToTenant{TAggregate}" /> references with the tenant in flight's
///     values: one read of its sharing row, through the filter that reads that tenant's row only. A tenant that does not use
///     the row — or no tenant at all, or every tenant at once — reads none.
/// </summary>
internal static class TenantValueLoad
{
    private static readonly FieldInfo BoxedValue = typeof(StrongBox<object?>).GetField(nameof(StrongBox<object?>.Value))!;

    /// <summary>Fills <paramref name="entity" />'s references and remembers them as read.</summary>
    internal static async Task FillAsync(DbContext context, object? entity, CancellationToken cancellationToken)
    {
        // One read already — a row the caller's context tracks, handed back again — keeps what the caller set on it since.
        if (entity is null || !TenantValues.Any || TenantValues.IsRead(entity) ||
            TenantValues.Of(entity.GetType()) is not { Count: > 0 } declarations)
        {
            return;
        }

        var row = await RowAsync(context, entity, cancellationToken).ConfigureAwait(false);
        foreach (var declaration in declarations)
        {
            declaration.Write(entity, row?.GetValueOrDefault(declaration.KeyName));
        }

        TenantValues.Remember(entity);
    }

    // The tenant's sharing row of the aggregate, or null: none with no tenant in flight.
    private static async Task<Dictionary<string, object>?> RowAsync(DbContext context, object entity, CancellationToken cancellationToken)
    {
        var type = entity.GetType();
        if (TenantSharing.InFlight() is null ||
            (entity as IKeyedEntity)?.Key is not { } key ||
            context.Model.FindEntityType(TenantSharing.NameOf(type)) is not { } sharing ||
            sharing.FindProperty(TenantSharing.KeyOf(type)) is not { } keyColumn)
        {
            return null;
        }

        var row = Expression.Parameter(typeof(Dictionary<string, object>), "sharing");
        var stored = StoredProperty.Of(row, keyColumn);
        var given = Expression.Convert(Expression.Field(Expression.Constant(new StrongBox<object?>(key)), BoxedValue), stored.Type);
        var rows = context.Set<Dictionary<string, object>>(sharing.Name);

        return await rows.AsNoTracking()
            .Where(Expression.Lambda<Func<Dictionary<string, object>, bool>>(Expression.Equal(stored, given), row))
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
