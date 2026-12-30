using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The browser-readiness rules (RASK331–RASK336): what in a component cannot move to the browser as written. An Info while
///     <c>&lt;RaskRender&gt;</c> is server or absent, an Error under wasm and auto — and RASK331 an Error on every host.
/// </summary>
public class BrowserReadinessAnalyzerTests
{
    // What the rules know by name beyond the query surface: Current.Service, a page's EditContext and ElementRef, a DbContext, a
    // server-only service (it holds a socket) and a plain one.
    private const string Surface = """
        namespace Rask
        {
            public static class Current
            {
                public static T Service<T>() where T : notnull => default!;
            }
        }

        namespace Rask.Core
        {
            // A plain object of properties by its shape: only its name keeps it from travelling.
            public class ElementRef
            {
                public string Id { get; set; } = "";
            }
        }

        namespace Rask.Core.Forms
        {
            public sealed class EditContext
            {
                public string Model { get; set; } = "";
            }
        }

        namespace Fleet
        {
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.EntityFrameworkCore;

            public sealed class FleetDb(DbContextOptions<FleetDb> options) : DbContext(options);

            public sealed class StandTalk(System.Net.Sockets.TcpClient client)
            {
                public Task<int> AtStand(int stand, string text) => Task.FromResult(stand);
                public Task Ask(int stand, Func<string, bool> answered) => Task.CompletedTask;
            }

            public interface IShippingRows
            {
                int Count { get; }
            }

            public sealed class ShippingRows(StandBoard? board) : IShippingRows
            {
                public int Count => board is null ? 0 : 1;
            }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyze(string component, string? render = null) =>
        ModelStateAnalyzerHarness.RunAsync(
            new BrowserReadinessAnalyzer(),
            QueryStubs.Core + QueryStubs.Drivers + Surface +
            "\nnamespace Fleet\n{\n    using System;\n    using System.Linq;\n    using System.Threading.Tasks;\n    using Microsoft.EntityFrameworkCore;\n    using Rask;\n    using Rask.Core;\n" +
            component + "\n}\n",
            properties: render is null ? null : new Dictionary<string, string> { [RenderModes.Property] = render });

    private static IEnumerable<(string Flagged, DiagnosticSeverity Severity)> Found(IReadOnlyList<Diagnostic> diagnostics, string id) =>
        diagnostics.Where(d => d.Id == id).Select(static d => (d.Flagged(), d.Severity));

    [Theory]
    [InlineData(null)]
    [InlineData("server")]
    [InlineData("wasm")]
    public async Task A_DbContext_or_its_factory_handed_to_a_component_is_an_Error_on_every_host(string? render)
    {
        var source = """
            public sealed class Stands(IDbContextFactory<FleetDb> contexts, FleetDb db, StandBoard board) : Component
            {
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Equal([("contexts", DiagnosticSeverity.Error), ("db", DiagnosticSeverity.Error)], Found(diagnostics, "RASK331"));
    }

