using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK197 quick-fix: a NoOverlap rule on a tenant's aggregate gets the tenant column first.</summary>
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
        public sealed class Driver : Aggregate<Guid>, {{traits}}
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

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new TenantlessUniqueAnalyzer(), new TenantlessUniqueCodeFixProvider(), "RASK197", source, Assemblies);

    [Theory]
    [InlineData("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\");", "b.NoOverlap(x => new { x.TenantId, x.Badge }, x => x.Held, \"Held already.\");")]
    [InlineData("b.NoOverlap(d => new { d.Name, d.Badge }, d => d.Held, \"Held already.\");", "b.NoOverlap(d => new { d.TenantId, d.Name, d.Badge }, d => d.Held, \"Held already.\");")]
    public async Task The_RASK197_fix_puts_TenantId_first_in_the_rules_key(string configure, string expected)
    {
        var source = Source(configure);

        var fixed_ = await Fix(source);

        Assert.Contains(expected, fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK197_fix_is_not_offered_for_a_lambda_over_a_shadow_TenantId()
    {
        var source = Source("b.NoOverlap(x => x.Badge, x => x.Held, \"Held already.\");", tenantId: "");

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new TenantlessUniqueAnalyzer(), new TenantlessUniqueCodeFixProvider(), "RASK197", source, Assemblies);

        Assert.False(offered);
    }
}
