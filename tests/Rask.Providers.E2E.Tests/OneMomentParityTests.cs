using Microsoft.EntityFrameworkCore;
using Rask.Data;
using Rask.Data.Tests.Shapes;

namespace Rask.Providers.E2E.Tests;

/// <summary>The retired <c>Timestamp</c>, declared as it was — Rask's own moment, derived from <see cref="Moment" /> with no rules.</summary>
public static partial class Retired
{
    /// <summary>Rask's own moment before <see cref="Moment" /> was held as it is.</summary>
    public sealed partial record Timestamp(DateTime Value) : Moment(Value);
}

/// <summary>A signing: a <see cref="Moment" /> and a <see cref="Day" />, each held as it is.</summary>
public sealed class Signing
{
    public int Id { get; set; }

    public string Code { get; set; } = "";

    public Moment SignedAt { get; set; } = Moment.Now;

    public Moment? ClosedAt { get; set; }

    public Day DueOn { get; set; } = new(new DateOnly(2026, 1, 1));
}

/// <summary>The same signing as it was held before: its moments a <see cref="Retired.Timestamp" />.</summary>
public sealed class TimestampSigning
{
    public int Id { get; set; }

    public string Code { get; set; } = "";

    public Retired.Timestamp SignedAt { get; set; } = Retired.Timestamp.Create(DateTime.UnixEpoch);

    public Retired.Timestamp? ClosedAt { get; set; }

    public Day DueOn { get; set; } = new(new DateOnly(2026, 1, 1));
}

/// <summary>Signings held as <see cref="Moment" />, mapped as Rask maps its own tables' times.</summary>
public sealed class OneMomentDbContext(DbContextOptions<OneMomentDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_one_moment";

    public const string Table = "Signings";

    public DbSet<Signing> Signings => Set<Signing>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Signing>(e =>
        {
            e.ToTable(Table);
            ValueObjectColumn.MapMoment(e.Property(s => s.SignedAt));
            ValueObjectColumn.MapMoment(e.Property(s => s.ClosedAt));
            ValueObjectColumn.Map<Day, DateOnly>(e.Property(s => s.DueOn), d => d.Value);
        });
    }
}

/// <summary>The same table, its moments mapped as the retired <c>MapTimestamp</c> mapped a <c>Timestamp</c>.</summary>
public sealed class TimestampSigningDbContext(DbContextOptions<TimestampSigningDbContext> options) : DbContext(options)
{
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : OneMomentDbContext.Schema);
        modelBuilder.Entity<TimestampSigning>(e =>
        {
            e.ToTable(OneMomentDbContext.Table);
            AsTimestamp(e.Property(s => s.SignedAt));
            AsTimestamp(e.Property(s => s.ClosedAt));
            ValueObjectColumn.Map<Day, DateOnly>(e.Property(s => s.DueOn), d => d.Value);
        });
    }

    // What MapTimestamp did: the UTC instant (`t.Utc.UtcDateTime`), built back exactly, stored as the instant.
    private static void AsTimestamp(Microsoft.EntityFrameworkCore.Metadata.Builders.PropertyBuilder property)
    {
        ValueObjectColumn.Map<Retired.Timestamp, DateTime>(property, t => t.Utc.UtcDateTime);
        property.HasConversion(OneValueConverters.StoringInstant(property.Metadata.GetValueConverter()!), property.Metadata.GetValueComparer());
    }
}

/// <summary>
///     <see cref="Moment" /> held as it is, as <c>Timestamp</c> was: the same column on every provider — SQL Server's
///     <c>datetime2</c>, PostgreSQL's <c>timestamptz</c>, SQLite's text — holding the UTC instant, read back exactly, and the
///     model holding a <c>Timestamp</c> moves to the one holding a <see cref="Moment" /> with an empty migration.
/// </summary>
public abstract class OneMomentParityTests(ProviderLeg leg) : ParityTests<OneMomentDbContext>(leg)
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Fact]
    public async Task A_moment_held_as_it_is_round_trips_as_the_utc_instant_it_holds()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        var first = new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc);  // 02:30 the first time Budapest shows it
        var second = new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc); // and the second
        await using (var db = Open())
        {
            db.Signings.AddRange(
                new Signing { Code = "first", SignedAt = Moment.Create(first), DueOn = new Day(new DateOnly(2026, 10, 25)) },
                new Signing { Code = "second", SignedAt = new Moment(second), ClosedAt = Moment.At(new DateTimeOffset(second).AddDays(1)) });
            await db.SaveChangesAsync(Ct);
        }

        await using var read = Open();
        var signings = await read.Signings.OrderBy(s => s.SignedAt).ToListAsync(Ct);
        var sql = $"SELECT {Quoted(read, "SignedAt")} AS {Quoted(read, "Value")} FROM {Table(read)} ORDER BY {Quoted(read, "Id")}";
#pragma warning disable EF1002 // the names are the test's own constants
        var stored = await read.Database.SqlQueryRaw<DateTime>(sql).ToListAsync(Ct);
