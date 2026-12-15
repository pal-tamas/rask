using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A cask with bare columns its context limits: a label's length, a volume's digits, and a NOT NULL cellar.</summary>
public sealed class FacetCask : Aggregate<int>
{
    private FacetCask() { } // EF materialization

    public string Label { get; private set; } = "";

    public string Cellar { get; private set; } = "";

    public decimal Volume { get; private set; }

    public static FacetCask Of(string label, string cellar, decimal volume) => new() { Label = label, Cellar = cellar, Volume = volume };

    public void Relabel(string label) => Label = label;
}

public sealed class FacetCaskDbContext(DbContextOptions<FacetCaskDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_column_facets";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<FacetCask>(b =>
        {
            b.Property(c => c.Label).HasMaxLength(6);
            b.Property(c => c.Volume).HasPrecision(5, 2);
        });
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     A save asks a bare column what the provider would refuse — or, SQLite, keep — before it writes: a text past its
///     length, a decimal whose whole part overflows its precision, a null in a NOT NULL text; each under its field, the
///     same on every provider, and nothing written.
/// </summary>
public abstract class ColumnFacetParityTests(ProviderLeg leg) : ParityTests<FacetCaskDbContext>(leg)
{
    private protected override FacetCaskDbContext Open() => Leg.Open<FacetCaskDbContext>(o => new FacetCaskDbContext(o));

    [Fact]
    public async Task A_text_past_its_columns_length_is_refused_under_its_field_and_nothing_is_written()
    {
        RequireServer();

        var refused = await OnTheSurface(() =>
            Assert.ThrowsAnyAsync<UnprocessableContent>(() => FacetCask.Of("Seven c", "North", 1m).Save(cancellationToken: Ct)));

        await using var db = Open();
        Assert.Equal([Rules.TooLong(6)], refused.Errors["Label"]);
        Assert.Equal(0, await db.Set<FacetCask>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_decimal_whose_whole_part_overflows_is_refused_and_one_within_is_stored()
    {
        RequireServer();

        var (refused, kept) = await OnTheSurface(async () =>
        {
            var over = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => FacetCask.Of("A", "North", 1234.5m).Save(cancellationToken: Ct));
            var within = FacetCask.Of("B", "North", 999.99m);
            await within.Save(cancellationToken: Ct);
            return (over, within.Id);
        });

        await using var db = Open();
        Assert.Equal(["Volume"], refused.Errors.Keys);
        Assert.Equal(999.99m, await db.Set<FacetCask>().Where(c => c.Id == kept).Select(c => c.Volume).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_null_in_a_not_null_text_column_is_refused_as_required()
    {
        RequireServer();

        var refused = await OnTheSurface(() =>
            Assert.ThrowsAnyAsync<UnprocessableContent>(() => FacetCask.Of("A", null!, 1m).Save(cancellationToken: Ct)));

        await using var db = Open();
        Assert.Equal([Rules.Required], refused.Errors["Cellar"]);
        Assert.Equal(0, await db.Set<FacetCask>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_stored_rows_text_changed_within_its_length_is_saved()
    {
        RequireServer();

        var label = await OnTheSurface(async () =>
        {
            var cask = FacetCask.Of("Short", "North", 1m);
            await cask.Save(cancellationToken: Ct);
            var stored = (await FacetCask.Find(cask.Id, Ct))!;
            stored.Relabel("Tiny");
            await stored.Save(cancellationToken: Ct);
            return (await FacetCask.Find(cask.Id, Ct))!.Label;
        });

        Assert.Equal("Tiny", label);
    }
}

// Db.Configure is process-wide, so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteColumnFacetParityTests() : ColumnFacetParityTests(ProviderLeg.Sqlite("column-facets"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerColumnFacetParityTests() : ColumnFacetParityTests(ProviderLeg.SqlServer("rask_e2e_column_facets"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresColumnFacetParityTests() : ColumnFacetParityTests(ProviderLeg.Postgres(FacetCaskDbContext.Schema));
