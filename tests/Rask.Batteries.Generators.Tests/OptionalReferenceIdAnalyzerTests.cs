using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK326: the typed <c>Id</c> of an optional reference read where nothing proves it is set.</summary>
public class OptionalReferenceIdAnalyzerTests
{
    // No generator runs here, so the typed Id the References generator writes is declared as it writes it.
    private const string Fleet = """
        using System;
        using Rask.Data;
        namespace Fleet;

        public readonly partial record struct VehicleId(int Value);

        public sealed class Vehicle : Aggregate<VehicleId>;

        public sealed class Fueling : Aggregate<Guid>
        {
            public References<Vehicle>? Vehicle { get; private set; }
            public References<Vehicle> Required { get; private set; }
        }

        public static class VehicleReferences
        {
            extension(References<Vehicle> reference)
            {
                public VehicleId Id => (VehicleId)reference.Key!;
            }

            extension(References<Vehicle>? reference)
            {
                public VehicleId Id => (VehicleId)reference!.Value.Key!;
            }
        }

        """;

    [Fact]
    public async Task Reading_the_id_of_an_optional_reference_nothing_proves_set_is_a_warning_naming_the_null_conditional_read()
    {
        var source = Fleet + """
            public static class Reads
            {
                public static VehicleId Id(Fueling f) => f.Vehicle.Id;
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new OptionalReferenceIdAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK326", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("Id", diagnostic.Flagged());
        Assert.Contains("read 'f.Vehicle?.Id'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("f.Vehicle?.Id")]
    [InlineData("f.Vehicle!.Id")]
    [InlineData("f.Required.Id")]
    [InlineData("f.Vehicle is not null ? f.Vehicle.Id : null")]
    [InlineData("f.Vehicle != null ? f.Vehicle.Id : null")]
    [InlineData("f.Vehicle is { } held ? held.Id : null")]
    public async Task A_null_conditional_read_a_bang_a_required_reference_or_a_proof_of_set_is_not_reported(string read)
    {
        var source = Fleet + $$"""
            public static class Reads
            {
                public static VehicleId? Id(Fueling f) => {{read}};
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new OptionalReferenceIdAnalyzer(), source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_guard_that_returns_early_proves_the_reference_set_for_the_rest()
    {
        var source = Fleet + """
            public static class Reads
            {
                public static VehicleId? Id(Fueling f)
                {
                    if (f.Vehicle is null)
                    {
                        return null;
                    }

                    return f.Vehicle.Id;
                }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new OptionalReferenceIdAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
