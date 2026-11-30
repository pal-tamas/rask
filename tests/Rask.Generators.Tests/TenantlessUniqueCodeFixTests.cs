using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK197 quick-fix: a unique index on a tenant's aggregate gets the tenant column first.</summary>
public class TenantlessUniqueCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string configure, string traits = "IBelongsTo<Partner>", string tenantId = "public Guid TenantId { get; private set; }") => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fleet;
        public sealed record SupplyId(Guid Value);
        public sealed class Partner : Aggregate<Guid>
        {
            private Partner() { }
        }
        public sealed class Supply : Aggregate<SupplyId>, IBelongsTo<Partner>
        {
            private Supply() { }
        }
        public sealed class Driver : Aggregate<Guid>, {{traits}}
        {
            private Driver() { }
            {{tenantId}}
            public string Name { get; private set; } = "";
            public string Badge { get; private set; } = "";
            public SupplyId? Supply { get; private set; }
            public static void Configure(EntityTypeBuilder<Driver> b)
            {
                {{configure}}
            }
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new TenantlessUniqueAnalyzer(), new TenantlessUniqueCodeFixProvider(), "RASK197", source, Assemblies);

    [Theory]
    [InlineData("b.HasIndex(x => x.Name).IsUnique(\"Taken.\");", "b.HasIndex(x => new { x.TenantId, x.Name }).IsUnique(\"Taken.\");")]
    [InlineData("b.HasIndex(d => new { d.Name, d.Badge }).IsUnique();", "b.HasIndex(d => new { d.TenantId, d.Name, d.Badge }).IsUnique();")]
    [InlineData("b.HasIndex(\"Name\", \"Badge\").IsUnique();", "b.HasIndex(\"TenantId\", \"Name\", \"Badge\").IsUnique();")]
    [InlineData("b.HasAlternateKey(x => x.Badge);", "b.HasAlternateKey(x => new { x.TenantId, x.Badge });")]
    public async Task The_RASK197_fix_puts_TenantId_first_in_the_index(string configure, string expected)
    {
        var source = Source(configure);

        var fixed_ = await Fix(source);

        Assert.Contains(expected, fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK197_fix_puts_the_key_first_on_an_aggregate_that_belongs_to_its_tenant_through_another()
    {
        var source = Source("b.HasIndex(x => x.Name).IsUnique();", traits: "IBelongsToTenantThrough<Supply>", tenantId: "");

        var fixed_ = await Fix(source);

        Assert.Contains("b.HasIndex(x => new { x.Supply, x.Name }).IsUnique();", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK197_fix_is_not_offered_for_a_lambda_over_a_shadow_TenantId()
    {
        var source = Source("b.HasIndex(x => x.Name).IsUnique();", tenantId: "");

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new TenantlessUniqueAnalyzer(), new TenantlessUniqueCodeFixProvider(), "RASK197", source, Assemblies);

        Assert.False(offered);
    }
}
