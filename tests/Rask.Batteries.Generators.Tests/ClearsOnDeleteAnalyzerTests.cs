using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK363: <c>ClearsOnDelete()</c> on a reference that cannot be empty.</summary>
public class ClearsOnDeleteAnalyzerTests
{
    private const string Fleet = """
        using System;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fleet;

        public sealed class Vehicle : Aggregate<Guid>;

        public sealed class Fueling : Aggregate<Guid>
        {
            public References<Vehicle>? Vehicle { get; private set; }
            public References<Vehicle> Required { get; private set; }

        """;

    [Fact]
    public async Task ClearsOnDelete_on_a_required_reference_is_an_error_naming_it()
    {
        var source = Fleet + """
                public static void Configure(EntityTypeBuilder<Fueling> b) => b.Reference(f => f.Required).ClearsOnDelete();
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ClearsOnDeleteAnalyzer(), source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK363", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("ClearsOnDelete", diagnostic.Flagged());
        Assert.Contains("'f.Required' cannot be empty", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("References<Vehicle>?", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ClearsOnDelete_on_a_nullable_reference_is_not_reported()
    {
        var source = Fleet + """
                public static void Configure(EntityTypeBuilder<Fueling> b) => b.Reference(f => f.Vehicle).ClearsOnDelete();
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ClearsOnDeleteAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
