using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Auth;
using Rask.Outbox;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     Rask's own tables under two releases at once: the migration an app scaffolds from 3167 to this Rask, run on the
///     provider, then the workers and the sign-ins of both on the same rows. What the older one claims, reads, changes and
///     ends, the newer one reads, and the other way round.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class RaskTablesOverlapTests(ProviderLeg leg) : ParityTests<RaskTablesBeforeContext>(leg)
{
    private static readonly Moment Later = Moment.At(new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero));

    [Fact]
    public async Task The_outbox_worker_of_the_release_before_claims_and_publishes_events_this_release_raised()
    {
        await ExpandAsync();
        await using (var now = Now())
        {
            now.Add(OutboxMessage.For("Shipped", "{\"n\":1}", "Notify", "Order:1", Moment.Now));
            now.Add(OutboxMessage.For("Shipped", "{\"n\":2}", "Notify", "Order:2", Moment.Now));
            await now.SaveChangesAsync(Ct);
        }
        await using (var enqueuing = Open())
        {
            enqueuing.Add(new OutboxRowBefore { Type = "Shipped", Payload = "{\"n\":3}", Handler = "Notify" });
            await enqueuing.SaveChangesAsync(Ct);
        }

        var token = Guid.NewGuid();
        await using (var worker = Open())
        {
            await worker.Set<OutboxRowBefore>().Where(static m => m.ProcessedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(static m => m.ClaimToken, token).SetProperty(static m => m.ClaimedUntil, Later).SetProperty(static m => m.Attempts, static m => m.Attempts + 1), Ct);
            foreach (var message in await worker.Set<OutboxRowBefore>().Where(m => m.ClaimToken == token).ToListAsync(Ct))
            {
                message.ProcessedAt = message.CreatedAt;
                message.Error = "published by the release before: " + message.Payload;
            }

            await worker.SaveChangesAsync(Ct);
        }
        await using var after = Now();
        var published = await after.Set<OutboxMessage>().AsNoTracking().OrderBy(static m => m.Payload).ToListAsync(Ct);

        Assert.Equal(["{\"n\":1}", "{\"n\":2}", "{\"n\":3}"], published.Select(static m => m.Payload));
        Assert.All(published, static m => Assert.Equal(("published by the release before: " + m.Payload, 1), (m.Error, m.Attempts)));
        Assert.All(published, static m => Assert.InRange((m.ProcessedAt!.Utc - DateTimeOffset.UtcNow).TotalMinutes, -5, 5));
    }

    [Fact]
    public async Task This_release_s_outbox_reads_and_publishes_events_the_release_before_raised()
    {
        RequireServer();
        await using (var enqueuing = Open())
        {
            enqueuing.Add(new OutboxRowBefore { Type = "Shipped", Payload = "before the migration", Handler = "Notify" });
            await enqueuing.SaveChangesAsync(Ct);
        }
        await ExpandAsync();
        await using (var enqueuing = Open())
        {
            enqueuing.Add(new OutboxRowBefore { Type = "Shipped", Payload = "during the overlap", Handler = "Notify" });
            await enqueuing.SaveChangesAsync(Ct);
        }

        await using (var worker = Now())
        {
            foreach (var message in await worker.Set<OutboxMessage>().ToListAsync(Ct))
            {
                message.Published(Moment.Now);
            }

            await worker.SaveChangesAsync(Ct);
        }
        await using var before = Open();
        var published = await before.Set<OutboxRowBefore>().AsNoTracking().Where(static m => m.ProcessedAt != null).Select(static m => m.Payload).Order().ToListAsync(Ct);

        Assert.Equal(["before the migration", "during the overlap"], published);
    }

    [Fact]
    public async Task Jobs_and_recurring_jobs_are_added_read_and_finished_by_either_release()
    {
        await ExpandAsync();
        await using (var now = Now())
        {
            now.Add(Job.For("Import", "ours", Moment.Now, "loads"));
            now.Add(RecurringJobState.For("nightly"));
            await now.SaveChangesAsync(Ct);
        }
        await using (var old = Open())
        {
            old.Add(new JobRowBefore { Type = "Import", Payload = "theirs" });
            old.Add(new RecurringRowBefore { Name = "hourly" });
            (await old.Set<JobRowBefore>().SingleAsync(static j => j.Payload == "ours", Ct)).ProcessedAt = Moment.Now;
            (await old.Set<RecurringRowBefore>().SingleAsync(static r => r.Name == "nightly", Ct)).LastEnqueuedAt = Moment.Now;
            await old.SaveChangesAsync(Ct);
        }
        await using (var now = Now())
        {
            (await now.Set<Job>().SingleAsync(static j => j.Payload == "theirs", Ct)).Completed(Moment.Now);
            await now.SaveChangesAsync(Ct);
        }

        await using var before = Open();
        await using var after = Now();
        var finished = await before.Set<JobRowBefore>().AsNoTracking().CountAsync(static j => j.ProcessedAt != null && !j.Awaited && !j.Shared && !j.Uninterruptible, Ct);
        var jobs = await after.Set<Job>().AsNoTracking().CountAsync(static j => j.ProcessedAt != null, Ct);
        var recurring = await after.Set<RecurringJobState>().AsNoTracking().OrderBy(static r => r.Name).ToListAsync(Ct);

        Assert.Equal((2, 2), (finished, jobs));
        Assert.Equal([("hourly", false), ("nightly", true)], recurring.Select(static r => (r.Name, r.LastEnqueuedAt is not null)));
    }

    [Fact]
    public async Task A_session_started_seen_and_ended_by_one_release_is_that_for_the_other()
    {
        await ExpandAsync();
        var (user, theirs) = (Guid.NewGuid(), new SessionRowBefore { UserAgent = "theirs", ExpiresAt = Later });
        theirs.UserId = user;
        var (ours, ended) = (Session.Start(user, "::1", "ours", persistent: true, Moment.Now, Later), Session.Start(user, "::1", "ended", persistent: false, Moment.Now, Later));
        await using (var now = Now())
        {
            now.AddRange(ours, ended);
            await now.SaveChangesAsync(Ct);
        }
        await using (var old = Open())
        {
            old.Add(theirs);
            (await old.Set<SessionRowBefore>().SingleAsync(s => s.Id == ours.Id, Ct)).LastSeenAt = Later;
            await old.SaveChangesAsync(Ct);
        }
        await using (var now = Now())
        {
            (await now.Set<Session>().SingleAsync(s => s.Id == theirs.Id, Ct)).ActIn(user);
            (await now.Set<Session>().SingleAsync(s => s.Id == ended.Id, Ct)).End(Moment.Now);
            await now.SaveChangesAsync(Ct);
        }
        await using (var old = Open())
        {
            // The release before ends a session: its expiry moved to now, and the stamp that hides the row.
            var signedOut = await old.Set<SessionRowBefore>().SingleAsync(s => s.Id == ours.Id, Ct);
            (signedOut.ExpiresAt, signedOut.DeletedAt) = (Moment.Now, Moment.Now);
            await old.SaveChangesAsync(Ct);
        }

        await using var before = Open();
        await using var after = Now();
        var live = await before.Set<SessionRowBefore>().AsNoTracking().Where(static s => s.ExpiresAt == Later).ToListAsync(Ct);
        var seen = await after.Set<Session>().AsNoTracking().ToDictionaryAsync(static s => s.UserAgent!, Ct);
        var stamped = await OverlapSoftDelete.IsStampedAsync<Session>(after, ours.Id, Ct);

        Assert.Equal(("theirs", (Guid?)user), (Assert.Single(live).UserAgent, live[0].ActingInTenant));
        Assert.Equal((Later, 1), (seen["theirs"].ExpiresAt, seen["theirs"].Version.Value));
        Assert.Equal(Later, seen["ours"].LastSeenAt);
        Assert.True(seen["ours"].ExpiresAt < Later);
        Assert.True(stamped);
    }

    [Fact]
    public async Task A_passkey_added_used_and_removed_by_one_release_is_that_for_the_other()
    {
        await ExpandAsync();
        var user = Guid.NewGuid();
        var (ours, gone) = (Key(user, "ours", 1), Key(user, "gone", 2));
        var theirs = new PasskeyRowBefore { UserId = user, Name = "theirs", CredentialId = [3], PublicKey = [3], Algorithm = -7 };
        await using (var now = Now())
        {
            now.AddRange(ours, gone);
            await now.SaveChangesAsync(Ct);
        }
        await using (var old = Open())
        {
            old.Add(theirs);
            (await old.Set<PasskeyRowBefore>().SingleAsync(p => p.Id == ours.Id, Ct)).SignCount = 41;
            await old.SaveChangesAsync(Ct);
        }
        await using (var now = Now())
        {
            (await now.Set<Passkey>().SingleAsync(p => p.Id == theirs.Id, Ct)).Used(7, Later);
            now.Remove(await now.Set<Passkey>().SingleAsync(p => p.Id == gone.Id, Ct));
            await now.SaveChangesAsync(Ct);
        }

        await using var before = Open();
        await using var after = Now();
        var listed = await before.Set<PasskeyRowBefore>().AsNoTracking().OrderBy(static p => p.Name).ToListAsync(Ct);
        var counted = await after.Set<Passkey>().AsNoTracking().SingleAsync(p => p.Id == ours.Id, Ct);

        Assert.Equal([("ours", 41u, 1), ("theirs", 7u, 1)], listed.Select(static p => (p.Name, p.SignCount, p.Version)));
        Assert.Equal(41u, counted.SignCount);
    }

    [Fact]
    public async Task The_migration_after_drops_what_was_retired_the_rows_the_release_before_ended_too()
    {
        var contract = await ExpandAsync();
        await using (var old = Open())
        {
            old.Add(new SessionRowBefore { UserAgent = "signed out", ExpiresAt = Moment.Now, DeletedAt = Moment.Now });
            old.Add(new SessionRowBefore { UserAgent = "live", ExpiresAt = Later });
            await old.SaveChangesAsync(Ct);
        }

        var pending = await OverlapSteps.IsPendingAsync(Now, contract);
        await OverlapSteps.ApplyAsync(Now, contract);
        await using (var next = Now())
        {
            next.Add(OutboxMessage.For("Shipped", "after the drop", "Notify", Moment.Now));
            await next.SaveChangesAsync(Ct);
        }
        await using var after = Now();
        var sessions = await after.Set<Session>().AsNoTracking().Select(static s => s.UserAgent).ToListAsync(Ct);

        Assert.False(pending);
        Assert.Equal(3, contract.Up.OfType<DropColumnOperation>().Count());
        Assert.Equal(["live"], sessions);
        Assert.Equal(1, await after.Set<OutboxMessage>().CountAsync(Ct));
    }

    private protected override RaskTablesBeforeContext Open() => Leg.Open<RaskTablesBeforeContext>(static o => new RaskTablesBeforeContext(o));

    private RaskTablesExpandContext Expanding() => Leg.Open<RaskTablesExpandContext>(static o => new RaskTablesExpandContext(o));

    private RaskTablesNowContext Now() => Leg.Open<RaskTablesNowContext>(static o => new RaskTablesNowContext(o));

    // The first migration scaffolded over 3167 applied; the one after it returned.
    private async Task<OverlapStep> ExpandAsync()
    {
        RequireServer();
        var (expand, contract) = await OverlapSteps.ScaffoldAsync(Open, Expanding, Now);
        Assert.DoesNotContain(expand.Up, static o => o is CreateTableOperation or DropTableOperation or DropColumnOperation or RenameColumnOperation);
        await OverlapSteps.ApplyAsync(Now, expand);
        return contract;
    }

    private static Passkey Key(Guid user, string name, byte credential) =>
        Passkey.Register(user, name, [credential], [credential], -7, signCount: 0, backedUp: false, transports: null, Moment.Now);
}

public sealed class SqliteRaskTablesOverlapTests() : RaskTablesOverlapTests(ProviderLeg.Sqlite("rask-tables"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerRaskTablesOverlapTests() : RaskTablesOverlapTests(ProviderLeg.SqlServer("rask_e2e_rask_tables"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresRaskTablesOverlapTests() : RaskTablesOverlapTests(ProviderLeg.Postgres(RaskTables.Schema));
