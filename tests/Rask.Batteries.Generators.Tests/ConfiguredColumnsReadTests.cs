namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A value object's columns named after a pattern in the entity's own <c>Configure</c> —
/// <c>b.Columns(n =&gt; n.Km, "{Member}Km")</c> — leave the read face holding the value object itself: its columns are the
/// write model's, mirrored at run time.
/// </summary>
public class ConfiguredColumnsReadTests
{
    private const string Notes = """
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fleet;
        public static class Legacy { public const string Km = "{Member}Km"; }
        public sealed record KmRange(int Start, int End);
        public sealed record Money(decimal Amount, string Currency);
        public sealed record Gate(int @in, int @out);
        public sealed class DeliveryNote : Aggregate<int>
        {
            private DeliveryNote() { }
            public KmRange Km { get; private set; } = new(0, 1);
            public KmRange Trip { get; private set; } = new(0, 1);
            public Money Price { get; private set; } = new(0m, "HUF");
            public Money Toll { get; private set; } = new(0m, "HUF");
            public Gate Door { get; private set; } = new(0, 1);
            public static void Configure(EntityTypeBuilder<DeliveryNote> b)
            {
                b.Columns(n => n.Km, Legacy.Km).Columns(n => n.Trip, "{Member}Trip");
                b.Columns(n => n.Price, "Price {Member}");
                b.Columns(n => n.Door, "{Member}");
            }
        }
        """;

    private static GeneratorRun Run() =>
        GeneratorHarness.Run(Notes, new ReadModelGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_patterned_value_object_is_kept_whole_and_its_columns_are_the_write_models()
    {
        var run = Run();

        var face = run.GeneratedSource("Fleet_DeliveryNoteRead");
        var registry = run.GeneratedSource("__RaskReadModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::Fleet.KmRange Km { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.Contains("public global::Fleet.Money Price { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.DoesNotContain("StartKm", face, StringComparison.Ordinal);
        Assert.Contains("\"Km\", \"Km\", \"Km\", whole: true", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pattern_that_makes_a_csharp_keyword_leaves_the_value_object_whole_on_the_face()
    {
        var run = Run();

        var face = run.GeneratedSource("Fleet_DeliveryNoteRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public global::Fleet.Gate Door { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.DoesNotContain("Doorin", face, StringComparison.Ordinal);
    }
}
