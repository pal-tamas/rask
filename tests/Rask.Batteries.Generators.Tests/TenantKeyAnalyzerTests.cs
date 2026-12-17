using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK375: an aggregate that keeps a tenant key belongs to the tenant, and says so.</summary>
public class TenantKeyAnalyzerTests
{
    private static string Source(string declaration, string held, string tenant = "public sealed class Shop : Aggregate<ShopId>, ITenant { }") => $$"""
        using System;
        using Rask.Data;
        namespace Yard;
        public sealed record ShopId(Guid Value);
        {{tenant}}
        public sealed class Line : Entity<Guid>
        {
            public Guid? TenantId { get; private set; }
        }
        public sealed class Ledger : {{declaration}}
        {
            {{held}}
        }
        """;

    [Theory]
    [InlineData("public Guid? TenantId { get; private set; }")]
    [InlineData("public ShopId? TenantId { get; private set; }")]
    [InlineData("public string TenantId { get; private set; } = \"\";")]
    [InlineData("public BelongsTo<Shop> Shop { get; private set; }")]
    [InlineData("public ShopId? Owner { get; private set; }")]
    public async Task An_aggregate_keeping_a_tenant_key_without_IBelongsTo_is_RASK375(string held)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantKeyAnalyzer(), Source("Aggregate<Guid>", held));

        var error = Assert.Single(diagnostics, d => d.Id == "RASK375");
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("Say IBelongsTo<Shop> on 'Ledger'", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_apps_user_declaring_a_TenantId_without_IBelongsTo_is_RASK375_even_with_no_tenant_aggregate()
    {
        var source = Source("Aggregate<string>, IUser", "public Guid? TenantId { get; private set; }", tenant: "");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantKeyAnalyzer(), source);

        var error = Assert.Single(diagnostics, d => d.Id == "RASK375");
        Assert.Contains("'Ledger' keeps a tenant in 'TenantId'", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Empty(error.Properties);
    }

    [Theory]
    [InlineData("Aggregate<Guid>, IBelongsTo<Shop>", "public ShopId? TenantId { get; private set; }")]
    [InlineData("Aggregate<Guid>, IInfrastructure", "public Guid? TenantId { get; private set; }")]
    [InlineData("Aggregate<Guid>", "public Guid ShopKey { get; private set; }")]
    [InlineData("Aggregate<Guid>", "public string Tenant { get; private set; } = \"\";")]
    public async Task An_aggregate_that_says_its_tenant_or_keeps_no_tenant_key_is_not_reported(string declaration, string held)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantKeyAnalyzer(), Source(declaration, held));

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK375");
    }
}
