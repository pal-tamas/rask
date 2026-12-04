using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     An administrator's hand on the rows every tenant shares (<see cref="ISharedBy{TTenant}" />): giving a tenant a row
///     before any of its rows names one, and taking it back.
/// </summary>
/// <remarks>
///     Both ask what every write of the aggregate asks — the role <c>admin</c> for an <see cref="ISharedBy{TTenant}" />
///     row, unless the aggregate's own <c>[Authorize]</c> says otherwise — and refuse anybody else with a
///     <see cref="ForbiddenException" />; a policy is asked of the row.
/// </remarks>
public static class SharedRows
{
    private static readonly MethodInfo NamesMethod =
        ((MethodCallExpression)((Expression<Func<Task<bool>>>)(() => NamesAsync<object>(null!, null!, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    /// <summary>
    ///     Makes <paramref name="tenant" /> use <paramref name="row" />, so it reads it from now on — <c>await
    ///     product.ShareWith(tenant)</c>. A row the tenant uses already writes nothing.
    /// </summary>
    /// <typeparam name="TTenant">The tenant aggregate.</typeparam>
    /// <param name="row">The shared row, saved.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ForbiddenException">The principal holds none of the roles sharing the aggregate asks.</exception>
    public static async Task ShareWith<TTenant>(this ISharedBy<TTenant> row, TTenant tenant, CancellationToken cancellationToken = default)
        where TTenant : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(tenant);
        var use = UseOf(row, tenant);
        await WriteAuthorization.Demand(use.Aggregate, row, WriteAuthorization.Save, cancellationToken).ConfigureAwait(false);

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await TenantSharingWrite.RunAsync(
                    context, context.Database.GetDbConnection(), context.Database.CurrentTransaction?.GetDbTransaction(), [use], cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            await context.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     Stops <paramref name="tenant" /> using <paramref name="row" />, so it no longer reads it — <c>await
    ///     product.StopSharingWith(tenant)</c>. Refused while a row of the tenant still names it.
    /// </summary>
    /// <typeparam name="TTenant">The tenant aggregate.</typeparam>
    /// <param name="row">The shared row, saved.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="ForbiddenException">The principal holds none of the roles sharing the aggregate asks.</exception>
    /// <exception cref="RaskValidationException">A row of the tenant still names <paramref name="row" />.</exception>
    public static async Task StopSharingWith<TTenant>(this ISharedBy<TTenant> row, TTenant tenant, CancellationToken cancellationToken = default)
        where TTenant : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(tenant);
        var use = UseOf(row, tenant);
        await WriteAuthorization.Demand(use.Aggregate, row, WriteAuthorization.Save, cancellationToken).ConfigureAwait(false);

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);

        using (TenantInFlight.Use(use.Tenant))
        {
            foreach (var reference in ReferencesTo(context.Model, use.Aggregate))
            {
                var named = await NamesAsync(context, reference, use.Id, cancellationToken).ConfigureAwait(false);
                if (named)
                {
                    throw new RaskValidationException([new FieldFailure(
                        $"The tenant still has {reference.DeclaringEntityType.ClrType.Name} rows that name this " +
                        $"{use.Aggregate.Name}, so it goes on using it.", [])]);
                }
            }
        }

        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await TenantSharingWrite.RemoveAsync(
                    context, context.Database.GetDbConnection(), context.Database.CurrentTransaction?.GetDbTransaction(), use, cancellationToken)
                .ConfigureAwait(false);
        }
        finally
        {
            await context.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    // The use the call is about, once the principal may make it.
    private static TenantUse UseOf<TTenant>(ISharedBy<TTenant> row, TTenant tenant)
        where TTenant : class, IAggregate
    {
        var aggregate = row.GetType();
        WriteAuthorization.DemandNow(aggregate, aggregate: null, WriteAuthorization.Save);

        var id = (row as IKeyedEntity)?.Key
                 ?? throw new InvalidOperationException($"This {aggregate.Name} has no key yet: save it before sharing it.");
        var carried = Carried((tenant as IKeyedEntity)?.Key)
                      ?? throw new InvalidOperationException($"This {typeof(TTenant).Name} has no key yet: save it first.");
        return new TenantUse(aggregate, carried, id);
    }

    // A tenant's key as the Guid the framework carries it in: a Guid, a number, the text of a Guid, a typed id.
    private static Guid? Carried(object? key) => key switch
    {
        string text => Guid.Parse(text),
        _ => TenantColumn.Carried(key),
    };

    // The references a tenant's table holds to the shared aggregate.
    private static IEnumerable<IForeignKey> ReferencesTo(IModel model, Type aggregate) =>
        model.GetEntityTypes()
            .Where(static e => ConventionRegistry.IsPerTenant(e.ClrType))
            .SelectMany(static e => e.GetDeclaredForeignKeys())
            .Where(k => k.PrincipalEntityType.ClrType == aggregate && k.Properties.Count == 1);

    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "Closed over a mapped entity type, which the model already roots.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a mapped entity type, always a reference type.")]
    private static Task<bool> NamesAsync(DbContext context, IForeignKey reference, object id, CancellationToken cancellationToken) =>
        (Task<bool>)NamesMethod.MakeGenericMethod(reference.DeclaringEntityType.ClrType)
            .Invoke(null, [context, reference, id, cancellationToken])!;

    // Set<TDependent>().Any(row => row.ProductId == id), through the tenant's filter.
    private static Task<bool> NamesAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(
        DbContext context, IForeignKey reference, object id, CancellationToken cancellationToken)
        where TDependent : class
    {
        var row = Expression.Parameter(typeof(TDependent), "row");
        var stored = StoredProperty.Of(row, reference.Properties[0]);
        var named = Expression.Equal(stored, Expression.Convert(Expression.Constant(id), stored.Type));
        return context.Set<TDependent>().AsNoTracking()
            .AnyAsync(Expression.Lambda<Func<TDependent, bool>>(named, row), cancellationToken);
    }
}
