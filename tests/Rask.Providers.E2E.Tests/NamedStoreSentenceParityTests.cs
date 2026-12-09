using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests;

/// <summary>A tug its tows keep from being deleted: the refusal counts them and names the first.</summary>
public sealed class HarbourTug : Aggregate<Guid>
{
    private HarbourTug() { } // EF materialization

    public string Name { get; private set; } = "";

    public static HarbourTug Named(string name) => new() { Name = name };

    public static void Configure(EntityTypeBuilder<HarbourTug> b) =>
        b.WhenReferenced<HarbourTow>(refs => $"{refs.Count} tows (e.g. {refs.First.Ship}).");
}

/// <summary>A ship towed by a tug.</summary>
public sealed class HarbourTow : Aggregate<Guid>
{
    private HarbourTow() { } // EF materialization

    public string Ship { get; private set; } = "";

    public Guid HarbourTugId { get; private set; }

    public static HarbourTow Of(string ship, Guid tug) => new() { Ship = ship, HarbourTugId = tug };

    public static void Configure(EntityTypeBuilder<HarbourTow> b) =>
        b.HasOne<HarbourTug>().WithMany().HasForeignKey(t => t.HarbourTugId).OnDelete(DeleteBehavior.Restrict);
}

public sealed class HarbourDbContext(DbContextOptions<HarbourDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_named_sentences";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<HarbourTug>(HarbourTug.Configure);
        modelBuilder.Entity<HarbourTow>(HarbourTow.Configure);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A store rule's sentence that names a row reads it after the database refused, on every provider.
/// </summary>
public abstract class NamedStoreSentenceParityTests(ProviderLeg leg) : ParityTests<HarbourDbContext>(leg)
{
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
            return await Assert.ThrowsAsync<InUse>(() => db.SaveChangesAsync(Ct));
        });

        Assert.Equal("2 tows (e.g. Aurora).", Assert.Single(refused.Failures).Message);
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
