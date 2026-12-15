using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A tank: <c>Creating()</c> refuses a new one already sealed, <c>Updating(changed)</c> lets a sealed one only fill — read
///     against what the provider handed back as the stored litres — and <c>Deleting()</c> keeps one that still holds some.
/// </summary>
public sealed class HookTank : Aggregate<int>, IVersioned
{
    public const string BornSealed = "A new tank is not sealed.";
    public const string OnlyFills = "A sealed tank only fills.";
    public const string EmptyFirst = "Empty the tank first.";

    private HookTank() { } // EF materialization

    public string Name { get; private set; } = "";

    public decimal Litres { get; private set; }

    public bool Sealed { get; private set; }

    // What changed.Was(() => Litres) read last.
    internal static decimal? WasLitres { get; set; }

    public static HookTank Named(string name, decimal litres) => new() { Name = name, Litres = litres };

    public static HookTank SealedAt(string name, decimal litres) => new() { Name = name, Litres = litres, Sealed = true };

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

public sealed class HookTankDbContext(DbContextOptions<HookTankDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_hooks";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<HookTank>(b => b.Property(t => t.Litres).HasPrecision(18, 2));
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     The rule hooks on every provider: each asked on its own path, and <c>Updating(changed)</c>'s old value the one the
///     provider stored and read back, a decimal included.
/// </summary>
public abstract class HookParityTests(ProviderLeg leg) : ParityTests<HookTankDbContext>(leg)
{
    private protected override HookTankDbContext Open() => Leg.Open<HookTankDbContext>(o => new HookTankDbContext(o));

    [Fact]
    public async Task Creating_refuses_a_new_sealed_tank_and_nothing_is_written()
    {
        RequireServer();

        var refused = await OnTheSurface(() =>
            Assert.ThrowsAnyAsync<UnprocessableContent>(() => HookTank.SealedAt("T1", 10m).Save(cancellationToken: Ct)));

        await using var db = Open();
        Assert.Equal((HookTank.BornSealed, "Sealed"), (Assert.Single(refused.Failures).Message, Assert.Single(Assert.Single(refused.Failures).Fields)));
        Assert.Equal(0, await db.Set<HookTank>().CountAsync(Ct));
    }

    [Fact]
    public async Task Updating_reads_the_stored_value_and_lets_a_sealed_tank_only_fill()
    {
        RequireServer();

        var (was, refused) = await OnTheSurface(async () =>
        {
            var tank = HookTank.Named("T1", 12.5m);
            await tank.Save(cancellationToken: Ct);
            var stored = (await HookTank.Find(tank.Id, Ct))!;
            stored.Seal();
            stored.Pour(20.25m);
            await stored.Save(cancellationToken: Ct);
            var was = HookTank.WasLitres;
            var again = (await HookTank.Find(tank.Id, Ct))!;
            again.Pour(3m);
            return (was, await Assert.ThrowsAnyAsync<UnprocessableContent>(() => again.Save(cancellationToken: Ct)));
        });

        await using var db = Open();
        Assert.Equal(12.5m, was);
        Assert.Equal(HookTank.OnlyFills, Assert.Single(refused.Failures).Message);
        Assert.Equal(20.25m, await db.Set<HookTank>().Select(t => t.Litres).SingleAsync(Ct));
    }

    [Fact]
    public async Task Deleting_keeps_a_tank_that_holds_some_and_lets_an_empty_one_go()
    {
        RequireServer();

        var refused = await OnTheSurface(async () =>
        {
            var full = HookTank.Named("Full", 5m);
            var empty = HookTank.Named("Empty", 0m);
            await full.Save(cancellationToken: Ct);
            await empty.Save(cancellationToken: Ct);
            var goes = (await HookTank.Find(empty.Id, Ct))!;
            goes.Delete();
            await goes.Save(cancellationToken: Ct);
            var stays = (await HookTank.Find(full.Id, Ct))!;
            stays.Delete();
            return await Assert.ThrowsAsync<InUse>(() => stays.Save(cancellationToken: Ct));
        });

        await using var db = Open();
        Assert.Equal(HookTank.EmptyFirst, Assert.Single(refused.Failures).Message);
        Assert.Equal(["Full"], await db.Set<HookTank>().Select(t => t.Name).ToListAsync(Ct));
    }
}

// Db.Configure is process-wide, so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteHookParityTests() : HookParityTests(ProviderLeg.Sqlite("hooks"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerHookParityTests() : HookParityTests(ProviderLeg.SqlServer("rask_e2e_hooks"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresHookParityTests() : HookParityTests(ProviderLeg.Postgres(HookTankDbContext.Schema));
