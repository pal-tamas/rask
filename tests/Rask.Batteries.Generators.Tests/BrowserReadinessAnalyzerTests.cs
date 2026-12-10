using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The browser-readiness rules (RASK331–RASK337): what in a component cannot move to the browser as written. An Info while
///     <c>&lt;RaskRender&gt;</c> is server or absent, an Error under wasm, auto and static — and RASK331 an Error on every host.
/// </summary>
public class BrowserReadinessAnalyzerTests
{
    // What the rules know by name beyond the query surface: Current.Service, a form seed with a generated For, an aggregate's
    // editor, a DbContext, a server-only service (it holds a socket) and a plain one.
    private const string Surface = """
        namespace Rask
        {
            public static class Current
            {
                public static T Service<T>() where T : notnull => default!;
            }

            public sealed class UiAggregateEditor<T> { }
        }

        namespace Rask.Core
        {
            public sealed class RaskSeed_Form { }
        }

        namespace Fleet
        {
            using System;
            using System.Threading;
            using System.Threading.Tasks;
            using Microsoft.EntityFrameworkCore;

            public sealed class FleetDb(DbContextOptions<FleetDb> options) : DbContext(options);

            public sealed class PumpTalk(System.Net.Sockets.TcpClient client)
            {
                public Task<int> AtPump(int pump, string text) => Task.FromResult(pump);
                public Task Ask(int pump, Func<string, bool> answered) => Task.CompletedTask;
            }

            public interface IRefundRows
            {
                int Count { get; }
            }

            public static class Seeds
            {
                public static Rask.Core.RaskSeed_Form Form => new();
            }

            public static class DriverForms
            {
                public static object For(this Rask.Core.RaskSeed_Form form, Func<int, string, CancellationToken, Task> operation, int id) => operation;
            }

            public static class DriverEditors
            {
                extension(Driver)
                {
                    public static Rask.UiAggregateEditor<Driver> Editor() => null!;
                }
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
            public sealed class Pumps(IDbContextFactory<FleetDb> contexts, FleetDb db, PumpBoard board) : Component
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
    [InlineData("static", DiagnosticSeverity.Error)]
    public async Task Current_Service_of_a_server_only_service_is_RASK332_as_loud_as_the_render_mode_says(string? render, DiagnosticSeverity severity)
    {
        var source = """
            public sealed class Pumps : Component
            {
                public Task Ping() => Current.Service<PumpTalk>().AtPump(1, "ping");

                public int Seen() => Current.Service<PumpBoard>().Statuses().Count;
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Equal([("Current.Service<PumpTalk>()", severity)], Found(diagnostics, "RASK332"));
        Assert.Equal("PumpTalk", Assert.Single(diagnostics, static d => d.Id == "RASK332").Properties[BrowserReadinessAnalyzer.ServiceProperty]);
    }

    [Theory]
    [InlineData(null, DiagnosticSeverity.Info)]
    [InlineData("static", DiagnosticSeverity.Error)]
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
            public sealed class Refunds(PumpTalk talk) : Component
            {
                public Func<Task> Row(IRefundRows rows, int pump) => async () => await talk.AtPump(pump, rows.Count.ToString());
            }
            """;

        var diagnostics = await Analyze(source, render);

        Assert.Equal([("rows", severity)], Found(diagnostics, "RASK334"));
        Assert.Contains("'rows' (IRefundRows)", Assert.Single(diagnostics, static d => d.Id == "RASK334").GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, DiagnosticSeverity.Info)]
    [InlineData("auto", DiagnosticSeverity.Error)]
    public async Task A_frozen_lambda_taking_along_a_delegate_is_RASK335_and_a_local_it_changes_is_not(string? render, DiagnosticSeverity severity)
    {
        var source = """
            public sealed class Pumps(PumpTalk talk) : Component
            {
                public Func<Task> Admin(int pump, Func<string, bool> answered)
                {
                    var asked = 0;
                    return async () =>
                    {
                        asked++;
                        await talk.Ask(pump, answered);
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
            public sealed class Pumps(PumpBoard board) : Component
            {
                public Func<bool> Local(Func<string, bool> answered, IRefundRows rows) => () => answered(rows.Count.ToString());

                public int Counted(IRefundRows rows) => new[] { 1, 2 }.Select(p => board.Statuses().Count + rows.Count).Sum();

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
            public sealed class Refunds(PumpBoard board) : Component
            {
                private IRefundRows? _rows;
                private Task<int>? _loading;
                private System.Collections.Generic.Dictionary<int, string> _byPump = new();
                private System.Collections.Generic.List<int> _open = [];
                private string? _search;
                private readonly PumpBoard _board = board;
                private Query<int>? _count;
            }
            """;

        var diagnostics = await Analyze(source, render);

        var found = Found(diagnostics, "RASK336").ToList();
        Assert.Equal(count, found.Count);
        Assert.All(found, static f => Assert.Equal(DiagnosticSeverity.Error, f.Severity));
        if (count > 0)
        {
            Assert.Equal(["_rows", "_loading", "_byPump"], found.Select(static f => f.Flagged));
        }
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData("server", 0)]
    [InlineData("wasm", 2)]
    [InlineData("static", 2)]
    public async Task Form_For_and_an_aggregates_Editor_are_RASK337_outside_server(string? render, int count)
    {
        var source = """
            public sealed class Drivers : Component
            {
                public object Rename(int id) => Seeds.Form.For((driver, name, cancellation) => Task.CompletedTask, id);

                public object Edit() => Driver.Editor();
            }
            """;

        var diagnostics = await Analyze(source, render);

        var found = Found(diagnostics, "RASK337").ToList();
        Assert.Equal(count, found.Count);
        Assert.All(found, static f => Assert.Equal(DiagnosticSeverity.Error, f.Severity));
    }

    [Fact]
    public async Task Code_outside_a_component_is_not_asked()
    {
        var source = """
            public sealed class Loader(IServiceProvider services, IDbContextFactory<FleetDb> contexts)
            {
                public Task Ping() => Current.Service<PumpTalk>().AtPump(1, "ping");
            }
            """;

        var diagnostics = await Analyze(source, "wasm");

        Assert.Empty(diagnostics);
    }
}
