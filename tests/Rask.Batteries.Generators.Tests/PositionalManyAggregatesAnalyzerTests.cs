using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK227: a second argument of <c>b.Operation</c> given in place — once the roles — must be named.</summary>
public sealed class PositionalManyAggregatesAnalyzerTests
{
    private static async Task<IReadOnlyList<string>> Ids(string configure)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new PositionalManyAggregatesAnalyzer(), $$"""
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Shop;
            public static class Roles { public const string Admin = "Admin"; }
            public sealed class Shelf : Aggregate<Guid>
            {
                private Shelf() { }
                public string Name { get; private set; } = "";
                public void Empty() => Name = "";
                private static Shelf Create(string name) => new() { Name = name };
                public static void Configure(EntityTypeBuilder<Shelf> b)
                {
                    {{configure}}
                }
            }
            """);

        return [.. diagnostics.Select(static d => d.Id)];
    }

    [Theory]
    [InlineData("b.Operation(s => s.Empty, Roles.Admin);")]
    [InlineData("b.Operation(nameof(Create), Roles.Admin);")]
    [InlineData("b.Operation(s => s.Empty, \"A reason\");")]
    public async Task A_second_argument_given_in_place_is_refused(string configure)
    {
        Assert.Equal(["RASK227"], await Ids(configure));
    }

    [Theory]
    [InlineData("b.Operation(s => s.Empty, manyAggregates: \"A reason\");")]
    [InlineData("b.Operation(nameof(Create), manyAggregates: \"A reason\");")]
    [InlineData("b.Operation(s => s.Empty, forUpdate: true);")]
    [InlineData("b.Operation(s => s.Empty);")]
    public async Task A_named_or_absent_reason_is_fine(string configure)
    {
        Assert.Empty(await Ids(configure));
    }
}
