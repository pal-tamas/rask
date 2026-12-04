using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     <c>X.FindOrCreate</c>: the one aggregate a predicate matches, handed back as it is stored, or a new one built by its
///     factory and saved when none does.
/// </summary>
/// <remarks>
///     <para>
///         The match is read first, outside any transaction, so a found row costs one read and no write. Two callers that
///         both find nothing both build one; the unique index behind the match lets one insert through and refuses the
///         other — and that refusal is the race lost, not an error: the match is read again and the row that won is handed
///         back. Only a refusal by a unique index whose columns the match names is taken so (<see cref="MatchedIndexes" />);
///         any other — another index, a rule, <c>Validate()</c> — surfaces as from any save.
///     </para>
///     <para>
///         Inside a <c>Db.Transaction</c> the refusal surfaces too: the transaction the match would be read again in is the
///         one the database refused, and PostgreSQL has already ended it.
///     </para>
/// </remarks>
internal static class BulkFindOrCreate
{
    internal static async Task<T> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        Expression<Func<T, bool>> match, Func<Task<T>> create, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(match);
        ArgumentNullException.ThrowIfNull(create);
        cancellationToken = Ambient.Or(cancellationToken);
        Tenant.DemandForWrite(typeof(T));

        if (await FindAsync(match, cancellationToken).ConfigureAwait(false) is { } found)
        {
            return found;
        }

        var made = await create().ConfigureAwait(false);
        try
        {
            // A row every tenant shares is made by whoever met it first in a file: a loader, which asks no Create rule.
            if (ConventionRegistry.IsShared(typeof(T)))
            {
                WriteAuthorization.Admit(made);
            }

            return await GeneratedModelWrites.Save(made, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception refused) when (AmbientTransaction.Current is null && RefusedByTheMatchedIndex(refused, match))
        {
            var winner = await FindAsync(match, cancellationToken).ConfigureAwait(false);
            if (winner is null)
            {
                // The index holds a row the match does not see (soft-deleted, or differing in a column the match also
                // names): nobody won the race, so the refusal is the answer.
                throw;
            }

            return winner;
        }
    }

    private static async Task<T?> FindAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        Expression<Func<T, bool>> match, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        List<object> keys;
        var context = Db.CreateContext();
        await using (context.ConfigureAwait(false))
        {
            var key = BulkKeys.Of<T>(context, "FindOrCreate");
            keys = await BulkKeys.Read(Searched<T>(context).Where(match), key).Take(2).ToListAsync(cancellationToken)
                .ConfigureAwait(false);
        }

        return keys switch
        {
            [] => null,
            [var one] => await FoundAsync<T>(one, cancellationToken).ConfigureAwait(false)
                         ?? throw GeneratedModelWrites.Missing<T>(one),
            _ => throw new InvalidOperationException(
                $"{typeof(T).Name}.FindOrCreate matched more than one {typeof(T).Name}, so it cannot tell which to hand " +
                $"back: match on what makes one unique, and back it with a unique index (b.IsUnique(…))."),
        };
    }

    // A shared row is matched among every tenant's uses — the one a loader meets may be another tenant's so far — with
    // its soft delete still standing; any other aggregate through every filter it has.
    private static IQueryable<T> Searched<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(DbContext context)
        where T : class =>
        ConventionRegistry.IsShared(typeof(T))
            ? context.Set<T>().IgnoreQueryFilters([ModelBuilderExtensions.TenantFilter])
            : context.Set<T>();

    private static async Task<T?> FoundAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(object key, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        if (!ConventionRegistry.IsShared(typeof(T)))
        {
            return await GeneratedModelWrites.FindOrDefault<T>(key, cancellationToken).ConfigureAwait(false);
        }

        // Loaded across the tenants: the tenant in flight need not use it yet, and naming it is how it comes to.
        using (Tenant.Across())
        {
            return await GeneratedModelWrites.FindOrDefault<T>(key, cancellationToken).ConfigureAwait(false);
        }
    }

    // The save was refused by a unique index on the columns the match names — the race to create it, lost.
    private static bool RefusedByTheMatchedIndex<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(Exception refused, Expression<Func<T, bool>> match)
        where T : class
    {
        using var context = Db.CreateContext();
        var indexes = MatchedIndexes.Of(context.Model.FindEntityType(typeof(T)), match);
        if (indexes.Count == 0)
        {
            return false;
        }

        return refused is RaskValidationException { Failures.Count: > 0 } validation
            ? validation.Failures.All(failure => indexes.Exists(index =>
                string.Equals(index.GetDatabaseName(), failure.Source, StringComparison.Ordinal)))
            : UniqueViolation.IsViolationOf(refused, indexes);
    }
}
