using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.ReadFaces;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     The app's own context, for a read face to mirror, holding the two aggregates these tests are about: the others of
///     this assembly are each another test's, and one of them a bare DateTime PostgreSQL refuses by design.
/// </summary>
public sealed class ReadFaceAppContext(DbContextOptions<ReadFaceAppContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        foreach (var other in modelBuilder.Model.GetEntityTypes()
                     .Where(static e => !e.IsOwned() && e.ClrType != typeof(Houseboat) && e.ClrType != typeof(HouseboatTrip))
                     .Select(static e => e.ClrType)
                     .ToList())
        {
            modelBuilder.Ignore(other);
        }
    }
}

/// <summary>
///     A read face that keeps its value objects as themselves, on the two server databases and SQLite: it reads exactly
///     the columns the write model maps — no migration — and a query over a value object is SQL each one writes.
/// </summary>
/// <remarks>
///     Proved without a server: a model and a query's SQL need a provider but no connection. Each provider is a class of
///     its own, so scripts/run-providers-local.sh runs it in that provider's process, and its contexts are laid out as the
///     conformance suites lay theirs (<see cref="ProviderLeg.Shaped{TContext}" />): no options shape of its own.
/// </remarks>
public abstract class ReadFaceValueObjectModelTests
{
    [Fact]
    public void The_read_face_reads_the_columns_the_write_model_maps_and_no_other()
    {
        using var bound = Db.Use(Write);
        using var write = Write();
        using var read = Read();

        var differences = ReadFaceColumns.Differences(write, read);
        var flatbed = ReadFaceColumns.Of(read, typeof(HouseboatRead));

        Assert.Empty(differences);
        Assert.Contains("plate", flatbed);
        Assert.Contains("price_amount", flatbed);
        Assert.Contains("deposit_currency", flatbed);
        Assert.Contains("settings", flatbed);
    }

    [Fact]
    public void A_query_over_value_objects_on_the_read_face_is_sql()
    {
        using var bound = Db.Use(Write);
        using var read = Read();
        var plate = HouseboatPlate.Create("ABC-123");
        var day = new DateOnly(2026, 3, 1);
        var flatbeds = read.Set<HouseboatRead>();

        var sql = new[]
        {
            flatbeds.Where(t => t.Plate == plate).ToQueryString(),
            flatbeds.OrderByDescending(t => t.Packed).ThenBy(t => t.Yard).ToQueryString(),
            flatbeds.Where(t => t.Packed!.Day == day).ToQueryString(),
            flatbeds.Where(t => t.Price.Amount > 10m && t.Price.Currency == "EUR").ToQueryString(),
            flatbeds.Where(t => t.Plate.Value.StartsWith("AB") || t.Plate.Value.Contains("12")).ToQueryString(),
            flatbeds.Where(t => t.Axles.Value > 2).Select(t => new { t.Plate, t.Price, t.Inspected }).ToQueryString(),
            read.Set<HouseboatTripRead>().Where(t => t.Houseboat.Plate == plate).ToQueryString(),
        };

        Assert.All(sql, s => Assert.Contains("SELECT", s, StringComparison.Ordinal));
    }

    /// <summary>The provider, on a connection string nothing connects to.</summary>
    private protected abstract DbContextOptionsBuilder<TContext> Provider<TContext>(DbContextOptionsBuilder<TContext> options)
        where TContext : DbContext;

    private ReadFaceAppContext Write() => ProviderLeg.Shaped<ReadFaceAppContext>(Provider, static o => new(o));

    private RaskReadDbContext Read() => ProviderLeg.Shaped<RaskReadDbContext>(Provider, static o => new(o));
}

public sealed class SqlServerReadFaceValueObjectModelTests : ReadFaceValueObjectModelTests
{
    private protected override DbContextOptionsBuilder<TContext> Provider<TContext>(DbContextOptionsBuilder<TContext> options) =>
        options.UseRaskSqlServerAt("Server=(local);Database=rask_model_only;Trusted_Connection=True");
}

public sealed class PostgresReadFaceValueObjectModelTests : ReadFaceValueObjectModelTests
{
    private protected override DbContextOptionsBuilder<TContext> Provider<TContext>(DbContextOptionsBuilder<TContext> options) =>
        options.UseRaskPostgresAt("Host=localhost;Database=rask_model_only");
}

public sealed class SqliteReadFaceValueObjectModelTests : ReadFaceValueObjectModelTests
{
    private protected override DbContextOptionsBuilder<TContext> Provider<TContext>(DbContextOptionsBuilder<TContext> options) =>
        options.UseRaskSqliteAt("Data Source=:memory:");
}
