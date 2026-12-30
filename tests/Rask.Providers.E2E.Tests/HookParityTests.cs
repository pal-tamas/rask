using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A yard: <c>Creating()</c> refuses a new one already sealed, <c>Updating(changed)</c> lets a sealed one only fill — read
///     against what the provider handed back as the stored litres — and <c>Deleting()</c> keeps one that still holds some.
/// </summary>
public sealed class HookYard : Aggregate<int>
{
    public const string BornSealed = "A new yard is not sealed.";
    public const string OnlyFills = "A sealed yard only fills.";
    public const string EmptyFirst = "Empty the yard first.";

    private HookYard() { } // EF materialization

    public string Name { get; private set; } = "";

    public decimal Litres { get; private set; }

    public bool Sealed { get; private set; }

    // What changed.Was(() => Litres) read last.
    internal static decimal? WasLitres { get; set; }

    public static HookYard Named(string name, decimal litres) => new() { Name = name, Litres = litres };

    public static HookYard SealedAt(string name, decimal litres) => new() { Name = name, Litres = litres, Sealed = true };

    public void Pour(decimal litres) => Litres = litres;

    public void Seal() => Sealed = true;

    protected override async IAsyncEnumerable<Problem> Creating()
    {
        if (Sealed)
        {
            yield return Problem.At(Sealed, BornSealed);
        }
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        if (changed.Has(() => Litres))
        {
            WasLitres = changed.Was(() => Litres);
            if (Sealed && Litres < WasLitres)
            {
                yield return Problem.At(Litres, OnlyFills);
            }
        }
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (Litres > 0)
        {
            yield return Problem.Whole(EmptyFirst);
        }
    }

    public new void Delete() => base.Delete();
}

public sealed class HookYardDbContext(DbContextOptions<HookYardDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_hooks";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<HookYard>(b => b.Property(t => t.Litres).HasPrecision(18, 2));
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     The rule hooks on every provider: each asked on its own path, and <c>Updating(changed)</c>'s old value the one the
///     provider stored and read back, a decimal included.
/// </summary>
public abstract class HookParityTests(ProviderLeg leg) : ParityTests<HookYardDbContext>(leg)
{
    private protected override HookYardDbContext Open() => Leg.Open<HookYardDbContext>(o => new HookYardDbContext(o));

    [Fact]
    public async Task Creating_refuses_a_new_sealed_yard_and_nothing_is_written()
    {
        RequireServer();

        var refused = await OnTheSurface(() =>
            Assert.ThrowsAnyAsync<UnprocessableContent>(() => HookYard.SealedAt("T1", 10m).Save(cancellationToken: Ct)));

        await using var db = Open();
        Assert.Equal((HookYard.BornSealed, "Sealed"), (Assert.Single(refused.Failures).Message, Assert.Single(Assert.Single(refused.Failures).Fields)));
        Assert.Equal(0, await db.Set<HookYard>().CountAsync(Ct));
    }

    [Fact]
    public async Task Updating_reads_the_stored_value_and_lets_a_sealed_yard_only_fill()
    {
        RequireServer();

        var (was, refused) = await OnTheSurface(async () =>
        {
            var yard = HookYard.Named("T1", 12.5m);
            await yard.Save(cancellationToken: Ct);
            var stored = (await HookYard.Find(yard.Id, Ct))!;
            stored.Seal();
            stored.Pour(20.25m);
            await stored.Save(cancellationToken: Ct);
            var was = HookYard.WasLitres;
            var again = (await HookYard.Find(yard.Id, Ct))!;
            again.Pour(3m);
            return (was, await Assert.ThrowsAnyAsync<UnprocessableContent>(() => again.Save(cancellationToken: Ct)));
        });

        await using var db = Open();
        Assert.Equal(12.5m, was);
        Assert.Equal(HookYard.OnlyFills, Assert.Single(refused.Failures).Message);
        Assert.Equal(20.25m, await db.Set<HookYard>().Select(t => t.Litres).SingleAsync(Ct));
    }

    [Fact]
    public async Task Deleting_keeps_a_yard_that_holds_some_and_lets_an_empty_one_go()
    {
        RequireServer();

        var refused = await OnTheSurface(async () =>
        {
            var full = HookYard.Named("Full", 5m);
            var empty = HookYard.Named("Empty", 0m);
            await full.Save(cancellationToken: Ct);
            await empty.Save(cancellationToken: Ct);
            var goes = (await HookYard.Find(empty.Id, Ct))!;
            goes.Delete();
            await goes.Save(cancellationToken: Ct);
            var stays = (await HookYard.Find(full.Id, Ct))!;
            stays.Delete();
            return await Assert.ThrowsAsync<InUse>(() => stays.Save(cancellationToken: Ct));
        });

        await using var db = Open();
        Assert.Equal(HookYard.EmptyFirst, Assert.Single(refused.Failures).Message);
        Assert.Equal(["Full"], await db.Set<HookYard>().Select(t => t.Name).ToListAsync(Ct));
    }
}

// Db.Configure is process-wide, so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteHookParityTests() : HookParityTests(ProviderLeg.Sqlite("hooks"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerHookParityTests() : HookParityTests(ProviderLeg.SqlServer("rask_e2e_hooks"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresHookParityTests() : HookParityTests(ProviderLeg.Postgres(HookYardDbContext.Schema));
