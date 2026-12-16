using System.Globalization;
using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The <c>Tenant</c> reference a row declares its tenancy with: get-only, as Rask writes it (RASK194 refuses a setter),
///     on an aggregate and naming the app's tenant (RASK146).
/// </summary>
public class TenantReferenceShapeTests
{
    private const string Depots = """
        using System;
        using Rask.Data;
        namespace Fleet;
        public sealed class Depot : TenantAggregate<Guid>;
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new BelongsToGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static IEnumerable<string> Rask194(GeneratorRun run) =>
        run.Diagnostics.Where(static d => d.Id == "RASK194").Select(static d => d.GetMessage(CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("BelongsTo<Depot>", "{ get; private set; }")]
    [InlineData("BelongsTo<Depot>", "{ get; set; }")]
    [InlineData("BelongsTo<Depot>?", "{ get; private set; }")]
    [InlineData("BelongsTo<Depot>?", "{ get; init; }")]
    public void A_Tenant_reference_with_a_setter_is_RASK194_as_Rask_writes_the_rows_tenant(string type, string accessors)
    {
        var run = Run(Depots + $$"""
            public sealed class Pump : Aggregate<Guid>
            {
                public {{type}} Tenant {{accessors}}
            }
            """);

        Assert.Contains(Rask194(run), static message =>
            message.StartsWith("'Pump.Tenant' cannot be a BelongsTo: ", StringComparison.Ordinal) &&
            message.Contains("Rask writes the row's tenant, so nothing else may: declare it get-only", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("BelongsTo<Depot>")]
    [InlineData("BelongsTo<Depot>?")]
    public void A_get_only_Tenant_reference_is_no_RASK194_and_compiles_with_nothing_added_to_the_row(string type)
    {
        var run = Run(Depots + $$"""
            public sealed class Pump : Aggregate<Guid>
            {
                public {{type}} Tenant { get; }
            }
            """);

        Assert.Empty(Rask194(run));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public async Task A_Tenant_reference_on_a_child_entity_is_RASK146()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class Shop : TenantAggregate<int> { }
            public sealed class Order : Aggregate<int>
            {
                public BelongsTo<Shop> Tenant { get; }
            }
            public sealed class Line : Entity<int>
            {
                public BelongsTo<Shop> Tenant { get; }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TraitShapeAnalyzer(), source);

        var error = Assert.Single(diagnostics, static d => d.Id == "RASK146");
        var message = error.GetMessage(CultureInfo.InvariantCulture);
        Assert.Equal(DiagnosticSeverity.Error, error.Severity);
        Assert.StartsWith("'Line' says 'BelongsTo<Shop> Tenant'", message, StringComparison.Ordinal);
        Assert.Contains("it is a child entity, which belongs to its root's tenant", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_Tenant_reference_naming_an_aggregate_other_than_the_apps_TenantAggregate_is_RASK146_naming_the_tenant()
    {
        const string source = """
            using Rask.Data;
            namespace Yard;
            public sealed class Tenant : TenantAggregate<int> { }
            public sealed class Branch : Aggregate<int> { }
            public sealed class Invoice : Aggregate<int>
            {
                public BelongsTo<Branch>? Tenant { get; }
            }
            public sealed class Receipt : Aggregate<int>
            {
                public BelongsTo<Tenant> Tenant { get; }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new TraitShapeAnalyzer(), source);

        var error = Assert.Single(diagnostics, static d => d.Id == "RASK146");
        var message = error.GetMessage(CultureInfo.InvariantCulture);
        Assert.StartsWith("'Invoice' says 'BelongsTo<Branch>? Tenant'", message, StringComparison.Ordinal);
        Assert.Contains("'Tenant' is the app's tenant; declare 'public BelongsTo<Tenant> Tenant { get; }'", message, StringComparison.Ordinal);
    }
}
