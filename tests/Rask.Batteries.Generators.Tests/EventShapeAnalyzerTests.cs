using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK206, RASK204 and RASK205: the one subscription shape, held.</summary>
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

    private static async Task<IReadOnlyList<string>> Ids(string member)
    {
        var compilation = ModelStateAnalyzerHarness.Compile(Fuel.Replace("MEMBER", member, StringComparison.Ordinal));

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
    public async Task A_retired_handler_class_and_OnDelete_are_named()
    {
        var ids = await Ids("""
            public sealed class Refill : IEventHandler<ChipsChanged>
            {
                public Task Handle(ChipsChanged e) => Task.CompletedTask;
            }

            public sealed class Pump : Aggregate<int>
            {
                private void OnDelete() { }
            }
            """);

        Assert.Equal(["RASK204", "RASK206"], ids.Order(StringComparer.Ordinal));
    }
}
