using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK238: an aggregate that names a tenant's aggregate belongs to the tenant itself.</summary>
public class TenantReferenceAnalyzerTests
{
    private static string Source(string distribution, string held = "") => $$"""
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        namespace Yard;
        public sealed record SupplyId(Guid Value);
        public sealed class Shop : Aggregate<Guid>, ITenant { }
        public sealed class Supply : Aggregate<SupplyId>, IBelongsTo<Shop> { }
        public sealed class Truck : Aggregate<int>, IBelongsTo<Shop> { }
        public sealed class Package : Aggregate<Guid> { }
        public sealed class Line : Entity<Guid>
        {
            {{held}}
        }
        public sealed class Distribution : {{distribution}}
        {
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
    [InlineData("public BelongsToMany<Supply> Supplies { get; } = [];")]
    [InlineData("public BelongsToOneOrMany<Truck> Trucks { get; } = [];")]
    public async Task An_unmarked_aggregate_naming_a_tenants_aggregate_is_RASK238(string reference)
    {
        var source = Source("Aggregate<Guid>").Replace("private readonly List<Line>", reference + "\n    private readonly List<Line>", StringComparison.Ordinal);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantReferenceAnalyzer(), source);

        var error = Assert.Single(diagnostics, d => d.Id == "RASK238");
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("Say IBelongsTo<Shop> on 'Distribution'", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_child_naming_a_tenants_aggregate_makes_its_unmarked_aggregate_RASK238()
    {
        var source = Source("Aggregate<Guid>", "public SupplyId Supply { get; private set; }");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantReferenceAnalyzer(), source);

        Assert.Single(diagnostics, d => d.Id == "RASK238");
    }

    [Theory]
    [InlineData("Aggregate<Guid>, IBelongsTo<Shop>", "public SupplyId Supply { get; private set; }")]
    [InlineData("Aggregate<Guid>", "public BelongsTo<Package> Package { get; private set; }")]
    [InlineData("Aggregate<Guid>", "public BelongsToMany<Package> Packages { get; } = [];")]
    [InlineData("Aggregate<Guid>, IBelongsTo<Shop>", "public BelongsToMany<Supply> Supplies { get; } = [];")]
    [InlineData("Aggregate<Guid>", "public int TruckNumber { get; private set; }")]
    [InlineData("Aggregate<Guid>", "public Guid ShopId { get; private set; }")]
    public async Task An_aggregate_that_says_its_tenant_or_names_only_shared_rows_is_not_reported(string distribution, string held)
    {
        var source = Source(distribution, held);

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TenantReferenceAnalyzer(), source);

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK238");
    }
}
