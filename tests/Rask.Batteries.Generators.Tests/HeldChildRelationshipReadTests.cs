namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// The relationship a root's <c>Configure</c> declares over the children it holds — <c>HasMany(c =&gt; c.Countries)</c> — is
/// the child's way back to its root, which the read face already has; it is never a second navigation over the same id.
/// </summary>
public class HeldChildRelationshipReadTests
{
    // The shape of an existing app: the root's part keeps the table's column name, so it is a named part, and the root
    // says which column holds its children.
    private const string NamedPart = """
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Shop;
        public sealed class Country : Aggregate<int>
        {
            private Country() { }
        }
        public sealed class PricingCategory : Aggregate<int>
        {
            private readonly System.Collections.Generic.List<PricingCategoryCountry> _countries = [];
            private PricingCategory() { }
            public string Name { get; private set; } = "";
            public System.Collections.Generic.IReadOnlyList<PricingCategoryCountry> Countries => _countries;
            public static void Configure(EntityTypeBuilder<PricingCategory> b) =>
                b.HasMany(c => c.Countries).WithOne().HasForeignKey(row => row.PricingProductCategoryId);
        }
        public sealed partial class PricingCategoryCountry : Entity<(int PricingProductCategoryId, Country)>
        {
            private PricingCategoryCountry() { }
            public int PricingProductCategoryId { get; private set; }
            public static void Configure(EntityTypeBuilder<PricingCategoryCountry> b) =>
                b.HasOne<Country>().WithMany().HasForeignKey(row => row.CountryId);
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source, [new ReadModelGenerator(), new CompositeKeyGenerator()], "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_named_key_part_the_root_holds_its_children_by_is_the_way_back_to_the_root_and_nothing_else()
    {
        var run = Run(NamedPart);

        var face = run.GeneratedSource("Shop_PricingCategoryCountryRead");
        var registry = run.GeneratedSource("__RaskReadModelRegistry");

        Assert.Empty(run.Diagnostics);
        Assert.Contains("public global::Shop.PricingCategoryRead PricingCategory { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.Contains("public global::Shop.CountryRead Country { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" PricingProductCategory {", face, StringComparison.Ordinal);
        Assert.DoesNotContain("typeof(global::Shop.PricingCategoryRead), \"PricingProductCategoryId\"", registry, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void The_root_holds_its_children_once_and_gets_no_second_collection_of_them()
    {
        var run = Run(NamedPart);

        var root = run.GeneratedSource("Shop_PricingCategoryRead");

        Assert.Contains("List<global::Shop.PricingCategoryCountryRead> Countries { get; init; }", root, StringComparison.Ordinal);
        Assert.DoesNotContain("PricingCategoryCountries", root, StringComparison.Ordinal);
    }

    [Fact]
    public void A_root_part_spelled_as_the_aggregate_and_held_by_a_configured_column_is_no_error()
    {
        var run = Run(NamedPart
            .Replace("Entity<(int PricingProductCategoryId, Country)>", "Entity<(PricingCategory, Country)>", StringComparison.Ordinal)
            .Replace("    public int PricingProductCategoryId { get; private set; }\n", string.Empty, StringComparison.Ordinal)
            .Replace("row => row.PricingProductCategoryId", "row => row.PricingCategoryId", StringComparison.Ordinal));

        var face = run.GeneratedSource("Shop_PricingCategoryCountryRead");

        Assert.Empty(run.Diagnostics);
        Assert.Contains("public global::Shop.PricingCategoryRead PricingCategory { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.Single(face.Split("PricingCategoryRead ", StringSplitOptions.None).Skip(1));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_grandchild_held_by_a_configured_key_of_several_columns_gets_only_its_way_back_to_the_child()
    {
        var run = Run(NamedPart
            .Replace(
                "    public int PricingProductCategoryId { get; private set; }\n    public static void Configure(EntityTypeBuilder<PricingCategoryCountry> b) =>\n        b.HasOne<Country>().WithMany().HasForeignKey(row => row.CountryId);",
                """
                    private readonly System.Collections.Generic.List<PricingCategoryCountryRate> _rates = [];
                    public int PricingProductCategoryId { get; private set; }
                    public System.Collections.Generic.IReadOnlyList<PricingCategoryCountryRate> Rates => _rates;
                    public static void Configure(EntityTypeBuilder<PricingCategoryCountry> b)
                    {
                        b.HasOne<Country>().WithMany().HasForeignKey(row => row.CountryId);
                        b.HasMany(c => c.Rates).WithOne().HasForeignKey(r => new { r.PricingProductCategoryId, r.CountryId });
                    }
                }
                public sealed partial class PricingCategoryCountryRate : Entity<(int PricingProductCategoryId, int CountryId, int Year)>
                {
                    private PricingCategoryCountryRate() { }
                    public int PricingProductCategoryId { get; private set; }
                    public int CountryId { get; private set; }
                    public int Year { get; private set; }
                """,
                StringComparison.Ordinal));

        var face = run.GeneratedSource("Shop_PricingCategoryCountryRateRead");

        Assert.Empty(run.Diagnostics);
        Assert.Contains("public global::Shop.PricingCategoryCountryRead PricingCategoryCountry { get; init; } = null!;", face, StringComparison.Ordinal);
        Assert.DoesNotContain(" PricingProductCategory {", face, StringComparison.Ordinal);
        Assert.Empty(run.GeneratedCompileErrors());
    }
}
