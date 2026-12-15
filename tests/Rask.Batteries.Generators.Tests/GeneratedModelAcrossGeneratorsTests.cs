namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// An aggregate's <c>{Entity}Model</c>, as the codec meets it now that none is generated: a hand-written class of
/// that name is an ordinary class, and the name alone stands for nothing.
/// </summary>
public class GeneratedModelAcrossGeneratorsTests
{
    private const string Entities = """
        using System;
        using System.Collections.Generic;
        using System.ComponentModel.DataAnnotations;
        using Rask.Cqrs;
        using Rask.Data;

        namespace Shop
        {
            public sealed class Product : Aggregate<Guid>, IDeletable
            {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                private Product() { }
                [Required, MaxLength(200)] public string Name { get; private set; } = "";
                public string? Notes { get; private set; }
            }
        }

        """;

    // Rask.Cqrs.TestTransport is here for its [assembly: RaskCqrsTransport]: without a transport the codec
    // generator emits nothing at all, and every assertion below would pass against an empty run.
    private static GeneratorRun RunCodec(string source) =>
        GeneratorHarness.Run(
            Entities + source,
            [new ModelInputGenerator(), new CqrsCodecGenerator()],
            "Rask.Data", "Rask.Cqrs", "Rask.Cqrs.TestTransport", "Rask.Wire", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void An_unresolved_Model_type_beside_an_aggregate_is_RASK053_since_no_model_is_generated()
    {
        var run = RunCodec("""
            namespace Shop.Contracts
            {
                public sealed record SaveProduct(ProductModel Product) : ICommand;
            }
            """);

        var unsupported = run.Diagnostics.Where(d => d.Id == "RASK053");

        Assert.Contains(unsupported, d => d.GetMessage().Contains("SaveProduct", StringComparison.Ordinal));
    }

    [Fact]
    public void A_hand_written_model_beside_an_aggregate_travels_as_its_own_properties()
    {
        var run = RunCodec("""
            namespace Shop
            {
                public sealed partial class ProductModel
                {
                    public string? Tag { get; set; }
                }
            }
            namespace Shop.Contracts
            {
                public sealed record SaveProduct(ProductModel Product) : ICommand;
            }
            """);

        var codec = run.GeneratedSource("__RaskCqrsCodecs");

        Assert.DoesNotContain(run.Diagnostics, d => d.Id == "RASK053");
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Tag = v_Tag,", codec, StringComparison.Ordinal);
        Assert.DoesNotContain("Name = v_Name,", codec, StringComparison.Ordinal);
    }
}
