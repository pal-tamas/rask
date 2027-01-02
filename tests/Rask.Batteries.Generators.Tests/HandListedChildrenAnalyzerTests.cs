using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK193: an aggregate's children held by hand, where one HasMany&lt;X&gt; says the same.</summary>
public class HandListedChildrenAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string members, string owner = "Aggregate<Guid>") =>
        ModelStateAnalyzerHarness.RunAsync(new HandListedChildrenAnalyzer(), $$"""
            using System;
            using System.Collections.Generic;
            using System.Collections.ObjectModel;
            using Rask.Data;
            namespace Armory;
            public sealed class Shelf : Entity<Guid>;
            public sealed class Gallery : Aggregate<Guid>;
            public sealed class Rack : {{owner}}
            {
                {{members}}
            }
            """);

    [Theory]
    [InlineData("private readonly List<Shelf> _shelves = []; public IReadOnlyList<Shelf> Shelves => _shelves;")]
    [InlineData("private readonly List<Shelf> _shelves = []; public IReadOnlyCollection<Shelf> Shelves => _shelves.AsReadOnly();")]
    [InlineData("private readonly List<Shelf> _shelves = []; public IEnumerable<Shelf> Shelves { get { return _shelves; } }")]
    [InlineData("public List<Shelf> Shelves { get; private set; } = [];")]
    [InlineData("public ICollection<Shelf> Shelves { get; } = new List<Shelf>();")]
    [InlineData("public IList<Shelf> Shelves { get; } = [];")]
    [InlineData("public HashSet<Shelf> Shelves { get; } = [];")]
    [InlineData("public Collection<Shelf> Shelves { get; } = [];")]
    public async Task A_child_list_held_by_hand_on_an_aggregate_is_RASK193(string members)
    {
        var diagnostics = await Run(members);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK193", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains("'Rack.Shelves' holds its 'Shelf' children by hand — declare 'public HasMany<Shelf> Shelves { get; } = [];'",
            diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public HasMany<Shelf> Shelves { get; } = [];")]
    [InlineData("private readonly List<Gallery> _galleries = []; public IReadOnlyList<Gallery> Galleries => _galleries;")]
    [InlineData("public IReadOnlyList<Shelf> Shelves { get; } = [];")]
    [InlineData("public ReadOnlyCollection<Shelf> Shelves { get; } = new([]);")]
    [InlineData("private readonly List<string> _names = []; public IReadOnlyList<string> Names => _names;")]
    public async Task A_HasMany_a_list_of_other_aggregates_and_lists_of_no_children_are_not_RASK193(string members)
    {
        var diagnostics = await Run(members);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_child_entity_holding_a_list_of_its_own_is_not_RASK193()
    {
        var diagnostics = await Run("private readonly List<Shelf> _shelves = []; public IReadOnlyList<Shelf> Shelves => _shelves;", "Entity<Guid>");

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_refused_a_child_list_held_by_hand()
    {
        var strict = StrictConfig.Severity("RASK193");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new HandListedChildrenAnalyzer(),
            """
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Armory;
            public sealed class Shelf : Entity<Guid>;
            public sealed class Rack : Aggregate<Guid>
            {
                public List<Shelf> Shelves { get; private set; } = [];
            }
            """,
            options => options.WithSpecificDiagnosticOptions([new("RASK193", strict)]));

        Assert.Equal(ReportDiagnostic.Error, strict);
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics).Severity);
    }
}
