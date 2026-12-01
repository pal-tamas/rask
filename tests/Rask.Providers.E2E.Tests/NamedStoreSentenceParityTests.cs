using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests;

/// <summary>A pilot's licence, issued once a year: its rule names the pilot holding it.</summary>
public sealed class LicensedPilot : Aggregate<Guid>
{
    private LicensedPilot() { } // EF materialization

    public string Name { get; private set; } = "";

    public string Licence { get; private set; } = "";

    public int Year { get; private set; }

    public static LicensedPilot Of(string name, string licence, int year) =>
        new() { Id = Guid.CreateVersion7(), Name = name, Licence = licence, Year = year };

    public static void Configure(EntityTypeBuilder<LicensedPilot> b) =>
        b.HasIndex(p => new { p.Licence, p.Year }).IsUnique(taken => $"{taken.Licence}/{taken.Year} is {taken.Name}'s.");
}

/// <summary>A tug its tows keep from being deleted: the refusal counts them and names the first.</summary>
public sealed class HarbourTug : Aggregate<Guid>
{
    private HarbourTug() { } // EF materialization

    public string Name { get; private set; } = "";

    public static HarbourTug Named(string name) => new() { Id = Guid.CreateVersion7(), Name = name };

    public static void Configure(EntityTypeBuilder<HarbourTug> b) =>
        b.WhenReferenced<HarbourTow>(refs => $"{refs.Count} tows (e.g. {refs.First.Ship}).");
}

/// <summary>A ship towed by a tug.</summary>
public sealed class HarbourTow : Aggregate<Guid>
{
    private HarbourTow() { } // EF materialization

    public string Ship { get; private set; } = "";

    public Guid HarbourTugId { get; private set; }

    public static HarbourTow Of(string ship, Guid tug) => new() { Id = Guid.CreateVersion7(), Ship = ship, HarbourTugId = tug };

    public static void Configure(EntityTypeBuilder<HarbourTow> b) =>
        b.HasOne<HarbourTug>().WithMany().HasForeignKey(t => t.HarbourTugId).OnDelete(DeleteBehavior.Restrict);
}

public sealed class HarbourDbContext(DbContextOptions<HarbourDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_named_sentences";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<LicensedPilot>(LicensedPilot.Configure);
        modelBuilder.Entity<HarbourTug>(HarbourTug.Configure);
        modelBuilder.Entity<HarbourTow>(HarbourTow.Configure);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A store rule's sentence that names a row reads it after the database refused, on every provider — and inside a
///     <c>Db.Transaction</c>, where PostgreSQL aborts a transaction on an error and EF Core's savepoint is what keeps the
///     read (and the work after it) going.
/// </summary>
public abstract class NamedStoreSentenceParityTests(ProviderLeg leg) : ParityTests<HarbourDbContext>(leg)
{
    [Fact]
    public async Task A_duplicate_in_a_composite_index_names_the_row_it_collided_with()
    {
        RequireServer();
        await SavedAsync(LicensedPilot.Of("Ada", "L-1", 2026));

        var refused = await Configured(() => Assert.ThrowsAsync<RaskValidationException>(() => SavedAsync(LicensedPilot.Of("Bob", "L-1", 2026))));

        Assert.Equal(["L-1/2026 is Ada's."], refused.Errors["Licence"]);
        Assert.Equal(["L-1/2026 is Ada's."], refused.Errors["Year"]);
    }

    [Fact]
    public async Task Inside_a_transaction_the_row_is_named_and_the_transaction_goes_on_where_the_database_keeps_it()
    {
        RequireServer();
        await SavedAsync(LicensedPilot.Of("Ada", "L-2", 2026));
        await using var probe = Open();
        var dooms = probe.Database.IsSqlServer(); // XACT_ABORT ON: a refused insert rolls the whole transaction back
        RaskValidationException? refused = null;
        var after = -1;

        var outcome = await Record.ExceptionAsync(() => Configured(() => Db.Transaction(async () =>
        {
            refused = await Assert.ThrowsAsync<RaskValidationException>(async () =>
            {
                var joined = Db.CreateContext();
                await using (joined)
                {
                    joined.Add(LicensedPilot.Of("Bob", "L-2", 2026));
                    await joined.SaveChangesAsync(Ct);
                }
            });
            after = await LicensedPilot.Count(cancellationToken: Ct);
            return after;
        }, cancellationToken: Ct)));

        Assert.Equal(["L-2/2026 is Ada's."], refused!.Errors["Licence"]);
        Assert.Equal(dooms, outcome is not null);
        Assert.Equal(dooms ? -1 : 1, after);
    }

    [Fact]
    public async Task A_refused_delete_counts_the_rows_pointing_at_it_and_names_the_first()
    {
        RequireServer();
        var tug = HarbourTug.Named("Hercules");
        await SavedAsync(tug);
        await SavedAsync(HarbourTow.Of("Aurora", tug.Id));
        await SavedAsync(HarbourTow.Of("Borealis", tug.Id));

        var refused = await Configured(async () =>
        {
            await using var db = Open();
            db.Remove(await db.Set<HarbourTug>().SingleAsync(Ct));
            return await Assert.ThrowsAsync<RaskValidationException>(() => db.SaveChangesAsync(Ct));
        });

        Assert.Equal(["2 tows (e.g. Aurora)."], refused.Errors[""]);
    }

    private protected override HarbourDbContext Open() => Leg.Open<HarbourDbContext>(o => new HarbourDbContext(o));

    // Db and the read faces pointed at the leg for this flow alone, as ReadForUpdateParityTests does.
    private async Task<T> Configured<T>(Func<Task<T>> facts)
    {
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(() => Leg.Open<RaskReadDbContext>(o => new RaskReadDbContext(o)));
        return await facts();
    }

    private async Task SavedAsync(object row)
    {
        await using var db = Open();
        db.Add(row);
        await db.SaveChangesAsync(Ct);
    }
}

// Db and ReadDb bindings are per flow, but another class's Db.Reset() is process-wide: run beside the servers' facts.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteNamedStoreSentenceParityTests() : NamedStoreSentenceParityTests(ProviderLeg.Sqlite("named-sentences"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerNamedStoreSentenceParityTests() : NamedStoreSentenceParityTests(ProviderLeg.SqlServer("rask_e2e_named_sentences"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresNamedStoreSentenceParityTests() : NamedStoreSentenceParityTests(ProviderLeg.Postgres(HarbourDbContext.Schema));
