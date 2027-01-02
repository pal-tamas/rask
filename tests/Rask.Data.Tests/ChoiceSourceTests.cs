using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Querying;

namespace Rask.Data.Tests;

/// <summary>
///     A read face as a picker's rows: <c>X.Choice(id, …)</c>, <c>X.Choices(…)</c> and <c>X.ChoicePage(…)</c> — searched,
///     ordered and paged in the database, never naming another tenant's row.
/// </summary>
public sealed class ChoiceSourceTests : IDisposable
{
    private static readonly Guid Acme = new("7b2f0c3e-2b7d-4e9a-8c1b-0000000000a1");
    private static readonly Guid Globex = new("7b2f0c3e-2b7d-4e9a-8c1b-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Choice_names_the_row_its_id_names()
    {
        await using var database = await Start();
        var id = await Company(Acme, "Acme Kft");

        using (TenantInFlight.Use(Acme))
        {
            var choice = await RefCompany.Choice(id, c => c.Name, cancellationToken: Token);

            Assert.Equal(new ChoiceRow<Guid>(id, "Acme Kft"), choice);
        }
    }

    // A picker reads its rows again as it is opened after a save of one of these. No page queries them here: that alone has the save say so.
    [Fact]
    public async Task A_source_names_the_entity_it_reads_and_a_save_of_one_leaves_what_it_read_old()
    {
        await using var database = await Start();
        using (TenantInFlight.Use(Acme))
        {
            var tables = ((IReadsTables)RefCompany.Choices(c => c.Name)).Tables;
            LastSaves.Keep(tables);
            var read = QueryChanges.Latest;

            await Company(Acme, "Acme Kft");

            Assert.Equal([typeof(RefCompany)], tables);
            Assert.True(LastSaves.Any(tables, read));
            Assert.False(LastSaves.Any([typeof(string)], read));
        }
    }

    [Fact]
    public void The_values_rows_hold_and_a_search_of_the_apps_own_name_what_they_read_too()
    {
        var values = (IReadsTables)RefCompany.Select(c => c.Name).Distinct().Choices();
        var searched = (IReadsTables)RefCompany.OrderBy(c => c.Name).Choices(c => c.Id, c => c.Name, search: (c, typed) => c.Name.StartsWith(typed));

        Assert.Equal([typeof(RefCompany)], values.Tables);
        Assert.Equal([typeof(RefCompany)], searched.Tables);
    }

    [Fact]
    public async Task Choice_is_null_for_another_tenants_row_for_none_and_for_no_id()
    {
        await using var database = await Start();
        var globex = await Company(Globex, "Globex Zrt");

        using (TenantInFlight.Use(Acme))
        {
            var theirs = await RefCompany.Choice(globex, c => c.Name, cancellationToken: Token);
            var none = await RefCompany.Choice(Guid.NewGuid(), c => c.Name, cancellationToken: Token);
            var nothing = await RefCompany.Choice(null, c => c.Name, cancellationToken: Token);

            Assert.Equal((null, null, null), (theirs, none, nothing));
        }
    }

    [Fact]
    public async Task A_page_holds_what_was_typed_case_aside_in_order_with_the_whole_count()
    {
        await using var database = await Start();
        foreach (var name in new[] { "Kovacs es tarsa", "Bodnar", "KOVACS Bt", "Szabo", "kovacs" })
        {
            await Company(Acme, name);
        }

        using (TenantInFlight.Use(Acme))
        {
            var page = await RefCompany.ChoicePage(c => c.Name, " kovacs ", 0, 2, cancellationToken: Token);

            Assert.Equal(["KOVACS Bt", "Kovacs es tarsa"], page.Rows.Select(r => r.Text));
            Assert.Equal(3, page.Total);
            Assert.Empty(page.Picked);
        }
    }

    // The words are made here, in the app: the database searches by what it is told to, and keeps the query's own order.
    [Fact]
    public async Task Rows_whose_words_the_app_makes_are_found_by_the_search_given_and_come_in_the_querys_order()
    {
        await using var database = await Start();
        foreach (var name in new[] { "Kovacs", "Bodnar", "Kovats", "Szabo" })
        {
            await Company(Acme, name);
        }

        var hidden = await Company(Globex, "Kovari");

        using (TenantInFlight.Use(Acme))
        {
            var offered = RefCompany.OrderByDescending(c => c.Name)
                .Choices(c => c.Id, c => Worded(c.Name), search: (c, words) => c.Name.StartsWith(words), detail: c => Worded(c.Name + "!"));
            var every = await offered.Page("  ", 0, 10, cancellationToken: Token);
            var typed = await offered.Page(" Kov ", 0, 1, [every.Rows[^1].Id, hidden], Token);
            var next = await offered.Page("Kov", 1, 1, cancellationToken: Token);
            var held = await offered.Find(every.Rows[0].Id, Token);

            Assert.Equal(["<Szabo>", "<Kovats>", "<Kovacs>", "<Bodnar>"], every.Rows.Select(r => r.Text));
            Assert.Equal(("<Kovats>", "<Kovats!>", 2), (typed.Rows.Single().Text, typed.Rows.Single().Detail, typed.Total));
            Assert.Equal(["<Bodnar>"], typed.Picked.Select(r => r.Text));
            Assert.Equal(["<Kovacs>"], next.Rows.Select(r => r.Text));
            Assert.Equal("<Szabo>", held?.Text);
        }
    }

    private static string Worded(string name) => $"<{name}>";

    [Fact]
    public async Task Pages_follow_on_without_a_row_on_two_of_them()
    {
        await using var database = await Start();
        for (var i = 0; i < 5; i++)
        {
            await Company(Acme, "same");
        }

        using (TenantInFlight.Use(Acme))
        {
            var source = RefCompany.Choices(c => c.Name);
            var first = await source.Page("", 0, 3, cancellationToken: Token);
            var second = await source.Page("", 3, 3, cancellationToken: Token);

            Assert.Equal(5, first.Rows.Concat(second.Rows).Select(r => r.Id).Distinct().Count());
            Assert.Equal((5, 5), (first.Total, second.Total));
        }
    }

    [Fact]
    public async Task The_picked_rows_are_named_off_the_page_and_another_tenants_never()
    {
        await using var database = await Start();
        var held = await Company(Acme, "Zebra");
        await Company(Acme, "Alfa");
        var globex = await Company(Globex, "Globex Zrt");

        using (TenantInFlight.Use(Acme))
        {
            var page = await RefCompany.ChoicePage(c => c.Name, "", 0, 1, picked: [held, globex], cancellationToken: Token);

            Assert.Equal(["Alfa"], page.Rows.Select(r => r.Text));
            Assert.Equal([new ChoiceRow<Guid>(held, "Zebra")], page.Picked);
            Assert.Equal(2, page.Total);
        }
    }

    [Fact]
    public async Task A_detail_is_shown_under_the_words_and_found_by_too()
    {
        await using var database = await Start();
        await Company(Acme, "Acme Kft");

        using (TenantInFlight.Use(Acme))
        {
            var page = await RefCompany.Choices(c => c.Name, c => "dept " + c.Name).Page("DEPT", 0, 10, cancellationToken: Token);

            Assert.Equal(["dept Acme Kft"], page.Rows.Select(r => r.Detail));
        }
    }

    [Fact]
    public async Task A_filtered_query_offers_only_its_own_rows()
    {
        await using var database = await Start();
        await Company(Acme, "Alfa");
        await Company(Acme, "Béta");

        using (TenantInFlight.Use(Acme))
        {
            var page = await RefCompany.Where(c => c.Name != "Alfa").Choices(c => c.Id, c => c.Name).Page("", 0, 10, cancellationToken: Token);

            Assert.Equal(["Béta"], page.Rows.Select(r => r.Text));
        }
    }

    [Fact]
    public void A_source_over_a_list_asks_another_question_once_the_list_holds_other_ids()
    {
        List<Guid> ids = [];
        var before = RefCompany.Where(c => ids.Contains(c.Id)).Choices(c => c.Id, c => c.Name);

        ids.Add(Acme);
        var after = RefCompany.Where(c => ids.Contains(c.Id)).Choices(c => c.Id, c => c.Name);
        var again = RefCompany.Where(c => ids.Contains(c.Id)).Choices(c => c.Id, c => c.Name);

        Assert.NotEqual(before.Question, after.Question);
        Assert.Equal(after.Question, again.Question);
    }

    [Fact]
    public void An_expression_built_again_in_every_render_asks_the_same_question()
    {
        Assert.Equal(Longer(3).Question, Longer(3).Question);
        Assert.NotEqual(Longer(3).Question, Longer(4).Question);
        Assert.Equal("least, in rule", Differs(Longer(4), Longer(3)));

        // As an app's pickers of whoever holds a chip at a moment: the filter is an expression a method hands out.
        static IChoiceSource<Guid> Longer(int least)
        {
            var rule = LongerThan(least);
            return RefCompany.Where(c => Names.AsQueryable().Any(rule)).Choices(c => c.Id, c => c.Name);
        }
    }

    [Fact]
    public void An_expression_inside_another_in_a_list_and_in_a_tuple_is_compared_by_what_it_asks()
    {
        Assert.Equal(Nested(3).Question, Nested(3).Question);
        Assert.NotEqual(Nested(3).Question, Nested(4).Question);
        Assert.Equal(Listed(3).Question, Listed(3).Question);
        Assert.NotEqual(Listed(3).Question, Listed(4).Question);
        Assert.Equal(Paired(3).Question, Paired(3).Question);
        Assert.NotEqual(Paired(3).Question, Paired(4).Question);

        static IChoiceSource<Guid> Nested(int least)
        {
            var inner = LongerThan(least);
            Expression<Func<string, bool>> outer = name => Names.AsQueryable().Where(inner).Contains(name);
            return RefCompany.Where(c => Names.AsQueryable().Any(outer)).Choices(c => c.Id, c => c.Name);
        }

        static IChoiceSource<Guid> Listed(int least)
        {
            List<Expression<Func<string, bool>>> rules = [LongerThan(least), LongerThan(9)];
            return RefCompany.Where(c => rules.Equals(null) || c.Name != "").Choices(c => c.Id, c => c.Name);
        }

        static IChoiceSource<Guid> Paired(int least)
        {
            var pair = (LongerThan(least), least);
            return RefCompany.Where(c => pair.Equals(null) || c.Name != "").Choices(c => c.Id, c => c.Name);
        }
    }

    [Fact]
    public void A_moment_read_once_asks_the_same_and_the_clock_in_the_filter_is_named_as_what_differs()
    {
        var moment = new DateTime(2026, 12, 17, 8, 30, 0, DateTimeKind.Utc);
        Assert.Equal(At(moment).Question, At(moment).Question);
        Assert.NotEqual(At(moment).Question, At(moment.AddMinutes(1)).Question);

        var before = RefCompany.Where(c => Ticker.Now > 0).Choices(c => c.Id, c => c.Name);
        var after = RefCompany.Where(c => Ticker.Now > 0).Choices(c => c.Id, c => c.Name);

        Assert.NotEqual(before.Question, after.Question);
        Assert.Equal("Ticker.Now", Differs(after, before));

        static IChoiceSource<Guid> At(DateTime moment) =>
            RefCompany.Where(c => moment > DateTime.MinValue).Choices(c => c.Id, c => c.Name);
    }

    [Fact]
    public void An_expression_that_closes_over_itself_is_asked_without_end_of_the_stack()
    {
        Expression<Func<string, bool>>? itself = null;
        itself = name => Names.AsQueryable().Any(itself!);

        var source = RefCompany.Where(c => Names.AsQueryable().Any(itself)).Choices(c => c.Id, c => c.Name);

        Assert.Equal(source.Question, source.Question);
    }

    private static readonly string[] Names = ["Alfa"];

    private static Expression<Func<string, bool>> LongerThan(int least) => name => name.Length > least;

    private static string? Differs(IChoiceSource<Guid> after, IChoiceSource<Guid> before) =>
        Assert.IsAssignableFrom<IComparedQuestion>(after.Question).DiffersFrom(before.Question);

    // A clock that never says the same twice, as the wall clock in two renders.
    private static class Ticker
    {
        private static int _now;

        public static int Now => Interlocked.Increment(ref _now);
    }

    [Fact]
    public void Sources_of_another_filter_value_or_another_text_ask_other_questions()
    {
        var name = "Alfa";
        var alfa = RefCompany.Where(c => c.Name != name).Choices(c => c.Id, c => c.Name);

        var alfaAgain = RefCompany.Where(c => c.Name != name).Choices(c => c.Id, c => c.Name);
        name = "Béta";
        var beta = RefCompany.Where(c => c.Name != name).Choices(c => c.Id, c => c.Name);
        var detailed = RefCompany.Where(c => c.Name != name).Choices(c => c.Id, c => c.Name, c => c.Name);

        Assert.Equal(alfa.Question, alfaAgain.Question);
        Assert.NotEqual(alfa.Question, beta.Question);
        Assert.NotEqual(beta.Question, detailed.Question);
    }

    private static async Task<Guid> Company(Guid tenant, string name)
    {
        using (TenantInFlight.Use(tenant))
        {
            var company = RefCompany.Named(name);
            await company.Save(cancellationToken: Token);
            return company.Id;
        }
    }

    private Task<TestDatabase> Start() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
