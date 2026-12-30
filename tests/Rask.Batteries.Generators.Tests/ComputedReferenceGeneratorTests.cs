using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public BelongsTo&lt;Shelf&gt; Shelf =&gt; ModifiedShelf ?? OriginalShelf;</c>: a computed reference, registered with
///     its body as a lambda of the row; a body the database cannot compute (RASK295); and the <c>b.Computed(…)</c> a getter
///     says by itself (RASK296).
/// </summary>
public class ComputedReferenceGeneratorTests
{
    private const string Station = """
        using System;
        using Rask.Data;
        namespace Station;

        public readonly partial record struct ShelfId(string Value);

        public enum ParcelState { Normal, Merged }

        public sealed class Shelf : Aggregate<ShelfId>
        {
            public string Name { get; private set; } = "";
        }

        public sealed class Parcel : Aggregate<Guid>
        {
            public const int ByHand = -2;

            public int Number { get; private set; }

            public decimal Litres { get; private set; }

            public ParcelState State { get; private set; }

            public BelongsTo<Shelf> OriginalShelf { get; private set; }

            public BelongsTo<Shelf>? ModifiedShelf { get; private set; }

            public bool IsByHand => Number == ByHand;

        """;

    private static GeneratorRun Run(string members) =>
        GeneratorHarness.Run(
            Station + members + "\n}\n",
            [new BelongsToGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Core",
            "Microsoft.EntityFrameworkCore");

    private static List<string> Rask295(GeneratorRun run) =>
        [.. run.Diagnostics.Where(static d => d.Id == "RASK295").Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture))];

    [Fact]
    public void A_getter_of_a_reference_is_registered_with_its_body_as_a_lambda_of_the_row()
    {
        var run = Run("public BelongsTo<Shelf> Shelf => ModifiedShelf ?? OriginalShelf;");

        var registration = run.GeneratedSource("Station.Parcel.BelongsTo").ReplaceLineEndings("\n");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask295(run));
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK194");
        Assert.Contains(
            "global::Rask.Data.ConventionRegistry.DeclareComputed<global::Station.Parcel, global::Station.Shelf, global::Station.ShelfId>(\n            \"Shelf\", false,",
            registration,
            StringComparison.Ordinal);
        Assert.Contains("static __row => __row.ModifiedShelf ?? __row.OriginalShelf);", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("set_Shelf", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void An_optional_getter_this_constants_and_a_conditional_are_named_so_the_generated_file_reaches_them()
    {
        var run = Run("public BelongsTo<Shelf>? Shelf => this.Number == ByHand && State == ParcelState.Normal ? (BelongsTo<Shelf>?)OriginalShelf : ModifiedShelf;");

        var registration = run.GeneratedSource("Station.Parcel.BelongsTo");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask295(run));
        Assert.Contains("\"Shelf\", true,", registration, StringComparison.Ordinal);
        Assert.Contains("__row.Number == global::Station.Parcel.ByHand && __row.State == global::Station.ParcelState.Normal ? (", registration, StringComparison.Ordinal);
        Assert.Contains(")__row.OriginalShelf : __row.ModifiedShelf", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_get_only_auto_property_is_a_reference_the_row_holds_not_a_computed_one()
    {
        var run = Run("public BelongsTo<Shelf>? Spare { get; }");

        var registration = run.GeneratedSource("Station.Parcel.BelongsTo");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("DeclareBelongsTo<", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("DeclareComputed<", registration, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public BelongsTo<Shelf> Shelf => Pick(ModifiedShelf, OriginalShelf);", "calls a method")]
    [InlineData("public BelongsTo<Shelf> Shelf => ModifiedShelf is null ? OriginalShelf : ModifiedShelf.Value;", "tests a pattern")]
    [InlineData("public BelongsTo<Shelf> Shelf => IsByHand ? OriginalShelf : ModifiedShelf ?? OriginalShelf;", "reads IsByHand, which C# computes and no column holds")]
    [InlineData("public BelongsTo<Shelf> Shelf => Spare.OriginalShelf;", "reads Spare, another entity")]
    [InlineData("public BelongsTo<Shelf> Shelf => Hidden ?? OriginalShelf;", "whose getter is private")]
    [InlineData("public BelongsTo<Shelf> Shelf => DateTime.Now.Year > 2000 ? OriginalShelf : OriginalShelf;", "a static property")]
    public void A_body_the_database_cannot_compute_is_RASK295_naming_the_part(string member, string why)
    {
        var run = Run(member + """

            private BelongsTo<Shelf>? Hidden { get; set; }

            public Parcel? Spare { get; private set; }

            private static BelongsTo<Shelf> Pick(BelongsTo<Shelf>? one, BelongsTo<Shelf> other) => one ?? other;
            """);

        var problems = Rask295(run);

        Assert.Contains(problems, p => p.Contains(why, StringComparison.Ordinal));
        Assert.All(problems, static p => Assert.StartsWith("'Parcel.Shelf' cannot be a computed column", p, StringComparison.Ordinal));
        Assert.DoesNotContain("DeclareComputed<", run.HasGeneratedSource("Station.Parcel.BelongsTo") ? run.GeneratedSource("Station.Parcel.BelongsTo") : "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_getter_reading_another_computed_reference_is_RASK295_as_no_database_computes_from_one()
    {
        var run = Run("""
            public BelongsTo<Shelf> Shelf => ModifiedShelf ?? OriginalShelf;
            public BelongsTo<Shelf> Again => Shelf;
            """);

        Assert.Contains(Rask295(run), static p => p.Contains("another computed column", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Computed_declaration_over_references_is_RASK296_saying_the_getter()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ComputedReferenceAnalyzer(), Station + """
                public BelongsTo<Shelf>? CountedAt { get; private set; }

                public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Parcel> b)
                {
                    b.Computed(f => f.CountedAt, f => f.ModifiedShelf ?? f.OriginalShelf);
                    b.Computed(f => f.Litres, f => f.Litres);
                }
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK296", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains("'public BelongsTo<Shelf> CountedAt => ModifiedShelf ?? OriginalShelf;'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }
}
