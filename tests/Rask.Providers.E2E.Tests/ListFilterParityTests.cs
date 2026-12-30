using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Providers.E2E.Tests;

/// <summary>A pour into a tank, as a list page shows one: when, into which group of tanks (if any), and how much.</summary>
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
///     A list page's filters, order and totals as every database runs them: <c>FilterBetween</c> on Budapest's wall clock across
///     both clock changes of 2031 (summer time begins on 30 March at 02:00 and ends on 26 October at 03:00), <c>FilterIn</c> as
///     an <c>IN</c> over a nullable column, <c>SortBy</c> with its default and its tie by the key, the count and sum under
///     the table in one read over sorted rows, and the values a filter offers.
/// </summary>
public abstract class ListFilterParityTests(ProviderLeg leg) : ParityTests<PourDbContext>(leg)
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private static readonly DateOnly SpringSunday = new(2031, 3, 30), AutumnSunday = new(2031, 10, 26);

    [Fact]
    public async Task A_window_from_two_to_two_fifty_nine_on_the_night_the_clocks_go_back_holds_both_passes_of_the_hour()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed(
            Poured("before", Utc(2031, 10, 25, 23, 59)), // 01:59 summer time
            Poured("first-0230", Utc(2031, 10, 26, 0, 30)),
            Poured("second-0230", Utc(2031, 10, 26, 1, 30)),
            Poured("three", Utc(2031, 10, 26, 2, 0))); // 03:00 winter time, past the window
        await using var db = Open();

        var inside = await db.Pours.FilterBetween(p => p.At, AutumnSunday, new TimeOnly(2, 0), AutumnSunday, new TimeOnly(2, 59))
            .OrderBy(p => p.Id).Select(p => p.Code).ToListAsync(Ct);
        var wholeDay = await db.Pours.FilterBetween(p => p.At, AutumnSunday, AutumnSunday).CountAsync(Ct);

        Assert.Equal(["first-0230", "second-0230"], inside);
        Assert.Equal(4, wholeDay);
    }

    [Fact]
    public async Task A_window_on_the_night_the_clocks_go_forward_holds_what_the_clock_showed_and_none_inside_the_gap()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed(
            Poured("one-fifty-nine", Utc(2031, 3, 30, 0, 59)), // 01:59 winter time
            Poured("three", Utc(2031, 3, 30, 1, 0)), // 03:00 summer time, the clock just past the jump
            Poured("three-twenty-nine", Utc(2031, 3, 30, 1, 29)),
            Poured("three-thirty", Utc(2031, 3, 30, 1, 30)));
        await using var db = Open();

        var across = await db.Pours.FilterBetween(p => p.At, SpringSunday, new TimeOnly(2, 0), SpringSunday, new TimeOnly(3, 29))
            .OrderBy(p => p.Id).Select(p => p.Code).ToListAsync(Ct);
        var inTheGap = await db.Pours.FilterBetween(p => p.At, SpringSunday, new TimeOnly(2, 15), SpringSunday, new TimeOnly(2, 45)).CountAsync(Ct);

        Assert.Equal(["three", "three-twenty-nine"], across);
        Assert.Equal(0, inTheGap);
    }

    [Fact]
    public async Task Any_of_the_chosen_groups_is_an_in_list_and_no_groups_narrow_nothing()
    {
        RequireServer();
        await SeedGroups();
        await using var db = Open();

        var chosen = await db.Pours.FilterIn(p => p.Group, [1, 3]).OrderBy(p => p.Id).Select(p => p.Code).ToListAsync(Ct);
        var none = await db.Pours.FilterIn(p => p.Group, NoGroups).CountAsync(Ct);
        var sql = db.Pours.FilterIn(p => p.Group, [1, 3]).ToQueryString();

        Assert.Equal(["a", "c"], chosen);
        Assert.Equal(4, none);
        Assert.Contains(db.Database.IsNpgsql() ? "= ANY" : " IN (", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sort_orders_as_it_says_and_ties_by_the_key()
    {
        RequireServer();
        await SeedGroups();
        await using var db = Open();

        var byLitres = await db.Pours.SortBy(PourSort.Litres, SortDirection.Descending, Columns).Select(p => p.Code).ToListAsync(Ct);
        var byCode = await db.Pours.SortBy(PourSort.Code, SortDirection.Descending, Columns).Select(p => p.Code).ToListAsync(Ct);

        Assert.Equal(["c", "b", "a", "none"], byLitres);
        Assert.Equal(["none", "c", "b", "a"], byCode);
    }

    [Fact]
    public async Task Pages_of_rows_that_all_tie_hold_each_row_once_in_the_order_of_the_key()
    {
        RequireServer();
        await Seed([.. Enumerable.Range(1, 60).Select(i => new Pour { Code = "tied-" + i, Litres = 5m })]);
        await using var db = Open();
        var sorted = db.Pours.SortBy(PourSort.Litres, SortDirection.Descending, Columns);

        var ids = new List<int>();
        for (var skip = 0; skip < 60; skip += 7)
        {
            ids.AddRange(await sorted.Skip(skip).Take(7).Select(p => p.Id).ToListAsync(Ct));
        }

        Assert.Equal(ids.Order(), ids);
        Assert.Equal(60, ids.Distinct().Count());
        Assert.Matches(@"DESC, \S*\bId\b", sorted.ToQueryString());
    }

    [Fact]
    public async Task The_count_and_the_sum_of_sorted_rows_are_one_read()
    {
        RequireServer();
        await SeedGroups();
        await using var db = Open();
        var sorted = db.Pours.SortBy(PourSort.Litres, SortDirection.Descending, Columns).Where(p => p.Group != null);
        var sum = new Func<IEnumerable<Pour>, Func<Pour, decimal?>, decimal?>(Enumerable.Sum).Method;

        var totals = await ListQueries.Totals<Pour, decimal>(sorted, p => p.Litres, sum).FirstOrDefaultAsync(Ct);
        var nothing = await ListQueries.Totals<Pour, decimal>(sorted.Where(p => p.Litres > 1000), p => p.Litres, sum).FirstOrDefaultAsync(Ct);

        Assert.Equal((3, (decimal?)60.5m), (totals.Key, totals.Value));
        Assert.Equal((0, (decimal?)null), (nothing.Key, nothing.Value));
    }

    [Fact]
    public async Task The_groups_occurring_are_each_there_once_and_none_is_left_out()
    {
        RequireServer();
        await SeedGroups();
        await using var db = Open();

        var groups = await ListQueries.Distinct(db.Pours, p => p.Group).ToListAsync(Ct);

        Assert.Equal([1, 2, 3], groups.Order());
    }

    // What an address with no groups in it reads: a list of none, typed as the page's own property is.
    private static readonly List<int> NoGroups = [];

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

    private static readonly (PourSort, System.Linq.Expressions.Expression<Func<Pour, object?>>)[] Columns =
        [(PourSort.Code, p => p.Code), (PourSort.Litres, p => p.Litres)];

    private enum PourSort
    {
        Code,
        Litres,
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteListFilterParityTests() : ListFilterParityTests(ProviderLeg.Sqlite("list-filter"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerListFilterParityTests() : ListFilterParityTests(ProviderLeg.SqlServer("rask_e2e_list_filter"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresListFilterParityTests() : ListFilterParityTests(ProviderLeg.Postgres(PourDbContext.Schema));
