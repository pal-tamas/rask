namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A one-value STRUCT value object an aggregate holds as <c>T?</c> is a value object, and optional — in every
/// generator the convention reaches, exactly as a nullable reference-type value object is.
/// </summary>
public class OptionalStructValueObjectTests
{
    private const string Shop = """
        using System;
        using System.Collections.Generic;
        using Rask.Cqrs;
        using Rask.Data;
        namespace Shop;
        public readonly record struct Percent(decimal Value);
        public readonly record struct Money(decimal Amount, string Currency);

        """;

    private const string Norm = """
        public sealed class Norm : Aggregate<Guid>
        {
            public global::Rask.Values.Timestamp CreatedAt { get; }
            public global::Rask.Values.Timestamp UpdatedAt { get; }

            private Norm() { }
            public Percent? Discount { get; private set; }
            public Percent Rate { get; private set; }

            public new void Delete() => base.Delete();
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            Shop + source,
            [new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void It_is_stored_as_a_converted_scalar_column_and_read_as_the_value_object_nullable_as_declared()
    {
        var run = Run(Norm);

        var registry = run.GeneratedSource("__RaskModelRegistry");
        var face = run.GeneratedSource("Shop_NormRead");
        var mapping = run.GeneratedSource("__RaskReadModelRegistry");

        Assert.Contains(
            "global::Rask.Data.ValueObjectColumn.Map(__Shop_Norm.Property(x => x.Discount), (global::Shop.Percent v) => v.Value);",
            registry,
            StringComparison.Ordinal);
        Assert.Contains("public global::Shop.Percent? Discount { get; init; }", face, StringComparison.Ordinal);
        Assert.Contains("public global::Shop.Percent Rate { get; init; }", face, StringComparison.Ordinal);
        Assert.Contains("ReadColumnMapping(\"Discount\", \"Discount\", \"Discount\")", mapping, StringComparison.Ordinal);
    }

    [Fact]
    public void Inside_another_value_object_it_is_a_converted_scalar_column()
    {
        var run = Run("""
            public sealed record Size(Percent? Tolerance, int Units);
            public sealed class Norm : Aggregate<Guid>
            {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                private Norm() { }
                public Size Size { get; private set; } = new(null, 0);

                public new void Delete() => base.Delete();
            }
            """);

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "ValueObjectColumn.Held(global::Rask.Data.ValueObjectColumn.Map(b0.Property(x => x.Tolerance), (global::Shop.Percent v) => v.Value), \"Size_Tolerance\");",
            registry,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_nullable_struct_of_several_values_is_left_as_the_plain_value_it_was()
    {
        var run = Run("""
            public sealed class Norm : Aggregate<Guid>
            {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                private Norm() { }
                public Money? Price { get; private set; }

                public new void Delete() => base.Delete();
            }
            """);

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("x.Price", registry, StringComparison.Ordinal);
    }
}
