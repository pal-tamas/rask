using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A flagship opts into deletion with a <c>Delete()</c> of its own that refuses a pinned one before it calls
///     <c>base.Delete()</c>: every way Rask deletes calls it.
/// </summary>
public sealed class Flagship : Aggregate<int>, IVersioned
{
    private Flagship() { } // EF materialization

    public string Name { get; private set; } = "";

    public bool Pinned { get; private set; }

    public static Flagship Named(string name, bool pinned = false) => new() { Name = name, Pinned = pinned };

    public new void Delete()
    {
        if (Pinned)
        {
            throw new PinnedFlagship();
        }

        base.Delete();
    }
}

/// <summary>A brig keeps its row when it is deleted: <c>ISoftDeletes</c>, with the same opt-in.</summary>
public sealed class Brig : Aggregate<int>, IVersioned, ISoftDeletes
{
    private Brig() { } // EF materialization

    public string Name { get; private set; } = "";

    public static Brig Named(string name) => new() { Name = name };

    public new void Delete() => base.Delete();
}

/// <summary>What a pinned flagship's delete is refused with.</summary>
public sealed class PinnedFlagship : Conflict
{
    public const string Said = "A pinned flagship stays.";

    public override string Sentence => Said;
}

public sealed class OwnDeleteDbContext(DbContextOptions<OwnDeleteDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_own_delete";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Flagship>();
        modelBuilder.Entity<Brig>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     The aggregate's own <c>Delete()</c> on every provider: the entry, the generated write and <c>Save()</c> after it each
///     call it, a refusal it throws keeps the row, and under <c>ISoftDeletes</c> the delete stamps it.
/// </summary>
public abstract class OwnDeleteParityTests(ProviderLeg leg) : ParityTests<OwnDeleteDbContext>(leg)
{
    private protected override OwnDeleteDbContext Open() => Leg.Open<OwnDeleteDbContext>(o => new OwnDeleteDbContext(o));

    [Fact]
    public async Task The_delete_entry_calls_the_aggregates_own_Delete_which_keeps_a_pinned_one_and_lets_another_go()
    {
        RequireServer();

        var refused = await OnTheSurface(async () =>
        {
            var pinned = Flagship.Named("Pinned", pinned: true);
            var loose = Flagship.Named("Loose");
            await pinned.Save(cancellationToken: Ct);
            await loose.Save(cancellationToken: Ct);
            await Flagship.Delete(loose.Id, loose.Version, Ct);
            return await Assert.ThrowsAsync<PinnedFlagship>(() => Flagship.Delete(pinned.Id, pinned.Version, Ct));
        });

        await using var db = Open();
        Assert.Equal(PinnedFlagship.Said, refused.Sentence);
        Assert.Equal(["Pinned"], await db.Set<Flagship>().Select(f => f.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_generated_write_calls_the_aggregates_own_Delete_too()
    {
        RequireServer();

        await OnTheSurface(async () =>
        {
            var pinned = Flagship.Named("Pinned", pinned: true);
            var loose = Flagship.Named("Loose");
            await pinned.Save(cancellationToken: Ct);
            await loose.Save(cancellationToken: Ct);
            await Flagship.Delete(loose.Id, version: null, cancellationToken: Ct);
            await Assert.ThrowsAsync<PinnedFlagship>(() => Flagship.Delete(pinned.Id, version: null, cancellationToken: Ct));
            return true;
        });

        await using var db = Open();
        Assert.Equal(["Pinned"], await db.Set<Flagship>().Select(f => f.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task Save_after_Delete_deletes_the_row()
    {
        RequireServer();

        await OnTheSurface(async () =>
        {
            var loose = Flagship.Named("Loose");
            await loose.Save(cancellationToken: Ct);
            var found = await Flagship.Find(loose.Id, Ct);
            found.Delete();
            await found.Save(cancellationToken: Ct);
            return true;
        });

        await using var db = Open();
        Assert.Equal(0, await db.Set<Flagship>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_soft_deleting_aggregates_delete_stamps_its_row_and_every_read_hides_it()
    {
        RequireServer();

        await OnTheSurface(async () =>
        {
            var brig = Brig.Named("Swan");
            var other = Brig.Named("Heron");
            await brig.Save(cancellationToken: Ct);
            await other.Save(cancellationToken: Ct);
            await Brig.Delete(brig.Id, brig.Version, Ct);
            var found = await Brig.Find(other.Id, Ct);
            found.Delete();
            await found.Save(cancellationToken: Ct);
            return true;
        });

        await using var db = Open();
        Assert.Equal(0, await db.Set<Brig>().CountAsync(Ct));
        Assert.Equal(2, await db.Set<Brig>().IgnoreQueryFilters().CountAsync(b => b.DeletedAt != null, Ct));
    }
}

// Db.Configure is process-wide, so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteOwnDeleteParityTests() : OwnDeleteParityTests(ProviderLeg.Sqlite("own-delete"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerOwnDeleteParityTests() : OwnDeleteParityTests(ProviderLeg.SqlServer("rask_e2e_own_delete"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresOwnDeleteParityTests() : OwnDeleteParityTests(ProviderLeg.Postgres(OwnDeleteDbContext.Schema));
