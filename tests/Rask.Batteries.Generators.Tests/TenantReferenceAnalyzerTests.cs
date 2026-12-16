using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK238: an aggregate that names a tenant's aggregate belongs to the tenant itself.</summary>
public class TenantReferenceAnalyzerTests
{
    private static string Source(string distribution, string held = "", string own = "") => $$"""
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        namespace Yard;
        public sealed record SupplyId(Guid Value);
        public sealed class Shop : TenantAggregate<Guid> { }
        public sealed class Supply : Aggregate<SupplyId> { public BelongsTo<Shop> Tenant { get; } }
        public sealed class Truck : Aggregate<int> { public BelongsTo<Shop> Tenant { get; } }
        public sealed class Fuel : Aggregate<Guid> { }
        public sealed class Line : Entity<Guid>
        {
            {{held}}
        }
        public sealed class Distribution : {{distribution}}
        {
            {{own}}
            private readonly List<Line> _lines = [];
            public IReadOnlyList<Line> Lines => _lines;
        }
        """;

    [Theory]
    [InlineData("public SupplyId Supply { get; private set; }")]
    [InlineData("public SupplyId? Supply { get; private set; }")]
    [InlineData("public BelongsTo<Supply> Supply { get; private set; }")]
    [InlineData("public BelongsTo<Truck>? Truck { get; private set; }")]
    [InlineData("public int? TruckId { get; private set; }")]
    public async Task An_unmarked_aggregate_naming_a_tenants_aggregate_is_RASK238(string reference)
    {
        var source = Source("Aggregate<Guid>").Replace("private readonly List<Line>", reference + "\n    private readonly List<Line>", StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantReferenceAnalyzer(), source);

        var error = Assert.Single(diagnostics, d => d.Id == "RASK238");
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("Declare 'public BelongsTo<Shop> Tenant { get; }' on 'Distribution'", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_child_naming_a_tenants_aggregate_makes_its_unmarked_aggregate_RASK238()
    {
        var source = Source("Aggregate<Guid>", "public SupplyId Supply { get; private set; }");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantReferenceAnalyzer(), source);

        Assert.Single(diagnostics, d => d.Id == "RASK238");
    }

    [Fact]
    public async Task An_aggregate_that_declares_its_tenant_is_not_reported()
    {
        var source = Source("Aggregate<Guid>", "public SupplyId Supply { get; private set; }", "public BelongsTo<Shop> Tenant { get; }");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantReferenceAnalyzer(), source);

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK238");
    }

    [Theory]
    [InlineData("Aggregate<Guid>", "public BelongsTo<Fuel> Fuel { get; private set; }")]
    [InlineData("Aggregate<Guid>", "public int TruckNumber { get; private set; }")]
    [InlineData("Aggregate<Guid>", "public Guid ShopId { get; private set; }")]
    public async Task An_aggregate_that_names_only_shared_rows_is_not_reported(string distribution, string held)
    {
        var source = Source(distribution, held);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantReferenceAnalyzer(), source);

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK238");
    }
}
