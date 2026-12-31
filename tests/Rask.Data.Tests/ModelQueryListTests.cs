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
        var unordered = await Sql(Rig.Where(r => r.Yard.Value > 1).Window(2, 2));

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

        var page = await Rig.Where(r => r.Yard.Value >= 20).OrderByDescending(r => r.Yard).Select(r => r.Driver.Value).Paginate(1, 2, Token);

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

        var page = await Rig.Where(r => r.Yard.Value > 1000).OrderBy(r => r.Driver).Paginate(4, 2, Token);

        Assert.Equal((1, 0), (page.Number, page.Total));
        Assert.Empty(page.Rows);
    }

    // ---- Select(Row).OrderBy(Sort, Dir) ------------------------------------------------------------------------------

    private static readonly System.Linq.Expressions.Expression<Func<RigRead, RigRow>> Row =
        r => new RigRow(r.Id, r.Driver.Value, r.Axles.Value, Spelled(r.Axles.Value)) { Metres = r.Yard.Value };

    [Theory]
    [InlineData("driver", SortDirection.Descending, new[] { "Eve", "Dan", "Cid", "Bea", "Ada" })]
    [InlineData("Driver", SortDirection.Ascending, new[] { "Ada", "Bea", "Cid", "Dan", "Eve" })]
    [InlineData("metres", SortDirection.Descending, new[] { "Eve", "Cid", "Dan", "Bea", "Ada" })] // set beside the constructor
    [InlineData("axles", SortDirection.Descending, new[] { "Dan", "Eve", "Ada", "Bea", "Cid" })] // ties by the key
    [InlineData("axles", SortDirection.Ascending, new[] { "Ada", "Bea", "Cid", "Dan", "Eve" })]
    [InlineData(null, SortDirection.Ascending, new[] { "Eve", "Cid", "Dan", "Bea", "Ada" })] // the query's own, by the yard
    [InlineData("nothing-of-it", SortDirection.Ascending, new[] { "Eve", "Cid", "Dan", "Bea", "Ada" })]
    [InlineData("driver; DROP TABLE rigs", SortDirection.Ascending, new[] { "Eve", "Cid", "Dan", "Bea", "Ada" })]
    [InlineData("plate", SortDirection.Descending, new[] { "Eve", "Cid", "Dan", "Bea", "Ada" })] // a column the row does not show
    [InlineData("spelled", SortDirection.Ascending, new[] { "Eve", "Cid", "Dan", "Bea", "Ada" })] // a method of the app's
    public async Task A_list_is_ordered_by_the_member_of_its_row_the_address_names(string? sort, SortDirection direction, string[] drivers)
    {
        await using var database = await StartWithRigsAsync();
        var rows = Rig.OrderByDescending(r => r.Yard).Select(Row).OrderBy(sort, direction);

        var all = await rows;
        var pages = new[] { await rows.Paginate(1, 2, Token), await rows.Paginate(2, 2, Token), await rows.Paginate(3, 2, Token) };

        Assert.Equal(drivers, all.Select(r => r.Driver));
        Assert.Equal(drivers, pages.SelectMany(p => p.Rows).Select(r => r.Driver));
        Assert.All(pages, p => Assert.Equal(5, p.Total));
    }

    // Three axles: Ada, Bea, Cid; four: Dan, Eve.
    [Theory]
    [InlineData("axles", new[] { "Cid", "Bea", "Ada", "Eve", "Dan" })] // between equal ones, ahead of the key
    [InlineData(null, new[] { "Eve", "Dan", "Cid", "Bea", "Ada" })] // no name and no order before: the first
    [InlineData("nothing-of-it", new[] { "Eve", "Dan", "Cid", "Bea", "Ada" })]
    [InlineData("spelled", new[] { "Eve", "Dan", "Cid", "Bea", "Ada" })]
    public async Task What_follows_the_named_order_decides_between_equal_rows_or_is_the_order(string? sort, string[] drivers)
    {
        await using var database = await StartWithRigsAsync();

        var rows = await Rig.Select(Row).OrderBy(sort, SortDirection.Ascending).ThenByDescending(r => r.Driver);

        Assert.Equal(drivers, rows.Select(r => r.Driver));
    }

    [Fact]
    public async Task A_query_that_had_an_order_keeps_it_where_the_address_names_none_and_the_next_decides_between_equal_rows()
    {
        await using var database = await StartWithRigsAsync();

        var unnamed = await Rig.OrderByDescending(r => r.Axles).Where(r => r.Yard.Value > 0).Select(Row).OrderBy(null, SortDirection.Ascending)
            .ThenBy(r => r.Driver, SortDirection.Descending);

        Assert.Equal(["Eve", "Dan", "Cid", "Bea", "Ada"], unnamed.Select(r => r.Driver));
    }

    [Fact]
    public async Task A_projected_list_is_filtered_and_ordered_by_what_its_row_is_made_of()
    {
        await using var database = await StartWithRigsAsync();
        string? typed = " b ";

        var written = await Rig.Select(Row).Where(r => r.Metres > 15).OrderByDescending(r => r.Axles).ThenBy(r => r.Driver);
        var direction = await Rig.Select(Row).OrderBy(r => r.Driver, SortDirection.Descending).Paginate(1, 2, Token);
        var given = await Rig.Select(Row).Where(typed, (r, name) => r.Driver.ToLower().Contains(name)).Where((long?)3, (r, axles) => r.Axles == axles);
        var leftOut = await Rig.Select(Row).Where("  ", (r, name) => r.Driver == name).Where((RigPlate?)null, (r, _) => r.Id == 0).Count(Token);

        Assert.Equal(["Dan", "Eve", "Bea", "Cid"], written.Select(r => r.Driver));
        Assert.Equal(["Eve", "Dan"], direction.Rows.Select(r => r.Driver));
        Assert.Equal(["Bea"], given.Select(r => r.Driver));
        Assert.Equal(5, leftOut);
    }

    [Fact]
    public void A_second_order_with_none_before_it_is_refused()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Rig.Select(Row).ThenBy(r => r.Driver));

        Assert.Contains("OrderBy", refused.Message, StringComparison.Ordinal);
    }

    // One order in the database, not the rows sorted after they are read, and by the column itself.
    [Fact]
    public async Task The_order_is_the_databases_by_the_column_the_row_is_made_of()
    {
        var statements = new System.Collections.Concurrent.ConcurrentBag<string>();
        await using var database = await WithRigs(TestDatabase.Start(o => o
            .UseSqlite(_sqlite.ConnectionString).LogTo(statements.Add, [Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandExecuted]), cancellationToken: Token));

        await Rig.OrderBy(r => r.Yard).Select(Row).OrderBy("axles", SortDirection.Descending).ThenBy(r => r.Driver).Paginate(1, 2, Token);

        Assert.Contains(statements, sql => Regex.IsMatch(sql, @"ORDER BY ""r""\.""axles"" DESC, ""r""\.""driver"", ""r""\.""id""\s+LIMIT"));
    }

    // A filter written after the order stands between the two in the query, and in no way of the second.
    [Fact]
    public async Task A_second_order_follows_the_first_over_a_filter_and_not_over_a_cut()
    {
        await using var database = await StartWithRigsAsync();

        var rows = await Rig.OrderBy(r => r.Axles).Where(r => r.Yard.Value > 0).ThenByDescending(r => r.Driver).Select(r => r.Driver.Value);
        var cut = await Record.ExceptionAsync(async () => await Rig.OrderBy(r => r.Axles).Take(2).ThenBy(r => r.Driver));

        Assert.Equal(["Cid", "Bea", "Ada", "Eve", "Dan"], rows);
        Assert.Contains("Take", Assert.IsType<InvalidOperationException>(cut).Message, StringComparison.Ordinal);
    }

    private static string Spelled(long number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private sealed record RigRow(int Id, string Driver, long Axles, string Spelled)
    {
        public decimal Metres { get; init; }
    }

    // ---- Distinct -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_values_occurring_are_each_there_once_and_none_is_one_of_them()
    {
        await using var database = await StartWithRigsAsync();

        var axles = await Rig.Select(r => r.Axles.Value).Distinct();
        var chips = await Rig.Select(r => r.Chip).Distinct();
        var bigYards = await Rig.Where(r => r.Yard.Value > 25).Select(r => r.Axles.Value).Distinct().OrderByDescending(a => a);
        var filtered = await Rig.Select(r => r.Axles.Value).Distinct().Where(a => a > 3).Count(Token);
        var page = await Rig.Select(r => r.Axles.Value).Distinct().OrderBy(a => a).Paginate(2, 1, Token);
        var unordered = Record.Exception(() => { _ = Rig.Select(r => r.Axles.Value).Distinct().Paginate(1, 1, Token); });
        var named = Record.Exception(() => Rig.Select(Row).Distinct().OrderBy("driver", SortDirection.Ascending));

        Assert.Equal([3L, 4L], axles.Order());
        Assert.Equal([null, "C-1"], chips.Select(c => c?.Value).Order(StringComparer.Ordinal));
        Assert.Equal([4L, 3L], bigYards);
        Assert.Equal(1, filtered);
        Assert.Equal(2, page.Total);
        Assert.Equal([4L], page.Rows);
        Assert.Contains("OrderBy", Assert.IsType<InvalidOperationException>(unordered).Message, StringComparison.Ordinal);
        Assert.Contains("Distinct()", Assert.IsType<InvalidOperationException>(named).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_values_occurring_in_locked_rows_are_refused()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Rig.All.ForUpdate().Select(r => r.Axles.Value).Distinct());

        Assert.Contains("ForUpdate().Distinct()", refused.Message, StringComparison.Ordinal);
    }

    // What a filter offers: the values the rows hold, not every one there is.
    [Fact]
    public async Task The_values_occurring_are_a_pickers_choices_by_their_names()
    {
        await using var database = await StartWithRigsAsync();
        long? none = null;

        var axles = Rig.Select(r => r.Axles.Value).Distinct().Choices();
        var chips = Rig.Select(r => r.Chip).Distinct().Choices();
        var drivers = Rig.Where(none, (r, a) => r.Axles.Value == a).Select(r => r.Driver.Value).Distinct().Choices();
        var some = await axles.Page("", 0, 10, [9L], Token);
        var typed = await drivers.Page(" D ", 0, 1, cancellationToken: Token);

        Assert.Equal([(3L, "3"), (4L, "4")], some.Rows.Select(r => (r.Id, r.Text)));
        Assert.Equal((2, "9"), (some.Total, Assert.Single(some.Picked).Text)); // held, though no row has it any more
        Assert.Equal(["C-1"], (await chips.Page("", 0, 10, cancellationToken: Token)).Rows.Select(r => r.Id!.Value)); // none is no choice
        Assert.Equal((3, "Ada"), (typed.Total, typed.Rows.Single().Text)); // Ada, Cid, Dan
        Assert.Equal("7", (await axles.Find(7L, Token))?.Text);
        Assert.Equal(Rig.Select(r => r.Axles.Value).Distinct().Choices().Question, axles.Question);
        Assert.NotEqual(Rig.Where(r => r.Yard.Value > 25).Select(r => r.Axles.Value).Distinct().Choices().Question, axles.Question);
    }

    [Fact]
    public async Task A_page_made_into_other_rows_keeps_its_total_and_its_place()
    {
        await using var database = await StartWithRigsAsync();

        var page = (await Rig.OrderBy(r => r.Driver).Paginate(2, 2, Token)).Select(r => r.Driver.Value.Length + r.Driver.Value);

        Assert.Equal(["3Cid", "3Dan"], page.Rows);
        Assert.Equal((5, 2, 2), (page.Total, page.Number, page.Size));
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

    // ---- Where(value, …) ----------------------------------------------------------------------------------------

    [Fact]
    public async Task A_filter_applies_only_when_its_value_was_given_and_gets_text_trimmed()
    {
        await using var database = await StartWithRigsAsync();

        var blank = await Rig.All.Where("   ", (r, name) => r.Driver.Value == name).Count(Token);
        var none = await Rig.Where((string?)null, (r, name) => r.Driver.Value == name).Count(Token);
        var named = await Rig.All.Where(" Bea ", (r, name) => r.Driver.Value == name).Select(r => r.Driver.Value);

        Assert.Equal((5, 5), (blank, none));
        Assert.Equal(["Bea"], named);
    }

    [Fact]
    public async Task A_filter_of_a_number_a_value_object_or_a_list_applies_only_when_it_has_one()
    {
        await using var database = await StartWithRigsAsync();
        long? noAxles = null;
        long? fourAxles = 4;
        RigPlate? noPlate = null;
        var plate = Chosen("ABC-124");
        List<long> chosen = [4L];
        List<long> nothingChosen = [];

        var everyAxle = await Rig.Where(noAxles, (r, a) => r.Axles.Value == a).Count(Token);
        var four = await Rig.All.Where(fourAxles, (r, a) => r.Axles.Value == a).Count(Token);
        var everyPlate = await Rig.All.Where(noPlate, (r, p) => r.Plate == p).Count(Token);
        var one = await Rig.Where(plate, (r, p) => r.Plate == p).Count(Token);
        var every = await Rig.Where(nothingChosen, (r, a) => a.Contains(r.Axles.Value)).Count(Token);
        var listed = await Rig.Where(chosen, (r, a) => a.Contains(r.Axles.Value)).Count(Token);

        Assert.Equal((5, 2, 5, 1, 5, 2), (everyAxle, four, everyPlate, one, every, listed));
    }

    // As a page has it: a plate, or none.
    private static RigPlate? Chosen(string? plate) => plate is null ? null : RigPlate.Create(plate);

    [Fact]
    public async Task A_queryable_takes_the_same_filter_and_a_page()
    {
        await using var database = await StartWithRigsAsync();
        long? four = 4;

        var rows = Rig.All.AsQueryable().Where(four, (r, a) => r.Axles.Value == a).Where("", (r, name) => r.Driver.Value == name)
            .Where((List<long>?)null, (r, a) => a.Contains(r.Axles.Value));
        var page = await rows.OrderBy(r => r.Axles).Paginate(2, 1, Token);

        Assert.Equal((2, 2, "Eve"), (page.Total, page.Number, Assert.Single(page.Rows).Driver.Value));
    }

    // The value is the statement's parameter, not written into it: one plan for every value.
    [Fact]
    public async Task What_was_given_is_a_parameter_of_the_statement()
    {
        await using var database = await StartDatabaseAsync();

        var sql = await Sql(Rig.Where("Bea", (r, name) => r.Driver.Value == name));

        Assert.Matches(@"""r""\.""driver"" = @\w+", sql);
    }

    // ---- ToDictionary -------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_lookup_maps_each_rows_key_to_its_value()
    {
        await using var database = await StartWithRigsAsync();

        var drivers = await Rig.Where(r => r.Yard.Value > 25).ToDictionary(r => r.Plate, r => r.Driver.Value, Token);

        Assert.Equal(["Cid", "Eve"], drivers.Values.Order(StringComparer.Ordinal));
        Assert.Equal("Eve", drivers[RigPlate.Create("ABC-127")]);
    }

    [Fact]
    public async Task A_lookup_reads_its_two_columns_alone()
    {
        await using var database = await StartDatabaseAsync();
        var pair = ModelQuery<RigRead>.Pair(r => r.Id, r => r.Driver);

        var sql = await Rig.All.Read((_, q, _) => Task.FromResult(q.Select(pair).ToQueryString()), Token);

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

        var litres = await Rig.Sum(r => r.Yard.Value, Token);
        var axles = await Rig.Where(r => r.Yard.Value > 15).Sum(r => r.Axles.Value, Token);
        var ids = await Rig.Sum(r => r.Id, Token);
        var mean = await Rig.Average(r => r.Yard.Value, Token);
        var meanId = await Rig.Average(r => r.Id, Token);
        var least = await Rig.Min(r => r.Yard.Value, Token);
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
        var none = Rig.Where(r => r.Yard.Value > 1000);

        var sum = await none.Sum(r => r.Yard.Value, Token);
        var count = await none.Sum(r => r.Id, Token);
        var mean = await none.Average(r => r.Yard.Value, Token);
        var least = await none.Min(r => r.Id, Token);
        var most = await none.Max(r => r.Yard.Value, Token);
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
        query.Read((_, q, _) => Task.FromResult(Regex.Replace(q.ToQueryString(), @"^\.param.*\n", "", RegexOptions.Multiline)), Token);

    // Not async: a TestDatabase binds the flow that starts it, and a binding made inside an async helper ends when the
    // helper returns — so the database is started here, in the test's flow, and only the seeding awaits.
    private Task<TestDatabase> StartWithRigsAsync() => WithRigs(StartDatabaseAsync());

    // Five rigs: three of three axles and two of four, so an order by axles ties.
    private static async Task<TestDatabase> WithRigs(Task<TestDatabase> starting)
    {
        var database = await starting;
        await Rig.Of("Ada", "ABC-123", 10.5m, 3, packed: Noon(1)).Save(cancellationToken: Token);
        await Rig.Of("Bea", "ABC-124", 20, 3, chip: "C-1", packed: Noon(2)).Save(cancellationToken: Token);
        await Rig.Of("Cid", "ABC-125", 30, 3, inspected: new DateOnly(2024, 5, 1), packed: Noon(3)).Save(cancellationToken: Token);
        await Rig.Of("Dan", "ABC-126", 25, 4, inspected: new DateOnly(2024, 2, 1), packed: Noon(4)).Save(cancellationToken: Token);
        await Rig.Of("Eve", "ABC-127", 35, 4, chip: "C-1", packed: Noon(5)).Save(cancellationToken: Token);
        return database;
    }

    // Noon in UTC on a day of January 2024: the same day on the wall clock of any zone the tests run in.
    private static DateTime Noon(int day) => new(2024, 1, day, 12, 0, 0, DateTimeKind.Utc);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
