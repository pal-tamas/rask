using Microsoft.EntityFrameworkCore;
using Rask.Values;

namespace Rask.Auth;

/// <inheritdoc cref="IInstanceClaimStore"/>
/// <typeparam name="TContext">The application context that owns the auth tables.</typeparam>
/// <typeparam name="TUser">The application's user aggregate, whose accounts count as a claim.</typeparam>
internal sealed class InstanceClaimStore<TContext, TUser>(
    IDbContextFactory<TContext> factory, TimeProvider clock) : IInstanceClaimStore
    where TContext : DbContext
    where TUser : class
{
    // Claimed by its row, or by any account at all: an app that had its users before Rask.Auth — moved over with their
    // rows, never registered — has no claim row, and a first-run token there would hand its administrator role to whoever
    // registers next. A deleted account and one of any tenant count too.
    public async Task<bool> IsClaimedAsync(CancellationToken cancellationToken = default)
    {
        var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // A database with no tables yet (the first migration has not run, an E2E host makes its schema after it
            // answers) has no account and no claim: unclaimed, read without a query that fails (StoreSchema).
            if (!await Rask.Data.StoreSchema.IsMade(db, cancellationToken).ConfigureAwait(false))
            {
                return false;
            }

            return await db.Set<AuthInstanceClaim>().AnyAsync(cancellationToken).ConfigureAwait(false)
                   || await db.Set<TUser>().IgnoreQueryFilters().AnyAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<bool> TryClaimAsync(Guid userId, CancellationToken cancellationToken = default)
    {

        var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            db.Set<AuthInstanceClaim>().Add(new AuthInstanceClaim
            {
                Id = AuthInstanceClaim.SingletonId,
                AdminUserId = userId,
                ClaimedUtc = Timestamp.At(clock.GetUtcNow()),
            });

            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (DbUpdateException)
            {
                // The primary key is a constant, so the expected cause is the losing half of a race: somebody
                // else claimed the instance between our read and our write. That is the designed outcome, not a
                // fault — the caller simply becomes an ordinary user. Catching the constraint violation is the
                // point of the table; it is what removes the need to trust an isolation level.
                //
                // But a DbUpdateException is also what a dropped connection, a deadlock victim or a server that
                // refused the write raise, and on a client-server database those are routine. So the outcome is
                // read back rather than assumed, and WHOSE row it is matters as much as whether there is one:
                // - another account's row: we lost the race.
                // - OUR row: the write committed and only its acknowledgement failed — a connection dropped after
                //   the commit, or a retrying execution strategy re-ran the insert into its own constant key. We won, and
                //   reporting a loss would leave the instance claimed by an account that never got the role.
                // - no row: the write failed for some other reason, and that has to surface.
                var claimant = await ClaimantAsync(cancellationToken).ConfigureAwait(false);
                if (claimant is null)
                {
                    throw;
                }

                return claimant == userId;
            }
        }
    }

    private async Task<Guid?> ClaimantAsync(CancellationToken cancellationToken)
    {
        var db = await factory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            return await db.Set<AuthInstanceClaim>()
                .AsNoTracking()
                .Where(static c => c.Id == AuthInstanceClaim.SingletonId)
                .Select(static c => (Guid?)c.AdminUserId)
                .FirstOrDefaultAsync(cancellationToken)
                .ConfigureAwait(false);
        }
    }
}
