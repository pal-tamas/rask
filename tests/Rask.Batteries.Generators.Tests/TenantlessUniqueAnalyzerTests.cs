using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK197: a NoOverlap rule on a tenant's aggregate whose key leaves the tenant out.</summary>
public sealed class TenantlessUniqueAnalyzerTests
{
    private static string Source(string configure, string traits = ", IBelongsTo<Partner>", string tenantId = "public Guid TenantId { get; private set; }") => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fleet;
        public sealed record Period(DateTime Start, DateTime? End);
        public sealed record SupplyId(Guid Value);
        public sealed class Partner : Aggregate<Guid>
        {
            private Partner() { }
        }
        public sealed class Supply : Aggregate<SupplyId>, IBelongsTo<Partner>
        {
            private Supply() { }
        }
        public sealed class Driver : Aggregate<Guid>{{traits}}
        {
            private Driver() { }
            {{tenantId}}
            public string Name { get; private set; } = "";
            public string Badge { get; private set; } = "";
            public SupplyId? Supply { get; private set; }
            public Period Held { get; private set; } = null!;
            public static void Configure(EntityTypeBuilder<Driver> b)
            {
                {{configure}}
            }
        }
        """;

    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string configure, string traits = ", IBelongsTo<Partner>", string tenantId = "public Guid TenantId { get; private set; }") =>
        ModelStateAnalyzerHarness.RunAsync(new TenantlessUniqueAnalyzer(), Source(configure, traits, tenantId));

    [Fact]
    public async Task A_NoOverlap_rule_on_a_tenants_aggregate_without_TenantId_is_RASK197()
    {
        var diagnostics = await Analyzed("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\");");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK197", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("x => x.Badge", diagnostic.Flagged());
        Assert.Contains("The NoOverlap rule on 'Driver' leaves out TenantId, so it holds across all tenants", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.NoOverlap(x => new { x.TenantId, x.Badge }, x => x.Held, \"Held already.\");")]
    [InlineData("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\").WithinRootTenant();")]
    [InlineData("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\").Where(x => x.Name != null).WithinRootTenant();")]
    public async Task A_rule_that_names_TenantId_is_left_alone(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task A_rule_that_says_AcrossTenants_is_left_alone()
    {
        var diagnostics = await Analyzed("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\").Where(x => x.Name != null).AcrossTenants(\"one card, one holder\");");

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Name).IsUnique();")]
    [InlineData("b.HasIndex(x => x.Name);")]
    [InlineData("b.HasAlternateKey(x => x.Badge);")]
    public async Task An_index_or_key_is_left_to_the_Unique_value_and_never_reported(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task An_aggregate_that_belongs_to_no_tenant_is_left_alone()
    {
        var diagnostics = await Analyzed("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\");", traits: "");

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task A_shadow_TenantId_is_reported_without_a_fix_for_a_lambda()
    {
        var diagnostics = await Analyzed("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\");", tenantId: "");

        var diagnostic = Assert.Single(diagnostics);

        Assert.True(diagnostic.Properties.ContainsKey(ModelTypes.NoFixProperty));
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_refused_a_NoOverlap_rule_that_leaves_the_tenant_out()
    {
        var strict = StrictConfig.Severity("RASK197");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new TenantlessUniqueAnalyzer(),
            Source("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\");"),
            options => options.WithSpecificDiagnosticOptions([new("RASK197", strict)]));

        Assert.Equal(ReportDiagnostic.Error, strict);
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics).Severity);
    }
}
