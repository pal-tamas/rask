using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK146: a Tenant reference the class cannot carry — on a child, or naming an aggregate that is not the app's tenant.</summary>
public class TraitShapeAnalyzerTests
{
    [Fact]
    public async Task A_Tenant_reference_on_a_child_entity_is_RASK146()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class Shop : Aggregate<int> { }
            public sealed class Line : Entity<int> { public BelongsTo<Shop> Tenant { get; } }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TraitShapeAnalyzer(), source);

        var error = Assert.Single(diagnostics, d => d.Id == "RASK146");
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.Contains("'Line' says 'BelongsTo<Shop> Tenant'", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("it is a child entity, which belongs to its root's tenant; declare the Tenant on its aggregate", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_child_says_its_timestamps_with_nothing_reported()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class Line : Entity<int> { public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; } }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TraitShapeAnalyzer(), source);

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK146");
    }

    [Fact]
    public async Task A_table_belonging_to_an_aggregate_other_than_the_apps_tenant_is_RASK146_naming_it()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class Tenant : TenantAggregate<int> { }
            public sealed class Branch : Aggregate<int> { }
            public sealed class Invoice : Aggregate<int> { public BelongsTo<Branch> Tenant { get; } }
            public sealed class Receipt : Aggregate<int> { public BelongsTo<Tenant> Tenant { get; } }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TraitShapeAnalyzer(), source);

        var error = Assert.Single(diagnostics, d => d.Id == "RASK146");
        Assert.Contains("'Invoice' says 'BelongsTo<Branch> Tenant'", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        Assert.Contains("'Tenant' is the app's tenant; declare 'public BelongsTo<Tenant> Tenant { get; }'", error.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Tables_of_several_tenants_with_no_app_tenant_are_a_test_assemblys_and_say_nothing()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class GuidShop : Aggregate<System.Guid> { }
            public sealed class NumberShop : Aggregate<int> { }
            public sealed class Invoice : Aggregate<int> { public BelongsTo<GuidShop> Tenant { get; } }
            public sealed class Receipt : Aggregate<int> { public BelongsTo<NumberShop> Tenant { get; } }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TraitShapeAnalyzer(), source);

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK146");
    }
}
