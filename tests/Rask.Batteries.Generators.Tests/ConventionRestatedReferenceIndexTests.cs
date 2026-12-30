using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK192 over a <c>BelongsTo</c>: an index over the reference alone is the one Rask gives its column, so the line says
///     nothing — unless it says more, another index of the same <c>Configure</c> leads with the reference, which Rask then
///     counts instead of adding its own, or the reference is computed, which is no foreign key.
/// </summary>
public sealed class ConventionRestatedReferenceIndexTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string yard) =>
        ModelStateAnalyzerHarness.RunAsync(new ConventionRestatedAnalyzer(), $$"""
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Package;
            public sealed class Station : Aggregate<Guid>
            {
                private Station() { }
            }
            public sealed class Yard : Aggregate<Guid>
            {
                private Yard() { }
                public BelongsTo<Station>? Station { get; private set; }
                public BelongsTo<Station>? Spare => Station;
                public string Label { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Yard> b)
                {
                    {{yard}}
                }
            }
            """);

    [Fact]
    public async Task An_index_over_a_reference_alone_is_RASK192()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => x.Station);");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK192", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Equal(".HasIndex(x => x.Station)", diagnostic.Flagged());
        Assert.Contains("every BelongsTo's column gets an index", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Station).IsUnique();")]
    [InlineData("b.HasIndex(x => x.Station, \"by station\");")]
    [InlineData("b.HasIndex(x => new { x.Station, x.Label });")]
    [InlineData("b.HasIndex(x => x.Station); b.HasIndex(x => new { x.Station, x.Label }).IsUnique();")]
    [InlineData("b.HasIndex(x => x.Station); b.HasAlternateKey(x => new { x.Station, x.Label });")]
    [InlineData("b.HasIndex(x => x.Spare);")]
    [InlineData("b.HasIndex(x => x.Label);")]
    public async Task An_index_that_says_more_beside_another_led_by_the_reference_or_over_a_computed_one_is_left_alone(string yard)
    {
        var diagnostics = await Analyzed(yard);

        var none = diagnostics;

        Assert.Empty(none);
    }
}
