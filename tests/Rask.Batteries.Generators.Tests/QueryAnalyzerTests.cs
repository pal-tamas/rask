using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The query rules: data is read in a <c>Query(…)</c>, not in <c>Render</c> (RASK260); a component writes through an
///     entry (RASK261), never inside a query (RASK262); an <c>On</c> that only reloads a query is <c>.On&lt;E&gt;()</c>
///     on it (RASK263); a query or command reads component state, not a local (RASK264); and listens for events (RASK265).
/// </summary>
public class QueryAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyze(string component) =>
        ModelStateAnalyzerHarness.RunAsync(
            new QueryAnalyzer(),
            QueryStubs.Core + QueryStubs.Drivers + "\nnamespace Fleet\n{\n    using System.Threading.Tasks;\n    using Rask.Core;\n" + component + "\n}\n");

    private static IEnumerable<string> Flagged(IReadOnlyList<Diagnostic> diagnostics, string id) =>
        diagnostics.Where(d => d.Id == id).Select(static d => d.Flagged());

    [Fact]
    public async Task Data_read_straight_in_the_render_is_refused()
    {
        var source = """
            public sealed class Board(StandBoard board) : Component
            {
                protected override Component? Render() => Show(board.Statuses());

                private static Component? Show(System.Collections.Generic.List<string> statuses) => null;
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(["board.Statuses()"], Flagged(diagnostics, "RASK260"));
    }

    [Fact]
    public async Task A_read_in_a_member_Render_calls_is_RASK260()
    {
        var source = """
            public sealed class Board : Component
            {
                protected override Component? Render() => Count() > 0 ? null : this;

                private int Count() => Driver.Where(d => d.Active).Count().Result;
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(["Driver.Where(d => d.Active).Count()"], Flagged(diagnostics, "RASK260"));
    }

    [Fact]
    public async Task A_read_in_a_query_a_handler_or_a_command_is_no_RASK260()
    {
        var source = """
            public sealed class Board(StandBoard board) : Component
            {
                private Query<System.Collections.Generic.List<string>> Statuses => Query(() => board.Statuses());

                private Command Refresh => Command(async () => await board.ShipAsync(board.Statuses().Count));

                protected override Component? Render() => Statuses.Data is null ? null : this;

                public async Task Clicked() => await board.CountAsync(1, default);
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Empty(Flagged(diagnostics, "RASK260"));
    }

    [Fact]
    public async Task An_aggregates_method_called_from_a_component_is_RASK261()
    {
        var source = """
            public sealed class Editor : Component
            {
                public void Save(Driver driver) => driver.Rename("x");
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(["driver.Rename(\"x\")"], Flagged(diagnostics, "RASK261"));
    }

    [Fact]
    public async Task An_aggregate_handed_to_a_lambda_to_set_up_before_it_is_saved_is_not_RASK261()
    {
        var source = """
            public sealed class Register(Enrolment enrolment) : Component
            {
                public Task Submit() => enrolment.Enrol((Driver driver) => driver.Rename("x"));
            }

            public sealed class Enrolment
            {
                public Task Enrol(System.Action<Driver> setUp) => Task.CompletedTask;
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Empty(Flagged(diagnostics, "RASK261"));
    }

    [Fact]
    public async Task A_write_inside_a_query_is_RASK262()
    {
        var source = """
            public sealed class Editor : Component
            {
                private Query<int> Renamed => Query(async () => { await Driver.Rename(1, "x"); return 1; });
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(["Driver.Rename(1, \"x\")"], Flagged(diagnostics, "RASK262"));
    }

    [Theory]
    [InlineData("private void On(DriversChanged e) => Count.Reload();")]
    [InlineData("private Task On(DriversChanged e) => Count.Reload();")]
    [InlineData("private async Task On(DriversChanged e) { await Count.Reload(); }")]
    [InlineData("private Task On(DriversChanged e) { return Count.Reload(); }")]
    [InlineData("private object On(DriversChanged e) => Count.Reload();")]
    public async Task An_On_that_only_reloads_a_query_is_RASK263(string on)
    {
        var source = """
            public sealed class Board : Component
            {
                private Query<int> Count => Query(() => Driver.Where(d => d.Active).Count());

                ON
            }
            """.Replace("ON", on, StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.Equal(["On"], Flagged(diagnostics, "RASK263"));
    }

    [Fact]
    public async Task An_On_that_does_more_than_reload_is_no_RASK263()
    {
        var source = """
            public sealed class Board : Component
            {
                private int _seen;

                private Query<int> Count => Query(() => Driver.Where(d => d.Active).Count());

                private async Task On(DriversChanged e) { _seen++; await Count.Reload(); }
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Empty(Flagged(diagnostics, "RASK263"));
    }

    [Fact]
    public async Task A_local_or_parameter_of_the_enclosing_member_read_by_a_query_or_command_is_RASK264()
    {
        var source = """
            public sealed class Board(StandBoard board) : Component
            {
                public Query<int> Of(int depot) => Query(ct => board.CountAsync(depot, ct));

                public Command Ship()
                {
                    var id = 3;
                    return Command(() => board.ShipAsync(id));
                }
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(["depot", "id"], Flagged(diagnostics, "RASK264"));
    }

    [Fact]
    public async Task The_lambdas_own_parameters_and_locals_and_primary_constructor_parameters_are_no_RASK264()
    {
        var source = """
            public sealed class ParcelsPage(StandBoard store, int depot) : Component
            {
                private int? _picked;

                private Query<int> Parcels => Query(ct => store.CountAsync(depot, ct));

                private Query<string?> Picked => Query(ct => _picked is { } id ? store.FindAsync(id, ct) : Task.FromResult<string?>(null));

                private Command<int> Ship => Command(async (int id) => { var n = id; await store.ShipAsync(n); await Parcels.Reload(); });
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Empty(Flagged(diagnostics, "RASK264"));
    }

    [Fact]
    public async Task A_query_listening_for_what_is_not_an_event_is_RASK265()
    {
        var source = """
            public sealed class Board : Component
            {
                private Query<int> Count => Query(() => Driver.Where(d => d.Active).Count()).On<DriverFilter>();

                private Query<int> Heard => Query(() => Driver.Where(d => d.Active).Count()).On<DriversChanged>();
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(["On<DriverFilter>"], Flagged(diagnostics, "RASK265"));
    }

    [Theory]
    [InlineData("private void On(DriverFilter e) => Count.Reload();")]
    [InlineData("private void On(DriversChanged e) { if (e.Count > 0) { Count.Reload(); } }")]
    [InlineData("private Task On(DriversChanged e) => Task.CompletedTask;")]
    [InlineData("private Task On(DriversChanged e) => new Board().Count.Reload();")]
    public async Task An_On_for_what_is_no_event_or_that_reloads_no_query_of_its_own_is_no_RASK263(string on)
    {
        var source = """
            public sealed class Board : Component
            {
                private Query<int> Count => Query(() => Driver.Where(d => d.Active).Count());

                ON
            }
            """.Replace("ON", on, StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.Empty(Flagged(diagnostics, "RASK263"));
    }

    [Fact]
    public async Task An_entry_that_takes_the_version_is_named_to_the_RASK261_fix_and_a_method_without_an_entry_is_no_RASK261()
    {
        var source = """
            public sealed class Editor : Component
            {
                public void Retire(Driver driver) => driver.Retire();

                public void Touch(Driver driver) => driver.Touch();
            }
            """;

        var diagnostics = await Analyze(source);

        var retire = Assert.Single(diagnostics, static d => d.Id == "RASK261");
        Assert.Equal("driver.Retire()", retire.Flagged());
        Assert.Equal("1", retire.Properties[QueryAnalyzer.VersionProperty]);
        Assert.Equal("Driver", retire.Properties[QueryAnalyzer.AggregateProperty]);
    }

    [Fact]
    public async Task A_service_read_in_a_lambda_Render_runs_in_place_is_RASK260_with_On_named_and_a_handlers_is_not()
    {
        var source = """
            public sealed class Board(StandBoard board) : Component
            {
                private readonly int[] _ids = [1, 2];

                protected override Component? Render() =>
                    System.Linq.Enumerable.Any(System.Linq.Enumerable.Select(_ids, id => Row(id)), name => name is null) ? null : this;

                private string? Row(int id) => board.Name(id);

                public System.Func<string?> Clicked(int id) => () => board.Name(id);
            }
            """;

        var diagnostics = await Analyze(source);

        var read = Assert.Single(diagnostics, static d => d.Id == "RASK260");
        Assert.Equal("board.Name(id)", read.Flagged());
        Assert.Contains("Query(() => …).On<E>()", read.GetMessage(), StringComparison.Ordinal);
        Assert.False(read.Properties.ContainsKey(QueryAnalyzer.TypeProperty));
    }

    [Fact]
    public async Task A_read_in_a_property_Render_reads_or_awaited_in_a_method_it_calls_is_RASK260()
    {
        var source = """
            public sealed class Board : Component
            {
                protected override Component? Render() => Total + Shown + Load().Result > 0 ? null : this;

                private int Total
                {
                    get { return Driver.Where(d => d.Active).Count().Result; }
                }

                private int Shown => Driver.Where(d => !d.Active).Count().Result;

                private async Task<int> Load() => (await Driver.Where(d => d.Name == "x")).Count;
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(
            ["Driver.Where(d => d.Active).Count()", "Driver.Where(d => !d.Active).Count()", "await Driver.Where(d => d.Name == \"x\")"],
            Flagged(diagnostics, "RASK260"));
    }

    [Fact]
    public async Task A_read_on_a_service_field_is_named_for_the_fix_without_clashing_with_a_member()
    {
        var source = """
            public sealed class Board : Component
            {
                private readonly StandBoard _board = new();

                private int Count => 0;

                protected override Component? Render() => _board.CountAsync(1, default).Result + _board.Statuses().Count > Count ? null : this;
            }
            """;

        var diagnostics = await Analyze(source);

        var reads = diagnostics.Where(static d => d.Id == "RASK260").ToList();
        Assert.Equal(["_board.CountAsync(1, default)", "_board.Statuses()"], reads.Select(static d => d.Flagged()));
        Assert.Equal(["Count2", "Statuses"], reads.Select(static d => d.Properties[QueryAnalyzer.NameProperty]));
        Assert.False(reads[0].Properties.ContainsKey(QueryAnalyzer.TypeProperty));
        Assert.EndsWith("List<string>", reads[1].Properties[QueryAnalyzer.TypeProperty], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_method_of_the_app_that_reads_is_RASK260_and_a_long_read_is_shortened_in_the_message()
    {
        var source = """
            public static class DriverStore
            {
                public static Task<int> ActiveDriversCountedAcrossEveryDepotAndCompanyOfTheFleet(bool active) =>
                    Driver.Where(d => d.Active == active).Count();
            }

            public sealed class Board : Component
            {
                protected override Component? Render() => DriverStore.ActiveDriversCountedAcrossEveryDepotAndCompanyOfTheFleet(true).Result > 0 ? null : this;
            }
            """;
        const string call = "DriverStore.ActiveDriversCountedAcrossEveryDepotAndCompanyOfTheFleet(true)";

        var diagnostics = await Analyze(source);

        var read = Assert.Single(diagnostics, static d => d.Id == "RASK260");
        Assert.Equal(call, read.Flagged());
        Assert.Equal("ActiveDriversCountedAcrossEveryDepotAndCompanyOfTheFleet", read.Properties[QueryAnalyzer.NameProperty]);
        Assert.Contains("'" + call[..57] + "…'", read.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_choice_source_a_choice_list_and_a_call_returning_nothing_are_no_RASK260()
    {
        var source = """
            public sealed class Board(StandBoard board, Picks picks) : Component
            {
                protected override Component? Render()
                {
                    board.Ping();
                    return board.Choices() is null || picks.Count() > 0 ? null : this;
                }
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Empty(Flagged(diagnostics, "RASK260"));
    }

    [Fact]
    public async Task A_read_of_a_local_in_Render_is_RASK260_with_no_type_for_the_fix_to_extract()
    {
        var source = """
            public sealed class Board(StandBoard board) : Component
            {
                protected override Component? Render()
                {
                    var id = 1;
                    return board.Name(id) is null ? null : this;
                }
            }
            """;

        var diagnostics = await Analyze(source);

        var read = Assert.Single(diagnostics, static d => d.Id == "RASK260");
        Assert.Equal("board.Name(id)", read.Flagged());
        Assert.False(read.Properties.ContainsKey(QueryAnalyzer.TypeProperty));
    }

    [Fact]
    public async Task A_write_on_an_aggregate_a_query_loaded_or_through_an_entry_is_RASK262()
    {
        var source = """
            public sealed class Editor : Component
            {
                private Query<int> Made => Query(async () =>
                {
                    var driver = await Driver.Find(1);
                    driver.Rename("x");
                    await Driver.Retire(1, 2);
                    return 1;
                });
            }
            """;

        var diagnostics = await Analyze(source);

        var writes = diagnostics.Where(static d => d.Id == "RASK262").ToList();
        Assert.Equal(["driver.Rename(\"x\")", "Driver.Retire(1, 2)"], writes.Select(static d => d.Flagged()));
        Assert.Contains("'Rename(…)'", writes[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Driver.Retire(…)'", writes[1].GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }
}
