using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK365: a retired storage marker is an error, matched by the name written (the interface is gone, CS0246 beside it;
///     IInfrastructure is Rask's internal one, CS0122) — and a stamp declared with a setter is a suggestion.
/// </summary>
public class RetiredStorageMarkerAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string source) =>
        ModelStateAnalyzerHarness.RunAsync(new RetiredStorageMarkerAnalyzer(), source, unbound: ["CS0246", "CS0234", "CS0122"]);

    [Theory]
    [InlineData("IVersioned", "every aggregate has a Version")]
    [InlineData("IHasTimestamps", "declare 'public Moment CreatedAt { get; }' and 'public Moment UpdatedAt { get; }'")]
    [InlineData("IHasCreatedAt", "declare 'public Moment CreatedAt { get; }'")]
    [InlineData("IHasUpdatedAt", "declare 'public Moment UpdatedAt { get; }'")]
    [InlineData("Rask.Data.IVersioned", "every aggregate has a Version")]
    public async Task A_retired_marker_on_an_aggregate_is_an_error_that_says_what_replaces_it(string marker, string says)
    {
        var source = $$"""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Supply : Aggregate<Guid>, {{marker}}
            {
            }
            """;

        var diagnostics = await Run(source);

        var error = Assert.Single(diagnostics);
        Assert.Equal(("RASK365", DiagnosticSeverity.Error), (error.Id, error.Severity));
        Assert.Equal(marker, error.Flagged());
        Assert.Contains(says, error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task IInfrastructure_on_an_app_s_table_is_an_error_that_says_plumbing_is_no_aggregate()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Note : Aggregate<Guid>, IInfrastructure
            {
            }
            """;

        var diagnostics = await Run(source);

        var error = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("a table of the app's that is truly plumbing is not an aggregate", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_s_own_interface_of_a_retired_name_is_left_alone()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public interface IVersioned;
            public sealed class Supply : Aggregate<Guid>, IVersioned
            {
            }
            """;

        var diagnostics = await Run(source);

        Assert.Empty(diagnostics);
    }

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
