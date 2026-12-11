using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK239: an entity's key written by hand where Rask gives it at construction.</summary>
public class HandWrittenKeyAnalyzerTests
{
    [Fact]
    public async Task A_Guid_or_typed_Guid_key_written_in_an_initializer_a_constructor_or_a_factory_is_a_RASK239_error()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public readonly partial record struct OrderId(Guid Value);
            public sealed class Order : Aggregate<OrderId>
            {
                public string Reference { get; private set; } = "";
                public static Order Place(string reference) => new() { Id = new OrderId(Guid.CreateVersion7()), Reference = reference };
            }
            public sealed class Line : Entity<Guid>
            {
                public Line() { Id = Guid.NewGuid(); }
            }
            public sealed class Note : Aggregate<Guid>
            {
                public static Note Imported(Guid id) => new() { Id = id };
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HandWrittenKeyAnalyzer(), source);

        Assert.Equal(["Id = new OrderId(Guid.CreateVersion7())", "Id = Guid.NewGuid()", "Id = id"], diagnostics.Select(d => d.Flagged()));
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        Assert.StartsWith("'Order' sets its own key 'Id = new OrderId(Guid.CreateVersion7())'", diagnostics[0].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_integer_a_text_or_a_typed_integer_key_is_the_store_s_or_the_caller_s_and_is_not_reported()
    {
        const string source = """
            using System;
            using Rask.Data;
            namespace Shop;
            public readonly partial record struct VehicleId(int Value);
            public sealed class Vehicle : Aggregate<VehicleId>
            {
                public static Vehicle Numbered(int number) => new() { Id = new VehicleId(number) };
            }
            public sealed class Invoice : Aggregate<int>
            {
                public static Invoice Numbered(int number) => new() { Id = number };
            }
            public sealed class Country : Aggregate<string>
            {
                public static Country Named(string code) => new() { Id = code };
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new HandWrittenKeyAnalyzer(), source);

        Assert.Empty(diagnostics);
    }
}
