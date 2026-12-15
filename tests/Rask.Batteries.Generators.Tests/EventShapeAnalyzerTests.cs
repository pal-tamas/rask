using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK206, RASK204, RASK205 and RASK208: the one subscription shape, held.</summary>
public class EventShapeAnalyzerTests
{
    private const string Fuel = """
        using System.Threading.Tasks;
        using Rask.Cqrs;
        using Rask.Data;
        namespace Fuel;

        public sealed record ChipsChanged(int Tank) : IEvent;

        public sealed class Tank : Aggregate<int>
        {
            public void Refill() { }
        }

        MEMBER
        """;

    // CS0246: IBroadcasts is gone from Rask.Data, so a snippet that still says it binds it to nothing — as an app's would.
    private static async Task<IReadOnlyList<string>> Ids(string member)
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Fuel.Replace("MEMBER", member, StringComparison.Ordinal), unbound: "CS0246");

        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new EventShapeAnalyzer()))
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        return [.. diagnostics.Select(static d => d.Id)];
    }

    [Fact]
    public async Task A_handler_that_changes_an_aggregate_it_loaded_is_refused()
    {
        var ids = await Ids("""
            public static class Refills
            {
                static Task On(ChipsChanged e, Tank tank)
                {
                    tank.Refill();
                    return Task.CompletedTask;
                }
            }
            """);

        Assert.Equal(["RASK205"], ids);
    }

    [Fact]
    public async Task A_step_ForEach_runs_on_the_aggregate_it_loaded_is_let_through()
    {
        var ids = await Ids("""
            public static class TankReadAccess
            {
                public static Task ForEach(this ModelQuery<Tank> query, System.Action<Tank> each) => Task.CompletedTask;
            }

            public static class Refills
            {
                static Task On(ChipsChanged e, ModelQuery<Tank> tanks) => tanks.ForEach(t => t.Refill());
            }

            public static class RefillsAsync
            {
                static Task On(ChipsChanged e, AggregatePages<Tank> tanks) => tanks.ForEach(t =>
                {
                    t.Refill();
                    return Task.CompletedTask;
                });
            }
            """);

        Assert.Empty(ids);
    }

    [Fact]
    public async Task A_held_aggregate_changed_inside_a_ForEach_or_another_lambda_is_still_refused()
    {
        var ids = await Ids("""
            public static class Refills
            {
                static Task On(ChipsChanged e, Tank tank, AggregatePages<Tank> tanks) => tanks.ForEach(t => tank.Refill());
            }

            public static class RefillsByHand
            {
                static Task On(ChipsChanged e, Tank tank)
                {
                    System.Action<Tank> refill = t => t.Refill();
                    refill(tank);
                    return Task.CompletedTask;
                }
            }
            """);

        Assert.Equal(["RASK205", "RASK205"], ids);
    }

    [Fact]
    public async Task A_retired_handler_class_and_IBroadcasts_are_named()
    {
        var ids = await Ids("""
            public sealed class Refill : IDurableHandler<ChipsChanged>
            {
                public Task Handle(ChipsChanged e) => Task.CompletedTask;
            }

            public sealed class Pump : Aggregate<int>, IBroadcasts
            {
                private void OnDelete() { }
            }
            """);

        Assert.Equal(["RASK204", "RASK206", "RASK208"], ids.Order(StringComparer.Ordinal));
    }
}
