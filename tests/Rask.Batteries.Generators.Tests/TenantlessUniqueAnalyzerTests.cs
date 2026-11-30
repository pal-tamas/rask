using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK149: a unique index on a tenant's aggregate whose columns leave the tenant out.</summary>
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

    [Theory]
    [InlineData("b.HasIndex(x => x.Name).IsUnique();", "x => x.Name", "unique index")]
    [InlineData("b.HasIndex(x => x.Name).IsUnique(\"This name is taken.\");", "x => x.Name", "unique index")]
    [InlineData("b.HasIndex(x => new { x.Name, x.Badge }).IsUnique();", "x => new { x.Name, x.Badge }", "unique index")]
    [InlineData("b.HasIndex(\"Name\", \"Badge\").IsUnique(true);", "\"Name\", \"Badge\"", "unique index")]
    [InlineData("b.HasIndex(x => x.Name, \"ix_name\").IsUnique().HasFilter(null);", "x => x.Name", "unique index")]
    [InlineData("b.HasAlternateKey(x => x.Badge);", "x => x.Badge", "alternate key")]
    [InlineData("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\");", "x => x.Badge", "NoOverlap rule")]
    public async Task A_unique_index_on_a_tenants_aggregate_without_TenantId_is_RASK149(string configure, string flagged, string what)
    {
        var diagnostics = await Analyzed(configure);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK149", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal(flagged, diagnostic.Flagged());
        Assert.Contains($"The {what} on 'Driver' leaves out TenantId, so it holds across all tenants", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();")]
    [InlineData("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique(\"Taken.\");")]
    [InlineData("b.HasIndex(\"TenantId\", \"Name\").IsUnique();")]
    [InlineData("b.HasIndex(Columns.TenantId, \"Name\").IsUnique();")]
    [InlineData("b.HasAlternateKey(x => new { x.TenantId, x.Badge });")]
    [InlineData("b.NoOverlap(x => new { x.TenantId, x.Badge }, x => x.Held, \"Held already.\");")]
    public async Task An_index_that_names_TenantId_is_left_alone(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Name).IsUnique(\"Taken.\").AcrossTenants(\"a sign-in name is unique across every partner\");")]
    [InlineData("b.HasIndex(x => x.Name).AcrossTenants(\"one name everywhere\").IsUnique();")]
    [InlineData("b.HasAlternateKey(x => x.Badge).AcrossTenants(\"a badge is printed once\");")]
    [InlineData("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\").Where(x => x.Name != null).AcrossTenants(\"one card, one holder\");")]
    public async Task An_index_that_says_AcrossTenants_is_left_alone(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Name);")]
    [InlineData("b.HasIndex(x => x.Name).IsUnique(false);")]
    [InlineData("b.HasIndex(x => x.Name).IsUnique().IsUnique(false);")]
    public async Task An_index_that_is_not_unique_is_left_alone(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task An_aggregate_that_belongs_to_no_tenant_is_left_alone()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => x.Name).IsUnique();", traits: "");

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task A_shadow_TenantId_is_reported_without_a_fix_for_a_lambda()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => x.Name).IsUnique();", tenantId: "");

        var diagnostic = Assert.Single(diagnostics);

        Assert.True(diagnostic.Properties.ContainsKey(ModelTypes.NoFixProperty));
    }

    [Fact]
    public async Task An_aggregate_that_belongs_to_its_tenant_through_another_asks_for_that_key()
    {
        var through = ", IBelongsToTenantThrough<Supply>";

        var diagnostics = await Analyzed("b.HasIndex(x => x.Name).IsUnique();", traits: through, tenantId: "");
        var keyed = await Analyzed("b.HasIndex(x => new { x.Supply, x.Name }).IsUnique();", traits: through, tenantId: "");

        var diagnostic = Assert.Single(diagnostics);
        Assert.Contains("leaves out Supply, so it holds across all tenants", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("Supply", diagnostic.Properties[TenantlessUniqueAnalyzer.ColumnProperty]);
        Assert.Empty(keyed);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_refused_a_unique_index_that_leaves_the_tenant_out()
    {
        var strict = StrictConfig.Severity("RASK149");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new TenantlessUniqueAnalyzer(),
            Source("b.HasIndex(x => x.Name).IsUnique();"),
            options => options.WithSpecificDiagnosticOptions([new("RASK149", strict)]));

        Assert.Equal(ReportDiagnostic.Error, strict);
        Assert.Equal(DiagnosticSeverity.Error, Assert.Single(diagnostics).Severity);
    }
}
