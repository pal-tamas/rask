using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK192 on a tenant's aggregate: an index over its <c>TenantId</c> alone is the one Rask gives it, so the line says
///     nothing — unless it says more, or another index of the same <c>Configure</c> leads with the tenant, which Rask then
///     counts instead of adding its own.
/// </summary>
public sealed class ConventionRestatedTenantIndexTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string yard, string stand = "") =>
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
            public sealed class Yard : Aggregate<Guid>, IBelongsTo<Station>
            {
                private Yard() { }
                public Guid? TenantId { get; private set; }
                public string Label { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Yard> b)
                {
                    {{yard}}
                }
            }
            public sealed class Stand : Aggregate<Guid>
            {
                private Stand() { }
                public Guid? TenantId { get; private set; }
                public static void Configure(EntityTypeBuilder<Stand> b)
                {
                    {{stand}}
                }
            }
            """);

    [Theory]
    [InlineData("b.HasIndex(x => x.TenantId);", ".HasIndex(x => x.TenantId)")]
    [InlineData("b.HasIndex(\"TenantId\");", ".HasIndex(\"TenantId\")")]
    public async Task An_index_over_the_tenant_alone_on_a_tenants_aggregate_is_RASK192(string yard, string flagged)
    {
        var diagnostics = await Analyzed(yard);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK192", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.Contains("index over its TenantId", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.TenantId).IsUnique();")]
    [InlineData("b.HasIndex(x => x.TenantId, \"by tenant\");")]
    [InlineData("b.HasIndex(x => new { x.TenantId, x.Label });")]
    [InlineData("b.HasIndex(x => x.TenantId); b.HasIndex(x => new { x.TenantId, x.Label }).IsUnique();")]
    [InlineData("b.HasIndex(x => x.TenantId); b.HasAlternateKey(x => new { x.TenantId, x.Label });")]
    public async Task An_index_that_says_more_or_beside_another_led_by_the_tenant_is_left_alone(string yard)
    {
        var diagnostics = await Analyzed(yard);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task An_index_over_a_TenantId_of_an_aggregate_that_belongs_to_no_tenant_is_left_alone()
    {
        var diagnostics = await Analyzed("", "b.HasIndex(x => x.TenantId);");

        var none = diagnostics;

        Assert.Empty(none);
    }
}
