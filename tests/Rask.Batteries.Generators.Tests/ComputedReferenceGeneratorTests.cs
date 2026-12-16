using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>public References&lt;Pistol&gt; Pistol =&gt; ModifiedPistol ?? OriginalPistol;</c>: a computed reference, registered with
///     its body as a lambda of the row; a body the database cannot compute (RASK295); and the <c>b.Computed(…)</c> a getter
///     says by itself (RASK296).
/// </summary>
public class ComputedReferenceGeneratorTests
{
    private const string Station = """
        using System;
        using Rask.Data;
        namespace Station;

        public readonly partial record struct PistolId(string Value);

        public enum FuelingState { Normal, Merged }

        public sealed class Pistol : Aggregate<PistolId>
        {
            public string Name { get; private set; } = "";
        }

        public sealed class Fueling : Aggregate<Guid>
        {
            public const int ByHand = -2;

            public int Number { get; private set; }

            public decimal Litres { get; private set; }

            public FuelingState State { get; private set; }

            public References<Pistol> OriginalPistol { get; private set; }

            public References<Pistol>? ModifiedPistol { get; private set; }

            public bool IsByHand => Number == ByHand;

        """;

    private static GeneratorRun Run(string members) =>
        GeneratorHarness.Run(
            Station + members + "\n}\n",
            [new ReferencesGenerator(), new ModelInputGenerator(), new ModelRegistryGenerator(), new ReadModelGenerator()],
            "Rask.Data",
            "Rask.Cqrs",
            "Microsoft.EntityFrameworkCore");

    private static List<string> Rask295(GeneratorRun run) =>
        [.. run.Diagnostics.Where(static d => d.Id == "RASK295").Select(static d => d.GetMessage(System.Globalization.CultureInfo.InvariantCulture))];

    [Fact]
    public void A_getter_of_a_reference_is_registered_with_its_body_as_a_lambda_of_the_row()
    {
        var run = Run("public References<Pistol> Pistol => ModifiedPistol ?? OriginalPistol;");

        var registration = run.GeneratedSource("Station.Fueling.References").ReplaceLineEndings("\n");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask295(run));
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK194");
        Assert.Contains(
            "global::Rask.Data.ConventionRegistry.DeclareComputed<global::Station.Fueling, global::Station.Pistol, global::Station.PistolId>(\n            \"Pistol\", false,",
            registration,
            StringComparison.Ordinal);
        Assert.Contains("static __row => __row.ModifiedPistol ?? __row.OriginalPistol);", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("set_Pistol", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void An_optional_getter_this_constants_and_a_conditional_are_named_so_the_generated_file_reaches_them()
    {
        var run = Run("public References<Pistol>? Pistol => this.Number == ByHand && State == FuelingState.Normal ? (References<Pistol>?)OriginalPistol : ModifiedPistol;");

        var registration = run.GeneratedSource("Station.Fueling.References");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(Rask295(run));
        Assert.Contains("\"Pistol\", true,", registration, StringComparison.Ordinal);
        Assert.Contains("__row.Number == global::Station.Fueling.ByHand && __row.State == global::Station.FuelingState.Normal ? (", registration, StringComparison.Ordinal);
        Assert.Contains(")__row.OriginalPistol : __row.ModifiedPistol", registration, StringComparison.Ordinal);
    }

    [Fact]
    public void A_get_only_auto_property_is_a_reference_the_row_holds_not_a_computed_one()
    {
        var run = Run("public References<Pistol>? Spare { get; }");

        var registration = run.GeneratedSource("Station.Fueling.References");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("DeclareReferences<", registration, StringComparison.Ordinal);
        Assert.DoesNotContain("DeclareComputed<", registration, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public References<Pistol> Pistol => Pick(ModifiedPistol, OriginalPistol);", "calls a method")]
    [InlineData("public References<Pistol> Pistol => ModifiedPistol is null ? OriginalPistol : ModifiedPistol.Value;", "tests a pattern")]
    [InlineData("public References<Pistol> Pistol => IsByHand ? OriginalPistol : ModifiedPistol ?? OriginalPistol;", "reads IsByHand, which C# computes and no column holds")]
    [InlineData("public References<Pistol> Pistol => Spare.OriginalPistol;", "reads Spare, another entity")]
    [InlineData("public References<Pistol> Pistol => Hidden ?? OriginalPistol;", "whose getter is private")]
    [InlineData("public References<Pistol> Pistol => DateTime.Now.Year > 2000 ? OriginalPistol : OriginalPistol;", "a static property")]
    public void A_body_the_database_cannot_compute_is_RASK295_naming_the_part(string member, string why)
    {
        var run = Run(member + """

            private References<Pistol>? Hidden { get; set; }

            public Fueling? Spare { get; private set; }

            private static References<Pistol> Pick(References<Pistol>? one, References<Pistol> other) => one ?? other;
            """);

        var problems = Rask295(run);

        Assert.Contains(problems, p => p.Contains(why, StringComparison.Ordinal));
        Assert.All(problems, static p => Assert.StartsWith("'Fueling.Pistol' cannot be a computed column", p, StringComparison.Ordinal));
        Assert.DoesNotContain("DeclareComputed<", run.HasGeneratedSource("Station.Fueling.References") ? run.GeneratedSource("Station.Fueling.References") : "", StringComparison.Ordinal);
    }

    [Fact]
    public void A_getter_reading_another_computed_reference_is_RASK295_as_no_database_computes_from_one()
    {
        var run = Run("""
            public References<Pistol> Pistol => ModifiedPistol ?? OriginalPistol;
            public References<Pistol> Again => Pistol;
            """);

        Assert.Contains(Rask295(run), static p => p.Contains("another computed column", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_Computed_declaration_over_references_is_RASK296_saying_the_getter()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ComputedReferenceAnalyzer(), Station + """
                public References<Pistol>? CountedAt { get; private set; }

                public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Fueling> b)
                {
                    b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.OriginalPistol);
                    b.Computed(f => f.Litres, f => f.Litres);
                }
            }
            """);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("RASK296", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains("'public References<Pistol> CountedAt => ModifiedPistol ?? OriginalPistol;'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }
}
