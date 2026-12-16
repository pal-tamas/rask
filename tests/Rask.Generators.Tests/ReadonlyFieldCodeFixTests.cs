using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK336 quick-fix: a component field built only from constructor parameters, and assigned nowhere else, becomes
///     <c>readonly</c> — which the in-place switch builds again, so RASK336 no longer asks about it.
/// </summary>
public class ReadonlyFieldCodeFixTests
{
    // Rask.Core's component written by hand, a service the component is handed, and rows it builds from it: an interface has no
    // wire shape, so only being built from the constructor carries it.
    private const string Surface = """
        namespace Rask.Core
        {
            public abstract class Component
            {
                protected virtual Component? Render() => this;
            }
        }

        namespace Fleet
        {
            using Rask.Core;

            public sealed class PumpBoard { }

            public interface IRefundRows
            {
                int Count { get; }
            }

            public sealed class RefundRows(PumpBoard? board) : IRefundRows
            {
                public int Count => board is null ? 0 : 1;
            }

            COMPONENT
        }
        """;

    private static readonly Dictionary<string, string> Auto = new(StringComparer.Ordinal)
    {
        ["build_property.RaskRender"] = "auto",
    };

    private static string Source(string component) => Surface.Replace("COMPONENT", component, StringComparison.Ordinal);

    private static Task<string> Fix(string component) =>
        CodeFixHarness.ApplyAnalyzerFixUnderAsync(new BrowserReadinessAnalyzer(), new ReadonlyFieldCodeFixProvider(), "RASK336", Source(component), Auto);

    private static Task<bool> Offered(string component) =>
        CodeFixHarness.IsAnalyzerFixOfferedUnderAsync(new BrowserReadinessAnalyzer(), new ReadonlyFieldCodeFixProvider(), "RASK336", Source(component), Auto);

    [Fact]
    public async Task A_field_initialized_from_a_primary_constructor_parameter_becomes_readonly()
    {
        var component = """
            public sealed class Refunds(PumpBoard board) : Component
            {
                private IRefundRows _rows = new RefundRows(board);
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("private readonly IRefundRows _rows = new RefundRows(board);", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_field_assigned_in_a_constructor_written_out_becomes_readonly()
    {
        var component = """
            public sealed class Refunds : Component
            {
                private IRefundRows _rows;

                public Refunds(PumpBoard board) => _rows = new RefundRows(board);
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("private readonly IRefundRows _rows;", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_field_with_no_modifier_gains_readonly_before_its_type()
    {
        var component = """
            public sealed class Refunds(PumpBoard board) : Component
            {
                IRefundRows _rows = new RefundRows(board);
            }
            """;

        var fixed_ = await Fix(component);

        Assert.Contains("readonly IRefundRows _rows = new RefundRows(board);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("readonlyIRefundRows", fixed_, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public void Reset() => _rows = new RefundRows(null);")]
    [InlineData("public void Swap(ref IRefundRows other) => System.Threading.Interlocked.Exchange(ref _rows, other);")]
    [InlineData("public void Pair(IRefundRows a, int n) { int m; (_rows, m) = (a, n); }")]
    [InlineData("public void Reset() => this._rows = new RefundRows(null);")]
    public async Task A_field_assigned_outside_the_constructor_keeps_its_diagnostic_but_is_offered_no_fix(string member)
    {
        var component = $$"""
            public sealed class Refunds(PumpBoard board) : Component
            {
                private IRefundRows _rows = new RefundRows(board);

                {{member}}
            }
            """;

        // Offered() asserts the RASK336 is reported first: the diagnostic stays, only the fix is withheld.
        var offered = await Offered(component);

        Assert.False(offered);
    }

    [Fact]
    public async Task A_field_assigned_in_a_lambda_inside_the_constructor_is_offered_no_fix()
    {
        var component = """
            public sealed class Refunds : Component
            {
                private IRefundRows _rows;
                private readonly System.Action _reset;

                public Refunds(PumpBoard board)
                {
                    _rows = new RefundRows(board);
                    _reset = () => _rows = new RefundRows(board);
                }
            }
            """;

        var offered = await Offered(component);

        Assert.False(offered);
    }

    [Theory]
    [InlineData("private IRefundRows _rows = new RefundRows(null);")]
    [InlineData("private IRefundRows _rows = new RefundRows(board), _more = new RefundRows(board);")]
    [InlineData("private volatile IRefundRows _rows = new RefundRows(board);")]
    public async Task A_field_readonly_would_not_carry_or_cannot_take_is_offered_no_fix(string field)
    {
        var component = $$"""
            public sealed class Refunds(PumpBoard board) : Component
            {
                {{field}}
            }
            """;

        var offered = await Offered(component);

        Assert.False(offered);
    }
}
