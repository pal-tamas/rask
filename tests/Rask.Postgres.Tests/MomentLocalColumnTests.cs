using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Configuration;
using Rask.Data;
using Shop.Deliveries;

namespace Rask.Postgres.Tests;

/// <summary>A delivery and when its data logger recorded it, a time that arrives as UTC.</summary>
public sealed class RecordedDelivery : IEntity
{
    public int Id { get; set; }

    public DeliveredAt At { get; set; } = null!;

    public DeliveredAt? RecordedAt { get; set; }
}

/// <summary>The deliveries of an app that keeps moments as the wall clock (<see cref="StoredTimes.Local" />).</summary>
public sealed class LocalDeliveryContext(DbContextOptions<LocalDeliveryContext> options) : RaskDbContext(options)
{
    public DbSet<RecordedDelivery> Deliveries => Set<RecordedDelivery>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var delivery = modelBuilder.Entity<RecordedDelivery>();
        ValueObjectColumn.Map<DeliveredAt, DateTime>(delivery.Property(d => d.At), v => v.Utc.UtcDateTime);
        ValueObjectColumn.Map<DeliveredAt, DateTime>(delivery.Property(d => d.RecordedAt), v => v.Utc.UtcDateTime);
        delivery.Property(d => d.RecordedAt).StoredInUtc();
        ConventionRegistry.DeclareClockDefault(typeof(RecordedDelivery), nameof(RecordedDelivery.At), utcDateTime: true);
    }
}

/// <summary>
///     On PostgreSQL an app that keeps moments as the wall clock has them in a <c>timestamp without time zone</c> holding
///     Budapest's clock — <c>timestamptz</c> would refuse it — its day the column's own date and its default the
///     database's clock on that wall; a column whose times arrive as UTC stays a <c>timestamptz</c>.
/// </summary>
public sealed class MomentLocalColumnTests
{
    private static readonly IServiceProvider Services = new ConfigurationServices(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Host=unused;Database=unused" }).Build());

    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Fact]
    public void A_moment_kept_as_the_wall_clock_is_a_timestamp_without_time_zone_and_one_arriving_as_UTC_a_timestamptz()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local();
        var delivery = context.Model.FindEntityType(typeof(RecordedDelivery))!;

        var at = delivery.FindProperty(nameof(RecordedDelivery.At))!;
        var recorded = delivery.FindProperty(nameof(RecordedDelivery.RecordedAt))!;

        Assert.Equal("timestamp without time zone", at.GetColumnType());
        Assert.Equal("timestamp with time zone", recorded.GetRelationalTypeMapping().StoreType);
        Assert.Equal("(now() AT TIME ZONE 'Europe/Budapest')", at.GetDefaultValueSql());
    }

    [Fact]
    public void A_moment_s_day_is_the_column_s_own_date()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local();

        var sql = context.Deliveries.Where(d => d.At.Day == new DateOnly(2026, 10, 25)).ToQueryString();

        Assert.Contains("r.at::date", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("timezone(", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_instant_read_in_a_query_compares_the_column_itself()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local();
        var since = new DateTimeOffset(2026, 10, 24, 23, 0, 0, TimeSpan.Zero);

        var sql = context.Deliveries.Where(d => d.At.Utc > since).OrderBy(d => d.At.Utc).ToQueryString();

        Assert.Contains("2026-10-25T01:00:00", sql, StringComparison.Ordinal);
        Assert.Contains("WHERE r.at > @since", sql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY r.at", sql, StringComparison.Ordinal);
    }

    // EF Core keeps one model per context type, built as it is first asked for: built here, while the app keeps the wall clock.
    private static LocalDeliveryContext Local()
    {
        using var local = AmbientClock.UseStoredTimes(StoredTimes.Local);
        var context = new LocalDeliveryContext(new DbContextOptionsBuilder<LocalDeliveryContext>().UseRaskPostgres(Services).Options);
        _ = context.Model;
        _ = context.GetService<IDesignTimeModel>().Model;
        return context;
    }

    // Just the configuration: that is all UseRaskPostgres asks the provider for.
    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }
}