#pragma warning restore EF1002

        Assert.Equal(["first", "second"], signings.Select(s => s.Code));
        Assert.Equal(Moment.Create(first), signings[0].SignedAt);
        Assert.Equal(typeof(Moment), signings[0].SignedAt.GetType());
        Assert.Null(signings[0].ClosedAt);
        Assert.Equal(new DateTimeOffset(second).AddDays(1), signings[1].ClosedAt!.Utc);
        Assert.Equal(new Day(new DateOnly(2026, 10, 25)), signings[0].DueOn);
        Assert.Equal(TimeSpan.FromHours(1), signings[1].SignedAt.Utc - signings[0].SignedAt.Utc);
        Assert.Equal([first, second], stored.Select(s => DateTime.SpecifyKind(s, DateTimeKind.Utc)));
    }

    [Fact]
    public async Task A_moment_held_as_it_is_is_compared_and_filtered_in_the_query()
    {
        RequireServer();
        await using (var db = Open())
        {
            db.Signings.AddRange(
                new Signing { Code = "early", SignedAt = Moment.Create(new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc)) },
                new Signing { Code = "late", SignedAt = Moment.Create(new DateTime(2026, 6, 1, 8, 0, 0, DateTimeKind.Utc)) });
            await db.SaveChangesAsync(Ct);
        }

        await using var read = Open();
        var since = Moment.Create(new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc));
        var after = await read.Signings.Where(s => s.SignedAt >= since).Select(s => s.Code).ToListAsync(Ct);
        var open = await read.Signings.CountAsync(s => s.ClosedAt == null, Ct);

        Assert.Equal(["late"], after);
        Assert.Equal(2, open);
    }

    [Fact]
    public async Task The_column_of_a_moment_is_the_one_a_timestamp_had()
    {
        RequireServer();
        await using var db = Open();
        await using var legacy = Leg.Open<TimestampSigningDbContext>(static o => new TimestampSigningDbContext(o));

        var moment = ValueObjectMappingDiff.Columns(db, OneMomentDbContext.Table);
        var timestamp = ValueObjectMappingDiff.Columns(legacy, OneMomentDbContext.Table);

        Assert.Equal(timestamp, moment);
        Assert.Contains(moment, c => c.StartsWith("SignedAt " + ExpectedStoreType(db) + " NOT NULL", StringComparison.Ordinal));
        Assert.Contains(moment, c => c.StartsWith("ClosedAt " + ExpectedStoreType(db) + " NULL", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_row_a_timestamp_wrote_is_read_back_as_a_moment()
    {
        RequireServer();
        var at = new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc);
        await using (var legacy = Leg.Open<TimestampSigningDbContext>(static o => new TimestampSigningDbContext(o)))
        {
            legacy.Set<TimestampSigning>().Add(new TimestampSigning { Code = "old", SignedAt = Retired.Timestamp.Create(at) });
            await legacy.SaveChangesAsync(Ct);
        }

        await using var db = Open();
        var read = await db.Signings.SingleAsync(s => s.Code == "old", Ct);

        Assert.Equal(new Moment(at), read.SignedAt);
    }

    private protected override OneMomentDbContext Open() => Leg.Open<OneMomentDbContext>(static o => new OneMomentDbContext(o));

    private static string ExpectedStoreType(DbContext db) =>
        db.Database.IsSqlServer() ? "datetime2" : db.Database.IsNpgsql() ? "timestamp with time zone" : "TEXT";

    private static string Quoted(DbContext db, string name) => db.Database.IsSqlServer() ? $"[{name}]" : $"\"{name}\"";

    private static string Table(DbContext db) =>
        db.Database.IsSqlite()
            ? $"\"{OneMomentDbContext.Table}\""
            : $"{Quoted(db, OneMomentDbContext.Schema)}.{Quoted(db, OneMomentDbContext.Table)}";
}

public sealed class SqliteOneMomentParityTests() : OneMomentParityTests(ProviderLeg.Sqlite("one-moment"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerOneMomentParityTests() : OneMomentParityTests(ProviderLeg.SqlServer("rask_e2e_one_moment"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresOneMomentParityTests() : OneMomentParityTests(ProviderLeg.Postgres(OneMomentDbContext.Schema));

/// <summary>
///     The migration from a model holding a <c>Timestamp</c> to the one holding a <see cref="Moment" /> is empty, both ways, on
///     every provider — proved without a server: a model needs a provider but no connection.
/// </summary>
public sealed class OneMomentMigrationDiffTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";
    private const string Sqlite = "Data Source=:memory:";

    [Fact]
    public void On_sqlite_a_timestamp_model_moves_to_a_moment_model_with_no_migration()
    {
        using var timestamp = ProviderLeg.Shaped<TimestampSigningDbContext>(o => o.UseSqlite(Sqlite), o => new TimestampSigningDbContext(o));
        using var moment = ProviderLeg.Shaped<OneMomentDbContext>(o => o.UseSqlite(Sqlite), o => new OneMomentDbContext(o));

        AssertNoMigration(timestamp, moment);
    }

    [Fact]
    public void On_sql_server_a_timestamp_model_moves_to_a_moment_model_with_no_migration()
    {
        using var timestamp = ProviderLeg.Shaped<TimestampSigningDbContext>(o => o.UseSqlServer(OfflineSqlServer), o => new TimestampSigningDbContext(o));
        using var moment = ProviderLeg.Shaped<OneMomentDbContext>(o => o.UseSqlServer(OfflineSqlServer), o => new OneMomentDbContext(o));

        AssertNoMigration(timestamp, moment);
    }

    [Fact]
    public void On_postgresql_a_timestamp_model_moves_to_a_moment_model_with_no_migration()
    {
        using var timestamp = ProviderLeg.Shaped<TimestampSigningDbContext>(o => o.UseNpgsql(OfflinePostgres), o => new TimestampSigningDbContext(o));
        using var moment = ProviderLeg.Shaped<OneMomentDbContext>(o => o.UseNpgsql(OfflinePostgres), o => new OneMomentDbContext(o));

        AssertNoMigration(timestamp, moment);
    }

    private static void AssertNoMigration(DbContext timestamp, DbContext moment)
    {
        var (forward, back) = ValueObjectMappingDiff.Between(timestamp, moment);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(
            ValueObjectMappingDiff.Columns(timestamp, OneMomentDbContext.Table),
            ValueObjectMappingDiff.Columns(moment, OneMomentDbContext.Table));
    }
}
