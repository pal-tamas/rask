using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK212: an event carries an id and small facts, never an aggregate or an entity.</summary>
public class EventPayloadAnalyzerTests
{
    private const string Source = """
        using System.Collections.Generic;
        using Rask.Cqrs;
        using Rask.Data;
        namespace Shop;
        public sealed class Order : Aggregate<int>
        {
            private Order() { }
            public IReadOnlyList<Line> Lines { get; } = [];
        }
        public sealed class Line : Entity<int>
        {
            private Line() { }
        }
        public sealed record OrderPlaced(Order Order) : IEvent;
        public sealed record LinesAdded(int Order, IReadOnlyList<Line> Lines) : IEvent;
        public sealed record OrderShipped(int Order, string Carrier) : IEvent;
        public sealed record NotAnEvent(Order Order);
        """;

    [Fact]
    public async Task An_event_carrying_an_aggregate_or_its_entities_is_a_RASK212_warning()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new EventPayloadAnalyzer(), Source);

        var flagged = diagnostics.Select(static d => d.Flagged()).ToList();

        Assert.Equal(["Order", "Lines"], flagged);
        Assert.All(diagnostics, static d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
        Assert.Equal(
            "'OrderPlaced.Order' is the aggregate 'Order' — an event carries its id and the small facts a handler needs, not the aggregate",
            diagnostics[0].GetMessage());
        Assert.Contains("is the entity 'Line'", diagnostics[1].GetMessage(), StringComparison.Ordinal);
    }
}
