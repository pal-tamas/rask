using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK332 quick-fix: <c>Current.Service&lt;T&gt;()</c> of a server-only service in a component becomes a parameter of the
///     component's primary constructor.
/// </summary>
public class ServiceParameterCodeFixTests
{
    // Rask.Core's component and Rask's Current, written by hand, and a service that only runs on the server: it holds a socket.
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
            public abstract class Component
            {
                protected virtual Component? Render() => this;
            }
        }

        namespace Fleet
        {
            using System.Threading.Tasks;
            using Rask;
            using Rask.Core;

            public sealed class PumpTalk(System.Net.Sockets.TcpClient client)
            {
                public Task AtPump(int pump) => Task.CompletedTask;

                public int Lines() => 0;
            }

            public sealed class PumpBoard { }

            public interface IPumpLines
            {
                System.Net.Sockets.TcpClient Client { get; }
            }

            public sealed class FleetDb(Microsoft.EntityFrameworkCore.DbContextOptions<FleetDb> options) : Microsoft.EntityFrameworkCore.DbContext(options);

            COMPONENT
        }
        """;

    private static string Source(string component) => Surface.Replace("COMPONENT", component, StringComparison.Ordinal);

    private static Task<bool> Offered(string component) =>
        CodeFixHarness.IsAnalyzerFixOfferedAsync(new BrowserReadinessAnalyzer(), new ServiceParameterCodeFixProvider(), "RASK332", Source(component));

    private static Task<string> Fix(string component) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new BrowserReadinessAnalyzer(), new ServiceParameterCodeFixProvider(), "RASK332", Source(component));

    [Fact]
    public async Task A_component_without_a_constructor_gains_a_primary_one_taking_the_service()
    {
        var component = """
            public sealed class Pumps : Component
            {
                public int Count() => Current.Service<PumpTalk>().Lines();
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("public sealed class Pumps(PumpTalk pumpTalk) : Component", fixed_, StringComparison.Ordinal);
        Assert.Contains("public int Count() => pumpTalk.Lines();", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_primary_constructor_gains_the_service_after_what_it_takes()
    {
        var component = """
            public sealed class Pumps(PumpBoard board) : Component
            {
                public int Count() => Current.Service<PumpTalk>().Lines();
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("public sealed class Pumps(PumpBoard board, PumpTalk pumpTalk) : Component", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> pumpTalk.Lines();", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_service_the_component_already_takes_is_used_as_it_is_named()
    {
        var component = """
            public sealed class Pumps(PumpTalk talk) : Component
            {
                public int Count() => Current.Service<PumpTalk>().Lines();
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("public sealed class Pumps(PumpTalk talk) : Component", fixed_, StringComparison.Ordinal);
        Assert.Contains("=> talk.Lines();", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_component_with_a_constructor_written_out_is_offered_no_fix()
    {
        var component = """
            public sealed class Pumps : Component
            {
                private readonly PumpBoard _board;

                public Pumps(PumpBoard board) => _board = board;

                public int Count() => Current.Service<PumpTalk>().Lines();
            }
            """;

        var offered = await Offered(component);

        Assert.False(offered);
    }

    [Fact]
    public async Task An_interface_loses_its_I_and_a_name_taken_by_a_member_gets_a_number()
    {
        var component = """
            public sealed class Pumps : Component
            {
                private int pumpLines;

                public int Count() => pumpLines + Current.Service<IPumpLines>().Client.Available;
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("public sealed class Pumps(IPumpLines pumpLines2) : Component", fixed_, StringComparison.Ordinal);
        Assert.Contains("pumpLines + pumpLines2.Client.Available", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_DbContext_is_offered_no_fix_since_a_component_is_never_handed_one()
    {
        var component = """
            public sealed class Pumps : Component
            {
                public int Open() => Current.Service<FleetDb>().GetHashCode();
            }
            """;

        var offered = await Offered(component);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_primary_constructor_in_another_part_of_the_class_is_offered_no_fix()
    {
        var component = """
            public sealed partial class Pumps(PumpBoard board) : Component;

            public sealed partial class Pumps
            {
                public int Count() => Current.Service<PumpTalk>().Lines();
            }
            """;

        var offered = await Offered(component);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_generic_component_gains_its_constructor_after_the_type_parameters()
    {
        var component = """
            public sealed class Pumps<TRow> : Component where TRow : class
            {
                public int Count() => Current.Service<PumpTalk>().Lines();
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("public sealed class Pumps<TRow>(PumpTalk pumpTalk) : Component where TRow : class", fixed_, StringComparison.Ordinal);
        Assert.Contains("public int Count() => pumpTalk.Lines();", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_parameter_list_over_several_lines_gains_the_service_at_its_end()
    {
        var component = """
            public sealed class Pumps(
                PumpBoard board,
                IPumpLines lines) : Component
            {
                public int Count() => Current.Service<PumpTalk>().Lines();
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("IPumpLines lines, PumpTalk pumpTalk) : Component", fixed_, StringComparison.Ordinal);
        Assert.Contains("PumpBoard board,", fixed_, StringComparison.Ordinal);
        Assert.Contains("public int Count() => pumpTalk.Lines();", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public Task Ping() => Current.Service<PumpTalk>().AtPump(1);")]
    [InlineData("public async Task Ping() => await Current.Service<PumpTalk>().AtPump(1);")]
    [InlineData("public async void Ping() => await Current.Service<PumpTalk>().AtPump(1);")]
    [InlineData("public System.Func<int> Counter() => () => Current.Service<PumpTalk>().Lines();")]
    [InlineData("public int Count() { return Lines(); int Lines() => Current.Service<PumpTalk>().Lines(); }")]
    public async Task A_call_that_runs_per_event_keeps_its_diagnostic_but_is_offered_no_fix(string member)
    {
        var component = $$"""
            public sealed class Pumps : Component
            {
                {{member}}
            }
            """;

        // Offered() asserts the RASK332 is reported first: the diagnostic stays, only the fix is withheld.
        var offered = await Offered(component);

        Assert.False(offered);
    }
}
