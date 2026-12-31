using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Providers.E2E.Tests;

/// <summary>A pour into a yard, as a list page shows one: when, into which group of yards (if any), and how much.</summary>
public sealed class Pour
{
    public int Id { get; set; }

    public string Code { get; set; } = "";

    public int? Group { get; set; }

    public decimal Litres { get; set; }

    public ReadingAt? At { get; set; }
}

/// <summary>The pours, their moment mapped as a Rask context maps one: kept as the UTC instant.</summary>
public sealed class PourDbContext(DbContextOptions<PourDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_pours";

    public DbSet<Pour> Pours => Set<Pour>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        var pour = modelBuilder.Entity<Pour>();
        pour.Property(p => p.Litres).HasPrecision(9, 2);
        ValueObjectColumn.Map<ReadingAt, DateTime>(pour.Property(p => p.At), v => v.Utc.UtcDateTime);
    }
}

/// <summary>
///     A list page's filters, order and totals as every database runs them: the days a reader gave, whole on Budapest's wall clock on
///     both nights the clocks change in 2031, a list of values as an <c>IN</c> over a nullable column, pages of rows that tie, and the
///     count and sum under the table in one read over sorted rows.
/// </summary>
public abstract class ListFilterParityTests(ProviderLeg leg) : ParityTests<PourDbContext>(leg)
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Theory]
    [InlineData(2031, 10, 26)] // the clocks go back: a day of twenty-five hours
    [InlineData(2031, 3, 30)] // and forward: one of twenty-three
    public async Task A_day_given_as_the_last_is_in_whole_on_the_apps_clock(int year, int month, int day)
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        DateOnly? to = new(year, month, day);
        DateOnly? noDay = null;
        var midnight = TimeZoneInfo.ConvertTimeToUtc(to.Value.ToDateTime(TimeOnly.MinValue), Budapest);
        var next = TimeZoneInfo.ConvertTimeToUtc(to.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), Budapest);
        await Seed(Poured("eve", midnight.AddMinutes(-1)), Poured("first", midnight), Poured("last", next.AddMinutes(-1)), Poured("after", next));
        await using var db = Open();

        var that = await db.Pours.Where(to, (p, from) => p.At!.Day >= from).Where(to, (p, until) => p.At!.Day <= until)
            .OrderBy(p => p.Id).Select(p => p.Code).ToListAsync(Ct);
        var every = await db.Pours.Where(noDay, (p, from) => p.At!.Day >= from).CountAsync(Ct);

        Assert.Equal(["first", "last"], that);
        Assert.Equal(4, every);
    }

    [Fact]
    public async Task Any_of_the_chosen_groups_is_an_in_list_and_no_groups_narrow_nothing()
    {
        RequireServer();
        await SeedGroups();
        await using var db = Open();

        var chosen = await db.Pours.Where(Chosen, (p, groups) => groups.Contains(p.Group!.Value)).OrderBy(p => p.Id).Select(p => p.Code).ToListAsync(Ct);
        var none = await db.Pours.Where(NoGroups, (p, groups) => groups.Contains(p.Group!.Value)).CountAsync(Ct);
        var sql = db.Pours.Where(Chosen, (p, groups) => groups.Contains(p.Group!.Value)).ToQueryString();

        Assert.Equal(["a", "c"], chosen);
        Assert.Equal(4, none);
        Assert.Contains(db.Database.IsNpgsql() ? "= ANY" : " IN (", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pages_of_rows_that_all_tie_hold_each_row_once_in_the_order_of_the_key()
    {
        RequireServer();
        await Seed([.. Enumerable.Range(1, 60).Select(i => new Pour { Code = "tied-" + i, Litres = 5m })]);
        await using var db = Open();
        var sorted = db.Pours.OrderByDescending(p => p.Litres);

        var ids = new List<int>();
        for (var page = 1; page <= 9; page++)
        {
            ids.AddRange((await sorted.Paginate(page, 7, Ct)).Rows.Select(p => p.Id));
        }

        Assert.Equal(ids.Order(), ids);
        Assert.Equal(60, ids.Distinct().Count());
    }

    [Fact]
    public async Task The_count_and_the_sum_of_sorted_rows_are_one_read()
    {
        RequireServer();
        await SeedGroups();
        await using var db = Open();
        var sorted = db.Pours.OrderByDescending(p => p.Litres).Where(p => p.Group != null);
        var sum = new Func<IEnumerable<Pour>, Func<Pour, decimal?>, decimal?>(Enumerable.Sum).Method;

        var totals = await ListQueries.Totals<Pour, decimal>(sorted, p => p.Litres, sum).FirstOrDefaultAsync(Ct);
        var nothing = await ListQueries.Totals<Pour, decimal>(sorted.Where(p => p.Litres > 1000), p => p.Litres, sum).FirstOrDefaultAsync(Ct);

        Assert.Equal((3, (decimal?)60.5m), (totals.Key, totals.Value));
        Assert.Equal((0, (decimal?)null), (nothing.Key, nothing.Value));
    }

    // What an address with no groups in it reads: a list of none, typed as the page's own property is.
    private static readonly List<int> NoGroups = [];

    private static readonly List<int> Chosen = [1, 3];

    private protected override PourDbContext Open() => Leg.Open<PourDbContext>(static o => new PourDbContext(o));

    private async Task SeedGroups() =>
        await Seed(
            Poured("a", Utc(2026, 1, 1, 12, 0), group: 1, litres: 10.5m),
            Poured("b", Utc(2026, 1, 2, 12, 0), group: 2, litres: 20m),
            Poured("c", Utc(2026, 1, 3, 12, 0), group: 3, litres: 30m),
            Poured("none", Utc(2026, 1, 4, 12, 0), group: null, litres: 1m));

    private async Task Seed(params Pour[] pours)
    {
        await using var db = Open();
        db.Pours.AddRange(pours);
        await db.SaveChangesAsync(Ct);
    }

    private static Pour Poured(string code, DateTime utc, int? group = null, decimal litres = 1m) =>
        new() { Code = code, At = ReadingAt.Create(utc), Group = group, Litres = litres };

    private static DateTime Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteListFilterParityTests() : ListFilterParityTests(ProviderLeg.Sqlite("list-filter"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerListFilterParityTests() : ListFilterParityTests(ProviderLeg.SqlServer("rask_e2e_list_filter"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresListFilterParityTests() : ListFilterParityTests(ProviderLeg.Postgres(PourDbContext.Schema));
