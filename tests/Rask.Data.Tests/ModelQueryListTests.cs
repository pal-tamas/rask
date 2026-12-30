using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
/// What every list page writes, on a model query: a page of the rows and the total, the order its address names, the
/// filters it was given, a lookup of two columns, and the totals under the table — all in the database.
/// </summary>
public sealed class ModelQueryListTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    // ---- Paginate ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_page_holds_its_rows_the_total_its_number_and_its_size()
    {
        await using var database = await StartWithRigsAsync();

        var page = await Rig.OrderBy(r => r.Driver).Paginate(2, 2, Token);

        Assert.Equal(["Cid", "Dan"], page.Rows.Select(r => r.Driver.Value));
        Assert.Equal((5, 2, 2), (page.Total, page.Number, page.Size));
    }

    [Fact]
    public async Task Rows_that_tie_on_the_order_are_each_on_one_page_in_the_order_of_their_key()
    {
        await using var database = await StartWithRigsAsync();
        var query = Rig.OrderBy(r => r.Axles);

        var pages = new[] { await query.Paginate(1, 2, Token), await query.Paginate(2, 2, Token), await query.Paginate(3, 2, Token) };

        var ids = pages.SelectMany(p => p.Rows.Select(r => r.Id)).ToList();
        Assert.Equal(5, ids.Distinct().Count());
        Assert.Equal(ids.Order(), ids);
    }

    [Fact]
    public async Task A_page_is_read_in_its_order_then_by_the_key_unless_the_order_ends_with_it()
    {
        await using var database = await StartDatabaseAsync();

        var byAxles = await Sql(Rig.OrderBy(r => r.Axles).Window(0, 2));
        var byKey = await Sql(Rig.OrderByDescending(r => r.Id).Window(0, 2));
        var unordered = await Sql(Rig.Where(r => r.Tank.Value > 1).Window(2, 2));

        Assert.Matches(@"ORDER BY ""r""\.""axles"", ""r""\.""id""\s", byAxles);
        Assert.Matches(@"ORDER BY ""r""\.""id"" DESC\s", byKey);
        Assert.Matches(@"WHERE .*\s+ORDER BY ""r""\.""id""\s+LIMIT", unordered);
    }

    [Fact]
    public async Task A_page_below_the_first_is_the_first_and_one_past_the_end_is_the_last()
    {
        await using var database = await StartWithRigsAsync();

        var below = await Rig.OrderBy(r => r.Driver).Paginate(0, 2, Token);
        var past = await Rig.OrderBy(r => r.Driver).Paginate(9, 2, Token);
        var last = await Rig.OrderBy(r => r.Driver).Paginate(3, 2, Token);

        Assert.Equal(1, below.Number);
        Assert.Equal(["Ada", "Bea"], below.Rows.Select(r => r.Driver.Value));
        Assert.Equal((3, 5), (past.Number, past.Total));
        Assert.Equal(["Eve"], past.Rows.Select(r => r.Driver.Value));
        Assert.Equal(5, last.Total);
        Assert.Equal(["Eve"], last.Rows.Select(r => r.Driver.Value));
    }

    [Fact]
    public async Task A_page_of_a_projection_holds_the_projected_rows_and_the_total()
    {
        await using var database = await StartWithRigsAsync();

        var page = await Rig.Where(r => r.Tank.Value >= 20).OrderByDescending(r => r.Tank).Select(r => r.Driver.Value).Paginate(1, 2, Token);

        Assert.Equal(["Eve", "Cid"], page.Rows);
        Assert.Equal(4, page.Total);
    }

    [Fact]
    public async Task A_page_of_no_rows_or_of_a_locked_read_is_refused()
    {
        await using var database = await StartWithRigsAsync();

        var none = await Record.ExceptionAsync(() => Rig.All.Paginate(1, 0, Token));
        var locked = await Record.ExceptionAsync(() => Rig.All.ForUpdate().Paginate(1, 2, Token));
        var lockedTotal = await Record.ExceptionAsync(() => Rig.All.ForUpdate().Sum(r => r.Id, Token));

        Assert.IsType<ArgumentOutOfRangeException>(none);
        Assert.Contains("ForUpdate().Paginate()", Assert.IsType<InvalidOperationException>(locked).Message, StringComparison.Ordinal);
        Assert.Contains("ForUpdate().Sum()", Assert.IsType<InvalidOperationException>(lockedTotal).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_past_the_end_of_no_rows_is_the_first_and_empty()
    {
        await using var database = await StartWithRigsAsync();

        var page = await Rig.Where(r => r.Tank.Value > 1000).OrderBy(r => r.Driver).Paginate(4, 2, Token);

        Assert.Equal((1, 0), (page.Number, page.Total));
        Assert.Empty(page.Rows);
    }

    // ---- FilterBetween ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task FilterBetween_two_days_holds_the_moments_of_both_days_and_those_between()
    {
        await using var database = await StartWithRigsAsync();

        var between = await Rig.FilterBetween(r => r.Fueled, new DateOnly(2024, 1, 2), new DateOnly(2024, 1, 4)).OrderBy(r => r.Id).Select(r => r.Driver.Value);
        var since = await Rig.FilterBetween(r => r.Fueled, new DateOnly(2024, 1, 4), null).OrderBy(r => r.Id).Select(r => r.Driver.Value);
        var until = await Rig.FilterBetween(r => r.Fueled, null, new DateOnly(2024, 1, 1)).OrderBy(r => r.Id).Select(r => r.Driver.Value);
        var open = await Rig.FilterBetween(r => r.Fueled, null, null).Count(Token);

        Assert.Equal(["Bea", "Cid", "Dan"], between);
        Assert.Equal(["Dan", "Eve"], since);
        Assert.Equal(["Ada"], until);
        Assert.Equal(5, open);
    }

    [Fact]
    public async Task FilterBetween_two_days_of_a_day_column_holds_both_days()
    {
        await using var database = await StartWithRigsAsync();

        var inspected = await Rig.FilterBetween(r => r.Inspected, new DateOnly(2024, 2, 1), new DateOnly(2024, 5, 1)).OrderBy(r => r.Id).Select(r => r.Driver.Value);
        var later = await Rig.FilterBetween(r => r.Inspected, new DateOnly(2024, 2, 2), null).Select(r => r.Driver.Value);

        Assert.Equal(["Cid", "Dan"], inspected);
        Assert.Equal(["Cid"], later);
    }

    [Fact]
    public void FilterBetween_refuses_a_column_that_is_neither_a_moment_nor_a_day()
    {
        var day = new DateOnly(2024, 1, 1);

        var refused = Record.Exception(() => Rig.FilterBetween(r => r.Driver, day, day));

        Assert.Contains("FilterBetween reads a moment", Assert.IsType<ArgumentException>(refused).Message, StringComparison.Ordinal);
    }

    // ---- FilterIn --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Any_of_the_chosen_values_narrows_and_no_values_narrow_nothing()
    {
        await using var database = await StartWithRigsAsync();

        var four = await Rig.FilterIn(r => r.Axles.Value, [4L]).OrderBy(r => r.Id).Select(r => r.Driver.Value);
        var plates = await Rig.FilterIn(r => r.Plate, [RigPlate.Create("ABC-123"), RigPlate.Create("ABC-125")]).Count(Token);
        var none = await Rig.FilterIn(r => r.Axles.Value, []).Count(Token);
        var unset = await Rig.FilterIn(r => r.Axles.Value, (IEnumerable<long>?)null).Count(Token);

        Assert.Equal(["Dan", "Eve"], four);
        Assert.Equal((2, 5, 5), (plates, none, unset));
    }

    [Fact]
    public async Task Any_of_the_chosen_values_is_an_in_list_in_the_sql()
    {
        await using var database = await StartDatabaseAsync();

        var sql = await Sql(Rig.FilterIn(r => r.Axles.Value, [3L, 4L]));

        Assert.Matches(@"""r""\.""axles"" IN \(", sql);
    }

    // ---- SortBy -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_sort_orders_by_its_column_the_way_it_says()
    {
        await using var database = await StartWithRigsAsync();

        var down = await Rig.All.SortBy(RigSort.Driver, SortDirection.Descending, Columns).Take(2).Select(r => r.Driver.Value);
        var up = await Rig.All.SortBy(RigSort.Tank, SortDirection.Ascending, Columns).Take(2).Select(r => r.Driver.Value);

        Assert.Equal(["Eve", "Dan"], down);
        Assert.Equal(["Ada", "Bea"], up);
    }

    [Fact]
    public async Task Rows_that_tie_keep_the_order_of_their_key()
    {
        await using var database = await StartWithRigsAsync();

        var down = await Rig.All.SortBy(RigSort.Axles, SortDirection.Descending, Columns).Select(r => r.Id);
        var up = await Rig.All.SortBy(RigSort.Axles, SortDirection.Ascending, Columns).Select(r => r.Id);

        Assert.Equal([4, 5, 1, 2, 3], down);
        Assert.Equal([1, 2, 3, 4, 5], up);
    }

    [Fact]
    public async Task A_queryables_sort_is_total_by_the_key_as_the_model_querys_is()
    {
        await using var database = await StartWithRigsAsync();
        await using var context = database.OpenRead();
        var rows = Rig.All.AsQueryable();

        var byModel = rows.SortBy(RigSort.Axles, SortDirection.Descending, Columns).Where(r => r.Tank.Value > 0);
        var bySet = context.Set<RigRead>().SortBy(RigSort.Axles, SortDirection.Descending, Columns);
        var selected = rows.Select(r => new { r.Id, Axles = r.Axles.Value }).SortBy(RigSort.Axles, SortDirection.Ascending,
            (RigSort.Driver, r => r.Id), (RigSort.Tank, r => r.Id), (RigSort.Axles, r => r.Axles));

        Assert.Equal([4, 5, 1, 2, 3], await byModel.Select(r => r.Id).ToListAsync(Token));
        Assert.Contains(@"DESC, ""r"".""id""", bySet.ToQueryString(), StringComparison.Ordinal);
        Assert.Equal(5, await selected.CountAsync(Token));
        Assert.Equal([2, 3], await rows.SortBy(RigSort.Axles, SortDirection.Ascending, Columns).Skip(1).Take(2).Select(r => r.Id).ToListAsync(Token));
    }

    [Fact]
    public async Task A_sort_given_no_column_says_so()
    {
        await using var database = await StartWithRigsAsync();

        // Handed over as an array, as RASK245 cannot read it at build: the list says it as it is read.
        (RigSort, System.Linq.Expressions.Expression<Func<RigRead, object?>>)[] onlyTheDriver = [(RigSort.Driver, r => r.Driver)];

        var error = await Assert.ThrowsAsync<ArgumentException>(async () =>
            await Rig.All.SortBy(RigSort.Axles, SortDirection.Ascending, onlyTheDriver).Select(r => r.Id));

        Assert.Contains("RigSort.Axles", error.Message, StringComparison.Ordinal);
    }

    private static readonly (RigSort, System.Linq.Expressions.Expression<Func<RigRead, object?>>)[] Columns =
        [(RigSort.Driver, r => r.Driver), (RigSort.Tank, r => r.Tank), (RigSort.Axles, r => r.Axles)];

    private enum RigSort
    {
        Driver,
        Tank,
        Axles,
    }

    // ---- Paginate with a sum ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_summed_page_holds_its_rows_the_count_and_the_sum_over_every_page()
    {
        await using var database = await StartWithRigsAsync();
        var shown = Rig.All.SortBy(RigSort.Driver, SortDirection.Ascending, Columns);

        var page = await shown.Paginate(2, 2, sum: r => r.Tank.Value, Token);
        var past = await shown.Paginate(9, 2, sum: r => r.Axles.Value, Token);
        var none = await shown.Where(r => r.Tank.Value > 1000).Paginate(3, 2, sum: r => r.Tank.Value, Token);

        Assert.Equal(["Cid", "Dan"], page.Rows.Select(r => r.Driver.Value));
        Assert.Equal((5, 2, 2, 120.5m), (page.Total, page.Number, page.Size, page.Sum));
        Assert.Equal((3, 17L), (past.Number, past.Sum));
        Assert.Equal(["Eve"], past.Rows.Select(r => r.Driver.Value));
        Assert.Equal((1, 0, 0m), (none.Number, none.Total, none.Sum));
        Assert.Empty(none.Rows);
    }

    [Fact]
    public async Task A_summed_page_of_a_locked_read_is_refused()
    {
        await using var database = await StartWithRigsAsync();

        var locked = await Record.ExceptionAsync(() => Rig.All.ForUpdate().Paginate(1, 2, sum: r => r.Tank.Value, Token));
        var occurring = await Record.ExceptionAsync(() => Rig.All.ForUpdate().Distinct(r => r.Axles.Value, Token));

        Assert.Contains("ForUpdate().Paginate()", Assert.IsType<InvalidOperationException>(locked).Message, StringComparison.Ordinal);
        Assert.Contains("ForUpdate().Distinct()", Assert.IsType<InvalidOperationException>(occurring).Message, StringComparison.Ordinal);
    }

    // ---- Distinct -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_values_occurring_are_each_there_once_and_none_is_left_out()
    {
        await using var database = await StartWithRigsAsync();

        var axles = await Rig.All.Distinct(r => r.Axles.Value, Token);
        var chips = await Rig.All.Distinct(r => r.Chip, Token);
        var bigTanks = await Rig.Where(r => r.Tank.Value > 25).Distinct(r => r.Axles.Value, Token);

        Assert.Equal([3L, 4L], axles.Order());
        Assert.Equal(["C-1"], chips.Select(c => c!.Value));
        Assert.Equal([3L, 4L], bigTanks.Order());
    }

    // ---- OrderBy / ThenBy with a direction -----------------------------------------------------------------------

    [Fact]
    public async Task A_direction_orders_the_rows_that_way()
    {
        await using var database = await StartWithRigsAsync();

        var up = await Rig.OrderBy(r => r.Driver, SortDirection.Ascending).Take(2).Select(r => r.Driver.Value);
        var down = await Rig.OrderBy(r => r.Driver, SortDirection.Descending).Take(2).Select(r => r.Driver.Value);
        var then = await Rig.OrderBy(r => r.Axles).ThenBy(r => r.Driver, SortDirection.Descending).Take(2).Select(r => r.Driver.Value);

        Assert.Equal(["Ada", "Bea"], up);
        Assert.Equal(["Eve", "Dan"], down);
        Assert.Equal(["Cid", "Bea"], then);
    }

    // ---- When ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_filter_applies_only_when_its_value_was_given_and_gets_text_trimmed()
    {
        await using var database = await StartWithRigsAsync();
        string? handed = null;

        var blank = await Rig.All.When("   ", (q, name) => q.Where(r => r.Driver.Value == name)).Count(Token);
        var none = await Rig.All.When((string?)null, (q, name) => q.Where(r => r.Driver.Value == name)).Count(Token);
        var named = await Rig.All.When(" Bea ", (q, name) => { handed = name; return q.Where(r => r.Driver.Value == name); }).Count(Token);

        Assert.Equal((5, 5, 1), (blank, none, named));
        Assert.Equal("Bea", handed);
    }

    [Fact]
    public async Task A_filter_of_a_number_or_a_value_object_applies_only_when_it_has_one()
    {
        await using var database = await StartWithRigsAsync();
        long? noAxles = null;
        long? fourAxles = 4;
        RigPlate? noPlate = null;
        var plate = RigPlate.Create("ABC-124");

        var everyAxle = await Rig.All.When(noAxles, (q, a) => q.Where(r => r.Axles.Value == a)).Count(Token);
        var four = await Rig.All.When(fourAxles, (q, a) => q.Where(r => r.Axles.Value == a)).Count(Token);
        var everyPlate = await Rig.All.When(noPlate, (q, p) => q.Where(r => r.Plate == p)).Count(Token);
        var one = await Rig.When(plate, (q, p) => q.Where(r => r.Plate == p)).Count(Token);

        Assert.Equal((5, 2, 5, 1), (everyAxle, four, everyPlate, one));
    }

    // ---- ToDictionary -------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_lookup_maps_each_rows_key_to_its_value()
    {
        await using var database = await StartWithRigsAsync();

        var drivers = await Rig.Where(r => r.Tank.Value > 25).ToDictionary(r => r.Plate, r => r.Driver.Value, Token);

        Assert.Equal(["Cid", "Eve"], drivers.Values.Order(StringComparer.Ordinal));
        Assert.Equal("Eve", drivers[RigPlate.Create("ABC-127")]);
    }

    [Fact]
    public async Task A_lookup_reads_its_two_columns_alone()
    {
        await using var database = await StartDatabaseAsync();
        var pair = ModelQuery<RigRead>.Pair(r => r.Id, r => r.Driver);

        var sql = await Rig.All.Query((q, _) => Task.FromResult(q.Select(pair).ToQueryString()), Token);

        Assert.Matches(@"^SELECT ""r""\.""id"", ""r""\.""driver""\s+FROM", sql);
    }

    [Fact]
    public async Task Two_rows_of_one_key_are_refused_as_a_lookup()
    {
        await using var database = await StartWithRigsAsync();

        var shared = await Record.ExceptionAsync(() => Rig.All.ToDictionary(r => r.Axles, r => r.Driver, Token));

        Assert.IsType<ArgumentException>(shared);
    }

    // ---- Sum / Average / Min / Max ------------------------------------------------------------------------------

    [Fact]
    public async Task The_totals_of_a_column_are_worked_out_in_the_database()
    {
        await using var database = await StartWithRigsAsync();

        var litres = await Rig.Sum(r => r.Tank.Value, Token);
        var axles = await Rig.Where(r => r.Tank.Value > 15).Sum(r => r.Axles.Value, Token);
        var ids = await Rig.Sum(r => r.Id, Token);
        var mean = await Rig.Average(r => r.Tank.Value, Token);
        var meanId = await Rig.Average(r => r.Id, Token);
        var least = await Rig.Min(r => r.Tank.Value, Token);
        var most = await Rig.Max(r => r.Id, Token);
        var latest = await Rig.Max(r => r.Inspected!.Value, Token);

        Assert.Equal(120.5m, litres);
        Assert.Equal(14L, axles);
        Assert.Equal(15, ids);
        Assert.Equal(24.1m, mean);
        Assert.Equal(3d, meanId);
        Assert.Equal(10.5m, least);
        Assert.Equal(5, most);
        Assert.Equal(new DateOnly(2024, 5, 1), latest);
    }

    [Fact]
    public async Task The_totals_of_no_rows_are_a_zero_sum_and_no_least_greatest_or_mean()
    {
        await using var database = await StartWithRigsAsync();
        var none = Rig.Where(r => r.Tank.Value > 1000);

        var sum = await none.Sum(r => r.Tank.Value, Token);
        var count = await none.Sum(r => r.Id, Token);
        var mean = await none.Average(r => r.Tank.Value, Token);
        var least = await none.Min(r => r.Id, Token);
        var most = await none.Max(r => r.Tank.Value, Token);
        var latest = await none.Max(r => r.Inspected!.Value, Token);

        Assert.Equal((0m, 0), (sum, count));
        Assert.Null(mean);
        Assert.Null(least);
        Assert.Null(most);
        Assert.Null(latest);
    }

    // The SQL a query writes, through the read context it runs on.
    private static Task<string> Sql<TRow>(ModelQuery<TRow> query)
        where TRow : class =>
        query.Query((q, _) => Task.FromResult(Regex.Replace(q.ToQueryString(), @"^\.param.*\n", "", RegexOptions.Multiline)), Token);

    // Not async: a TestDatabase binds the flow that starts it, and a binding made inside an async helper ends when the
    // helper returns — so the database is started here, in the test's flow, and only the seeding awaits.
    private Task<TestDatabase> StartWithRigsAsync() => WithRigs(StartDatabaseAsync());

    // Five rigs: three of three axles and two of four, so an order by axles ties.
    private static async Task<TestDatabase> WithRigs(Task<TestDatabase> starting)
    {
        var database = await starting;
        await Rig.Of("Ada", "ABC-123", 10.5m, 3, fueled: Noon(1)).Save(cancellationToken: Token);
        await Rig.Of("Bea", "ABC-124", 20, 3, chip: "C-1", fueled: Noon(2)).Save(cancellationToken: Token);
        await Rig.Of("Cid", "ABC-125", 30, 3, inspected: new DateOnly(2024, 5, 1), fueled: Noon(3)).Save(cancellationToken: Token);
        await Rig.Of("Dan", "ABC-126", 25, 4, inspected: new DateOnly(2024, 2, 1), fueled: Noon(4)).Save(cancellationToken: Token);
        await Rig.Of("Eve", "ABC-127", 35, 4, chip: "C-1", fueled: Noon(5)).Save(cancellationToken: Token);
        return database;
    }

    // Noon in UTC on a day of January 2024: the same day on the wall clock of any zone the tests run in.
    private static DateTime Noon(int day) => new(2024, 1, day, 12, 0, 0, DateTimeKind.Utc);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
