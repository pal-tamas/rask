using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK365: a stamp declared with a setter is a suggestion.</summary>
public class StampSetterAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new StampSetterAnalyzer(), source);

    [Fact]
    public async Task A_stamp_with_a_setter_is_a_suggestion_and_a_get_only_one_at_any_accessibility_is_not()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Moment CreatedAt { get; private set; }
                public Moment UpdatedAt { get; }
            }
            public class Line : Entity<Guid>
            {
                protected Moment CreatedAt { get; }
                private Moment UpdatedAt { get; }
            }
            """;

        var diagnostics = await Run(source);

        var suggestion = Assert.Single(diagnostics);
        Assert.Equal(("RASK365", DiagnosticSeverity.Info, "private set;"), (suggestion.Id, suggestion.Severity, suggestion.Flagged()));
    }

    [Fact]
    public async Task A_get_only_stamp_cannot_be_assigned_by_the_app()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>
            {
                public Moment CreatedAt { get; }
                public void Backdate(Moment at) => CreatedAt = at;
            }
            """;

        var compilation = ModelStateAnalyzerHarness.Compile(source, unbound: "CS0200");

        Assert.Contains(compilation.GetDiagnostics(TestContext.Current.CancellationToken), static d => d.Id == "CS0200");
    }
}
