namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>order.Lines[lineId]</c> is the type system's rule, not an analyzer's: it compiles for the child's own id type
///     and for nothing else — not a place, not another key.
/// </summary>
public class HasManyLookupCompileTests
{
    private static IReadOnlyList<Microsoft.CodeAnalysis.Diagnostic> Errors(string body) =>
        ModelStateAnalyzerHarness.CompileErrors($$"""
            using System;
            using Rask.Data;
            namespace Shop;
            public readonly record struct LineId(Guid Value);
            public sealed class Line : Entity<LineId>;
            public sealed class Order : Aggregate<Guid>
            {
                public HasMany<Line> Lines { get; } = [];
                {{body}}
            }
            """);

    [Fact]
    public void A_typed_id_a_find_and_a_place_compile()
    {
        var body = """
            public Line ById(LineId lineId) => Lines[lineId];
            public Line? Ask(LineId lineId) => Lines.Find(lineId);
            public Line First() => Lines.At(0);
            """;

        var errors = Errors(body);

        Assert.Empty(errors);
    }

    [Fact]
    public void A_place_in_the_indexer_does_not_compile()
    {
        var body = "public Line Fifth() => Lines[5];";

        var error = Assert.Single(Errors(body));

        Assert.Equal("CS0021", error.Id);
    }

    [Fact]
    public void A_plain_guid_for_a_typed_id_child_does_not_compile()
    {
        var body = "public Line ByKey(Guid key) => Lines[key];";

        var error = Assert.Single(Errors(body));

        Assert.Equal("CS0021", error.Id);
    }
}
