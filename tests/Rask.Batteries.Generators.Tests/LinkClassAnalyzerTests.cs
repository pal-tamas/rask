using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK386: a class whose rows say nothing but which rows of two entities belong together.</summary>
public class LinkClassAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string link, string list = "HasMany") =>
        ModelStateAnalyzerHarness.RunAsync(new LinkClassAnalyzer(), $$"""
            using System;
            using Rask.Data;
            namespace Quay;
            public sealed class Lamp : Aggregate<Guid>;
            public sealed class Mast : Aggregate<Guid>
            {
                public {{list}}<MastLamp> Lamps { get; } = [];
            }
            {{link}}
            """);

    [Theory]
    [InlineData("public sealed class MastLamp : Entity<(Mast, Lamp)>;")]
    [InlineData("public sealed class MastLamp : Entity<Guid> { public BelongsTo<Lamp> Lamp { get; private set; } internal static MastLamp Of(Guid lamp) => new(); }")]
    [InlineData("public sealed class MastLamp : Entity<int> { public Guid MastId { get; private set; } public BelongsTo<Lamp> Lamp { get; private set; } }")]
    public async Task A_class_of_two_ids_is_RASK386(string link)
    {
        var diagnostic = Assert.Single(await Run(link));

        Assert.Equal(("RASK386", DiagnosticSeverity.Info), (diagnostic.Id, diagnostic.Severity));
        Assert.Equal(
            "'Mast.Lamps' holds rows that say nothing but which 'Lamp' — declare 'public BelongsToMany<Lamp> Lamps { get; } = [];', and 'MastLamp' is not needed",
            diagnostic.GetMessage());
    }

    [Fact]
    public async Task A_list_that_holds_one_at_least_is_told_the_one_that_does() =>
        Assert.Contains("BelongsToOneOrMany<Lamp> Lamps", Assert.Single(await Run("public sealed class MastLamp : Entity<(Mast, Lamp)>;", "HasOneOrMany")).GetMessage(), StringComparison.Ordinal);

    [Theory]
    [InlineData("public sealed class MastLamp : Entity<Guid> { public BelongsTo<Lamp> Lamp { get; private set; } public int Height { get; private set; } }")]
    [InlineData("public sealed class MastLamp : Entity<Guid> { public BelongsTo<Lamp> Lamp { get; private set; } public BelongsTo<Lamp> Spare { get; private set; } }")]
    [InlineData("public sealed class MastLamp : Entity<Guid> { public BelongsTo<Lamp>? Lamp { get; private set; } }")]
    [InlineData("public sealed class MastLamp : Entity<Guid> { public BelongsTo<Lamp> Lamp { get; private set; } internal void Turn(BelongsTo<Lamp> to) => Lamp = to; }")]
    [InlineData("public sealed class MastLamp : Entity<(Mast, Lamp)> { public DateTime HungAt { get; private set; } }")]
    [InlineData("public sealed class MastLamp : Entity<Guid> { public string Name { get; private set; } = \"\"; }")]
    public async Task A_part_that_says_more_is_not_RASK386(string link) => Assert.Empty(await Run(link));
}
