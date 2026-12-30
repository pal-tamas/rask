using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK201: children declared another way than the one, <c>HasMany&lt;X&gt; Xs { get; } = [];</c>. (The partial form,
///     which no longer compiles on its own, is reported in InitializedHasManyCodeFixTests, whose harness compiles it.)
/// </summary>
public class InitializedHasManyAnalyzerTests
{
    // The lists' constructors are Rask's own, so `= new()` is the compiler's error, too: RASK201 says what to write and fixes it.
    private static Task<IReadOnlyList<Diagnostic>> Run(string members) =>
        ModelStateAnalyzerHarness.RunAsync(new InitializedHasManyAnalyzer(), $$"""
            using System;
            using Rask.Data;
            namespace Casino;
            public sealed class Chip : Entity<Guid>
            {
                public static Chip Blank() => new();
            }

            public sealed class Table : Aggregate<Guid>
            {
                {{members}}
            }
            """, unbound: ["CS0122", "CS1729"]);

    [Theory]
    [InlineData("public HasMany<Chip> Chips { get; } = new();")]
    [InlineData("public HasMany<Chip> Chips { get; } = new HasMany<Chip>();")]
    [InlineData("internal Rask.Data.HasMany<Chip> Chips { get; } = new();")]
    public async Task Children_started_with_new_are_RASK201(string members)
    {
        var diagnostics = await Run(members);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK201", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Equal(
            "'Table.Chips' declares its children another way — declare 'HasMany<Chip> Chips { get; } = [];'",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("HasOneOrMany<Chip>")]
    [InlineData("BelongsToMany<Table>")]
    [InlineData("BelongsToOneOrMany<Table>")]
    public async Task Every_list_an_aggregate_holds_is_declared_the_one_way(string list)
    {
        var diagnostic = Assert.Single(await Run("public " + list + " Chips { get; } = new();"));

        Assert.Equal(
            "'Table.Chips' declares its children another way — declare '" + list + " Chips { get; } = [];'",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("public HasMany<Chip> Chips { get; } = [];")]
    [InlineData("public HasMany<Chip> Chips { get; } = [Chip.Blank(), Chip.Blank()];")]
    [InlineData("public HasMany<Chip> Chips { get; } = new() { Chip.Blank() };")]
    [InlineData("public HasMany<Chip> Chips { get; private set; } = new();")]
    [InlineData("public HasMany<Chip> Chips => field ??= new();")]
    [InlineData("public static HasMany<Chip> Chips { get; } = new();")]
    [InlineData("private readonly HasMany<Chip> _chips = new(); public HasMany<Chip> Chips => _chips;")]
    public async Task The_one_way_and_shapes_the_fix_could_not_rewrite_alone_are_not_RASK201(string members)
    {
        var diagnostics = await Run(members);

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("HasMany<Chip>")]
    [InlineData("BelongsToMany<Table>")]
    public async Task No_app_derives_a_list_of_its_own(string list)
    {
        var compiled = await Record.ExceptionAsync(() => Task.FromResult(ModelStateAnalyzerHarness.Compile($$"""
            using System;
            using Rask.Data;
            namespace Casino;
            public sealed class Chip : Entity<Guid> { }
            public sealed class Table : Aggregate<Guid> { }
            public sealed class Own : {{list}} { }
            """)));

        Assert.Matches("CS0122|CS1729", compiled?.Message ?? "it compiled");
    }

    [Fact]
    public void Another_way_fails_the_build_of_a_strict_app()
    {
        var strict = StrictConfig.Severity("RASK201");

        Assert.Equal(ReportDiagnostic.Error, strict);
    }
}