    [Theory]
    [InlineData(null, DiagnosticSeverity.Info)]
    [InlineData("server", DiagnosticSeverity.Info)]
    [InlineData("wasm", DiagnosticSeverity.Error)]
    [InlineData("Auto", DiagnosticSeverity.Error)]
    [InlineData("static", DiagnosticSeverity.Info)]
    public async Task Current_Service_of_a_server_only_service_is_RASK332_as_loud_as_the_render_mode_says(string? render, DiagnosticSeverity severity)
    {
        var source = """
            public sealed class Stands : Component
            {
                public Task Ping() => Current.Service<StandTalk>().AtStand(1, "ping");

                public int Seen() => Current.Service<StandBoard>().Statuses().Count;
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Equal([("Current.Service<StandTalk>()", severity)], Found(diagnostics, "RASK332"));
        Assert.Equal("StandTalk", Assert.Single(diagnostics, static d => d.Id == "RASK332").Properties[BrowserReadinessAnalyzer.ServiceProperty]);
    }

    [Theory]
    [InlineData(null, DiagnosticSeverity.Info)]
    [InlineData("wasm", DiagnosticSeverity.Error)]
    public async Task The_service_container_handed_kept_or_passed_in_a_component_is_RASK333(string? render, DiagnosticSeverity severity)
    {
        var source = """
            public sealed class Loader(IServiceProvider services) : Component
            {
                public void Load()
                {
                    var scope = services;
                    Run(scope);
                }

                private static void Run(IServiceProvider provider) { }
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Equal([("services", severity), ("scope", severity), ("scope", severity)], Found(diagnostics, "RASK333"));
    }

    [Theory]
    [InlineData(null, DiagnosticSeverity.Info)]
    [InlineData("wasm", DiagnosticSeverity.Error)]
    public async Task A_frozen_lambda_taking_along_a_value_with_no_wire_shape_is_RASK334_naming_it(string? render, DiagnosticSeverity severity)
    {
        var source = """
            public sealed class Shippings(StandTalk talk) : Component
            {
                public Func<Task> Row(IShippingRows rows, int stand) => async () => await talk.AtStand(stand, rows.Count.ToString());
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Equal([("rows", severity)], Found(diagnostics, "RASK334"));
        Assert.Contains("'rows' (IShippingRows)", Assert.Single(diagnostics, static d => d.Id == "RASK334").GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, DiagnosticSeverity.Info)]
    [InlineData("auto", DiagnosticSeverity.Error)]
    public async Task A_frozen_lambda_taking_along_a_delegate_is_RASK335_and_a_local_it_changes_is_not(string? render, DiagnosticSeverity severity)
    {
        var source = """
            public sealed class Stands(StandTalk talk) : Component
            {
                public Func<Task> Admin(int stand, Func<string, bool> answered)
                {
                    var asked = 0;
                    return async () =>
                    {
                        asked++;
                        await talk.Ask(stand, answered);
                    };
                }
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Equal([("answered", severity)], Found(diagnostics, "RASK335"));
        Assert.Empty(Found(diagnostics, "RASK334"));
    }

    [Fact]
    public async Task A_lambda_that_reaches_nothing_on_the_server_or_runs_in_place_takes_anything_along()
    {
        var source = """
            public sealed class Stands(StandBoard board) : Component
            {
                public Func<bool> Local(Func<string, bool> answered, IShippingRows rows) => () => answered(rows.Count.ToString());

                public int Counted(IShippingRows rows) => new[] { 1, 2 }.Select(p => board.Statuses().Count + rows.Count).Sum();

                public Query<int> Seen => Query(() => board.Statuses().Count);
            }
            """;

        var diagnostics = await Analyze(source, "wasm");

        Assert.Empty(Found(diagnostics, "RASK334"));
        Assert.Empty(Found(diagnostics, "RASK335"));
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("server", 0)]
    [InlineData("wasm", 0)]
    [InlineData("auto", 3)]
    public async Task A_component_field_with_no_wire_shape_is_RASK336_under_auto_alone(string? render, int count)
    {
        var source = """
            public sealed class Shippings(StandBoard board) : Component
            {
                private IShippingRows? _rows;
                private Task<int>? _loading;
                // TODO(ci/wire-shapes): a dictionary of wire-capable keys and values gets a wire shape there; drop it from the expected.
                private System.Collections.Generic.Dictionary<int, string> _byStand = new();
                private System.Collections.Generic.List<int> _open = [];
                private string? _search;
                private readonly StandBoard _board = board;
                private Query<int>? _count;
            }
            """;

        var diagnostics = await Analyze(source, render);

        var found = Found(diagnostics, "RASK336").ToList();
        Assert.Equal(count, found.Count);
        Assert.All(found, static f => Assert.Equal(DiagnosticSeverity.Error, f.Severity));
        if (count > 0)
        {
            Assert.Equal(["_rows", "_loading", "_byStand"], found.Select(static f => f.Flagged));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("server")]
    [InlineData("wasm")]
    [InlineData("auto")]
    public async Task A_plain_form_or_one_over_a_request_or_a_query_raises_no_readiness_rule(string? render)
    {
        var source = """
            public static class Ui
            {
                public static UiFormStart Form => new();
            }

            public sealed class UiFormStart
            {
                public UiForm<T> Model<T>(T model) where T : class => new();
                public UiForm<T> Model<T>(Query<T> query) where T : class => new();
                public UiForm<object> OnSubmit(Func<Task> submit) => new();
            }

            public sealed class UiForm<T> : Component where T : class
            {
                public UiForm<T> OnSubmit(Func<T, Task> submit) => this;
                public UiForm<T> this[Func<T, Component?> body] => this;
            }

            public sealed record RenameRequest(string Name);

            public sealed class RenameDriver : Component
            {
                private readonly RenameRequest _request = new("");
                private string _note = "";

                public int Id { get; set; }

                private Query<RenameRequest> Loaded => Query(() => new RenameRequest("Anna"));

                public Component? Body()
                {
                    var id = Id;
                    var name = _note;
                    Component plain = Ui.Form.OnSubmit(() => Driver.Rename(id, name))[f => null];
                    Component overRequest = Ui.Form.Model(_request).OnSubmit(r => Driver.Rename(id, r.Name))[r => null];
                    Component overQuery = Ui.Form.Model(Loaded).OnSubmit(async r => { await Driver.Rename(id, r.Name); _note = r.Name; })[r => null];
                    return _note.Length > 1 ? plain : _note.Length > 0 ? overRequest : overQuery;
                }
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Empty(diagnostics.Where(static d => d.Id.StartsWith("RASK33", StringComparison.Ordinal)).Select(static d => d.ToString()));
    }

    [Fact]
    public async Task Code_outside_a_component_is_not_asked()
    {
        var source = """
            public sealed class Loader(IServiceProvider services, IDbContextFactory<FleetDb> contexts)
            {
                public Task Ping() => Current.Service<StandTalk>().AtStand(1, "ping");
            }
            """;

        var diagnostics = await Analyze(source, "wasm");

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_DbContext_handed_through_a_constructor_written_out_is_RASK331_and_a_field_or_local_of_one_is_not()
    {
        var source = """
            public sealed class Stands : Component
            {
                private readonly FleetDb? _held;

                public Stands(FleetDb db) => _held = null;

                public void Use()
                {
                    FleetDb? local = null;
                    _ = local;
                }
            }
            """;

        var diagnostics = await Analyze(source, "auto");

        Assert.Equal([("db", DiagnosticSeverity.Error)], Found(diagnostics, "RASK331"));
    }

    [Fact]
    public async Task Current_Service_inside_a_handler_lambda_is_RASK332_and_of_a_DbContext_too()
    {
        var source = """
            public sealed class Stands : Component
            {
                public Func<Task> Ping => () => Current.Service<StandTalk>().AtStand(1, "ping");

                public int Open() => Current.Service<FleetDb>().GetHashCode();
            }
            """;

        var diagnostics = await Analyze(source, "wasm");

        Assert.Equal(
            [("Current.Service<StandTalk>()", DiagnosticSeverity.Error), ("Current.Service<FleetDb>()", DiagnosticSeverity.Error)],
            Found(diagnostics, "RASK332"));
    }

    [Fact]
    public async Task A_scope_factory_held_in_a_field_or_property_is_RASK333()
    {
        var source = """
            public sealed class Loader : Component
            {
                private Microsoft.Extensions.DependencyInjection.IServiceScopeFactory? _scopes;

                public IServiceProvider? Services { get; set; }
            }
            """;

        var diagnostics = await Analyze(source, "wasm");

        Assert.Equal([("_scopes", DiagnosticSeverity.Error), ("Services", DiagnosticSeverity.Error)], Found(diagnostics, "RASK333"));
    }

    [Fact]
    public async Task A_frozen_lambda_taking_ids_records_strings_and_a_cancellation_takes_nothing_that_cannot_travel()
    {
        var source = """
            public sealed class Stands(StandTalk talk) : Component
            {
                public Func<Task> Row(int stand, string text, DriverRead row, System.Collections.Generic.List<int> ids, System.Threading.CancellationToken cancellation) =>
                    async () => await talk.AtStand(stand + row.Id + ids.Count + cancellation.GetHashCode(), text);
            }
            """;

        var diagnostics = await Analyze(source, "wasm");

        Assert.Empty(Found(diagnostics, "RASK334"));
        Assert.Empty(Found(diagnostics, "RASK335"));
    }

    [Fact]
    public async Task A_lambda_inside_a_frozen_one_runs_on_the_server_too_and_is_reported_once()
    {
        var source = """
            public sealed class Stands(StandTalk talk) : Component
            {
                public Func<Task> Ask(int stand, Func<string, bool> answered) =>
                    async () => await talk.Ask(stand, text => answered(text) && talk.AtStand(stand, text).IsCompleted);
            }
            """;

        var diagnostics = await Analyze(source, "auto");

        Assert.Single(Found(diagnostics, "RASK335"));
    }

    [Fact]
    public async Task A_delegate_task_and_token_source_field_are_RASK336_under_auto()
    {
        var source = """
            public sealed class Stands : Component
            {
                private Func<int, bool>? _filter;
                private System.Threading.CancellationTokenSource? _stop;
                private const int Max = 3;
                private static StandTalk? _shared;
                private StandStatus _status;
            }

            public enum StandStatus { Free, Busy }
            """;

        var diagnostics = await Analyze(source, "auto");

        Assert.Equal(["_filter", "_stop"], Found(diagnostics, "RASK336").Select(static f => f.Flagged));
    }

    [Theory]
    [InlineData(null, "Server")]
    [InlineData("", "Server")]
    [InlineData("  ", "Server")]
    [InlineData("server", "Server")]
    [InlineData(" WASM ", "Wasm")]
    [InlineData("Auto", "Auto")]
    [InlineData("static", "Server")]
    [InlineData("islands", "Server")]
    public void The_render_mode_is_read_in_any_case_and_anything_else_is_server(string? written, string expected)
    {
        var mode = RenderModes.Parse(written);

        Assert.Equal(expected, mode.ToString());
        Assert.Equal(expected == "Server" ? DiagnosticSeverity.Info : DiagnosticSeverity.Error, mode.Severity());
    }

    [Fact]
    public async Task An_EditContext_and_an_ElementRef_are_RASK336_under_auto_whatever_they_hold()
    {
        var source = """
            public sealed class Drivers : Component
            {
                private Rask.Core.Forms.EditContext? _form;
                private ElementRef? _name;
                private string _title = "";
            }
            """;

        var diagnostics = await Analyze(source, "auto");

        Assert.Equal(["_form", "_name"], Found(diagnostics, "RASK336").Select(static f => f.Flagged));
    }

    // TODO(ci/wire-shapes): a tuple of wire-capable members gets a wire shape there — flip this to Assert.Empty once both are on main.
    [Fact]
    public async Task A_tuple_field_is_still_RASK336_under_auto_until_tuples_travel()
    {
        var source = """
            public sealed class Stands : Component
            {
                private (int Stand, string Name) _picked;
            }
            """;

        var diagnostics = await Analyze(source, "auto");

        Assert.Equal(["_picked"], Found(diagnostics, "RASK336").Select(static f => f.Flagged));
    }

    [Fact]
    public async Task A_read_only_field_built_only_from_constructor_parameters_is_no_RASK336()
    {
        var source = """
            public sealed class Shippings(StandBoard board) : Component
            {
                private readonly IShippingRows _rows = new ShippingRows(board);
            }

            public sealed class Invoices : Component
            {
                private readonly IShippingRows _rows;

                public Invoices(StandBoard board)
                {
                    _rows = new ShippingRows(board);
                }
            }

            public sealed class Returns : Component
            {
                private readonly IShippingRows _rows;

                public Returns(StandBoard board) => _rows = new ShippingRows(board);
            }
            """;

        var diagnostics = await Analyze(source, "auto");

        Assert.Empty(Found(diagnostics, "RASK336"));
    }

    [Fact]
    public async Task A_field_built_from_anything_but_constructor_parameters_stays_RASK336()
    {
        var source = """
            public sealed class Shippings(StandBoard board) : Component
            {
                private readonly IShippingRows _none = new ShippingRows(null);
                private IShippingRows _settable = new ShippingRows(board);
                private readonly IShippingRows _fromLocal;
                private readonly IShippingRows _fromState;
                private readonly IShippingRows _twice = new ShippingRows(board);
                private readonly StandBoard? _board = board;

                public Shippings(StandBoard given, int stand) : this(given)
                {
                    var copy = given;
                    _fromLocal = new ShippingRows(copy);
                    _fromState = new ShippingRows(_board);
                    _twice = new ShippingRows(null);
                }
            }
            """;

        var diagnostics = await Analyze(source, "auto");

        Assert.Equal(["_none", "_settable", "_fromLocal", "_fromState", "_twice"], Found(diagnostics, "RASK336").Select(static f => f.Flagged));
    }
}
