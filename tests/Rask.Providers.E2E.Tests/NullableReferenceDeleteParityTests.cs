using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests;

/// <summary>A slipway: what the hulls and the winches below name.</summary>
public sealed class Slipway : Aggregate<Guid>
{
    private Slipway() { }

    public string Name { get; private set; } = "";

    public static Slipway Named(string name) => new() { Name = name };

    public new void Delete() => base.Delete();
}

/// <summary>A hull on a slipway or none: the slipway's delete clears it.</summary>
public sealed class Hull : Aggregate<Guid>
{
    private Hull() { }

    public References<Slipway>? On { get; private set; }

    public static Hull Laid(Slipway slipway) => new() { On = slipway };

    public static void Configure(EntityTypeBuilder<Hull> builder) => builder.Reference(h => h.On).ClearsOnDelete();

    public new void Delete() => base.Delete();
}

/// <summary>A winch at a slipway or none, saying nothing of a delete: the slipway stays while it is there.</summary>
public sealed class Winch : Aggregate<Guid>
{
    private Winch() { }

    public References<Slipway>? At { get; private set; }

    public static Winch Bolted(Slipway slipway) => new() { At = slipway };

    public new void Delete() => base.Delete();
}

public sealed class SlipwayDbContext(DbContextOptions<SlipwayDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_nullable_refs";

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (string.Equals(Database.ProviderName, "Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal))
        {
            modelBuilder.HasDefaultSchema(Schema);
        }

        modelBuilder.Entity<Slipway>();
        modelBuilder.Entity<Hull>(Hull.Configure);
        modelBuilder.Entity<Winch>();
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     On every provider a nullable reference refuses its target's delete with Rask's sentence naming who uses it —
///     SQLite, which names no constraint, too — and one declared <c>ClearsOnDelete()</c> is cleared in the same save.
/// </summary>
public abstract class NullableReferenceDeleteParityTests(ProviderLeg leg) : ParityTests<SlipwayDbContext>(leg)
{
    [Fact]
    public async Task A_nullable_reference_refuses_the_delete_naming_who_uses_it()
    {
        RequireServer();
        await using var db = Open();
        var slipway = Slipway.Named("east");
        db.Add(slipway);
        await db.SaveChangesAsync(Ct);
        db.Add(Winch.Bolted(slipway));
        await db.SaveChangesAsync(Ct);
        db.ChangeTracker.Clear();

        db.Remove(await db.Set<Slipway>().SingleAsync(Ct));
        var refused = await Assert.ThrowsAsync<InUse>(() => db.SaveChangesAsync(Ct));

        var sentence = Assert.Single(refused.Failures).Message;
        Assert.Equal(ModelSentences.InUseBy("slipway", "winch"), sentence);
    }

    [Fact]
    public async Task A_reference_that_clears_is_cleared_in_the_same_save_and_its_version_moves()
    {
        RequireServer();
        await using var db = Open();
        var slipway = Slipway.Named("east");
        db.Add(slipway);
        await db.SaveChangesAsync(Ct);
        var hull = Hull.Laid(slipway);
        db.Add(hull);
        await db.SaveChangesAsync(Ct);
        var laid = hull.Version;
        db.ChangeTracker.Clear();

        db.Remove(await db.Set<Slipway>().SingleAsync(Ct));
        await db.SaveChangesAsync(Ct);

        db.ChangeTracker.Clear();
        var cleared = await db.Set<Hull>().SingleAsync(Ct);
        Assert.Equal(0, await db.Set<Slipway>().CountAsync(Ct));
        Assert.Null(cleared.On);
        Assert.Equal(new RowVersion(laid.Value + 1), cleared.Version);
    }

    private protected override SlipwayDbContext Open() => Leg.Open<SlipwayDbContext>(o => new SlipwayDbContext(o));
}

public sealed class SqliteNullableReferenceDeleteParityTests() : NullableReferenceDeleteParityTests(ProviderLeg.Sqlite("nullable-references"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerNullableReferenceDeleteParityTests() : NullableReferenceDeleteParityTests(ProviderLeg.SqlServer("rask_e2e_nullable_references"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresNullableReferenceDeleteParityTests() : NullableReferenceDeleteParityTests(ProviderLeg.Postgres(SlipwayDbContext.Schema));
