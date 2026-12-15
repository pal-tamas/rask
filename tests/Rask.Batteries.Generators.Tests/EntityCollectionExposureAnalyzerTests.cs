using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK085: an entity exposes a mutable collection of other entities.</summary>
public class EntityCollectionExposureAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string members) =>
        ModelStateAnalyzerHarness.RunAsync(new EntityCollectionExposureAnalyzer(), $$"""
            using System;
            using System.Collections.Generic;
            using System.Collections.Immutable;
            using System.Collections.ObjectModel;
            using Rask.Data;
            namespace Shop;
            public sealed class OrderLine : Aggregate<Guid> {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                public new void Delete() => base.Delete();
            }
            public sealed record Money(decimal Amount, string Currency);
            public sealed class Order : Aggregate<Guid>
            {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                {{members}}

                public new void Delete() => base.Delete();
            }
            """);

    [Theory]
    [InlineData("public List<OrderLine> Lines { get; private set; } = new();", "List<OrderLine>")]
    [InlineData("public IList<OrderLine> Lines { get; private set; } = [];", "IList<OrderLine>")]
    [InlineData("public ICollection<OrderLine> Lines { get; private set; } = [];", "ICollection<OrderLine>")]
    [InlineData("public HashSet<OrderLine> Lines { get; } = [];", "HashSet<OrderLine>")]
    [InlineData("public ISet<OrderLine> Lines { get; } = new HashSet<OrderLine>();", "ISet<OrderLine>")]
    [InlineData("public Collection<OrderLine> Lines { get; } = [];", "Collection<OrderLine>")]
    public async Task A_mutable_collection_of_entities_is_reported_at_its_type(string member, string type)
    {
        var diagnostic = Assert.Single(await Run(member));

        Assert.Equal("RASK085", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(type, diagnostic.Flagged());
        Assert.Contains($"'Order.Lines' exposes a mutable '{type}' of 'OrderLine'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'IReadOnlyCollection<OrderLine>'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("private readonly List<OrderLine> _lines = []; public IReadOnlyCollection<OrderLine> Lines => _lines;")]
    [InlineData("private readonly List<OrderLine> _lines = []; public IReadOnlyList<OrderLine> Lines => _lines;")]
    [InlineData("private readonly List<OrderLine> _lines = []; public IEnumerable<OrderLine> Lines => _lines;")]
    [InlineData("public ReadOnlyCollection<OrderLine> Lines { get; } = new([]);")]
    [InlineData("public ImmutableList<OrderLine> Lines { get; } = [];")]
    [InlineData("public HasMany<OrderLine> Lines { get; } = [];")]
    public async Task A_read_only_exposure_is_not_reported(string member) =>
        Assert.Empty(await Run(member));

    // An aggregate's own children are RASK193's, which asks for one HasMany<X>: the field and view RASK085's fix writes
    // is the shape RASK193 reports, so the two must never both speak.
    private const string Children = """
        using System;
        using System.Collections.Generic;
        using System.Collections.ObjectModel;
        using Rask.Data;
        namespace Shop;
        public sealed class OrderLine : Entity<Guid> { }
        public sealed class Order : Aggregate<Guid>
        {
            MEMBER
        }
        """;

    [Theory]
    [InlineData("public List<OrderLine> Lines { get; private set; } = [];")]
    [InlineData("public ICollection<OrderLine> Lines { get; } = [];")]
    [InlineData("public IList<OrderLine> Lines { get; } = [];")]
    [InlineData("public HashSet<OrderLine> Lines { get; } = [];")]
    [InlineData("public Collection<OrderLine> Lines { get; } = [];")]
    [InlineData("public LineList Lines { get; } = []; public sealed class LineList : List<OrderLine>;")]
    public async Task An_aggregates_own_children_are_left_to_RASK193_and_reported_once(string member)
    {
        var source = Children.Replace("MEMBER", member, StringComparison.Ordinal);

        var exposure = await ModelStateAnalyzerHarness.RunAsync(new EntityCollectionExposureAnalyzer(), source);
        var handListed = await ModelStateAnalyzerHarness.RunAsync(new HandListedChildrenAnalyzer(), source);

        Assert.Empty(exposure);
        Assert.Equal("RASK193", Assert.Single(handListed).Id);
    }

    [Fact]
    public async Task A_child_entitys_own_list_is_still_RASK085()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Shop;
            public sealed class Part : Entity<Guid> { }
            public sealed class OrderLine : Entity<Guid> { public List<Part> Parts { get; } = []; }
            public sealed class Order : Aggregate<Guid> { public HasMany<OrderLine> Lines { get; } = []; }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new EntityCollectionExposureAnalyzer(), source);

        Assert.Equal("RASK085", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task A_list_of_strings_on_an_entity_is_not_reported() =>
        Assert.Empty(await Run("public List<string> Tags { get; private set; } = [];"));

    [Fact]
    public async Task A_list_of_value_objects_on_an_entity_is_not_reported() =>
        Assert.Empty(await Run("public List<Money> Payments { get; private set; } = [];"));

    [Fact]
    public async Task A_non_public_collection_is_not_reported() =>
        Assert.Empty(await Run("""
            internal List<OrderLine> Lines { get; } = [];
            private List<OrderLine> Others { get; } = [];
            """));

    [Fact]
    public async Task A_single_entity_navigation_is_not_reported() =>
        Assert.Empty(await Run("public OrderLine? First { get; private set; }"));

    [Fact]
    public async Task A_collection_on_a_type_that_is_not_an_entity_is_not_reported() =>
        Assert.Empty(await ModelStateAnalyzerHarness.RunAsync(new EntityCollectionExposureAnalyzer(), """
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Shop;
            public sealed class OrderLine : Aggregate<Guid> {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                public new void Delete() => base.Delete();
            }
            public sealed class OrderForm { public List<OrderLine> Lines { get; set; } = []; }
            """));

    [Fact]
    public async Task A_collection_on_an_abstract_entity_base_is_reported()
    {
        var diagnostic = Assert.Single(await ModelStateAnalyzerHarness.RunAsync(new EntityCollectionExposureAnalyzer(), """
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Shop;
            public sealed class Note : Aggregate<Guid> {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                public new void Delete() => base.Delete();
            }
            public abstract class Annotated : Aggregate<Guid> { public global::Rask.Values.Timestamp CreatedAt { get; } public global::Rask.Values.Timestamp UpdatedAt { get; } public List<Note> Notes { get; } = [];

                public new void Delete() => base.Delete();
            }
            public sealed class Order : Annotated { }
            """));

        Assert.Contains("'Annotated.Notes'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }
}
