using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK201: children declared the older way, <c>HasMany&lt;X&gt; Xs { get; } = new();</c>, where the partial form says the same.</summary>
public class InitializedHasManyAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Run(string members) =>
        ModelStateAnalyzerHarness.RunAsync(new InitializedHasManyAnalyzer(), $$"""
            using System;
            using Rask.Data;
            namespace Casino;
            public sealed class Chip : Entity<Guid>;
            public sealed partial class Table : Aggregate<Guid>
            {
                {{members}}
            }
            """);

    [Theory]
    [InlineData("public HasMany<Chip> Chips { get; } = new();")]
    [InlineData("public HasMany<Chip> Chips { get; } = new HasMany<Chip>();")]
    [InlineData("public HasMany<Chip> Chips { get; } = [];")]
    [InlineData("internal Rask.Data.HasMany<Chip> Chips { get; } = new();")]
    public async Task Children_started_by_hand_are_RASK201(string members)
    {
        var diagnostics = await Run(members);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK201", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Equal(
            "'Table.Chips' starts its children by hand — declare 'partial HasMany<Chip> Chips { get; }', which Rask completes",
            diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("public partial HasMany<Chip> Chips { get; } public partial HasMany<Chip> Chips { get => field; } = new();")]
    [InlineData("public HasMany<Chip> Chips { get; private set; } = new();")]
    [InlineData("public HasMany<Chip> Chips => field ??= new();")]
    [InlineData("public static HasMany<Chip> Chips { get; } = new();")]
    [InlineData("private readonly HasMany<Chip> _chips = new(); public HasMany<Chip> Chips => _chips;")]
    public async Task The_partial_form_and_shapes_the_generated_half_would_not_write_again_are_not_RASK201(string members)
    {
        var diagnostics = await Run(members);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public void The_older_form_fails_the_build_of_a_strict_app()
    {
        var strict = StrictConfig.Severity("RASK201");

        Assert.Equal(ReportDiagnostic.Error, strict);
    }
}
