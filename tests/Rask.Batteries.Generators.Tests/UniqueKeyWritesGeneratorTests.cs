namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>X.CreateOrUpdate(key…, create, update)</c> and <c>X.FindOrCreate(key…, create)</c>: one pair for each unique index
///     the aggregate's <c>Configure</c> declares, its parameters typed and named after the index's columns, the tenant's aside.
/// </summary>
public class UniqueKeyWritesGeneratorTests
{
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            """
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Shop;
            public sealed class Company : Aggregate<Guid> { public global::Rask.Values.Timestamp CreatedAt { get; } public global::Rask.Values.Timestamp UpdatedAt { get; } }
            public enum Source { Ta, Mol }

            """ + source,
            new ModelInputGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_key_takes_its_columns_in_order_typed_and_named_after_them_and_the_tenant_from_the_ambient_one()
    {
        var run = Run("""
            public sealed class Supply : Aggregate<Guid>, IBelongsTo<Company>
            {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                private Supply() { }
                public Guid TenantId { get; private set; }
                public Source Source { get; private set; }
                public string? ExternalId { get; private set; }
                public static void Configure(EntityTypeBuilder<Supply> b) =>
                    b.HasIndex(s => new { s.TenantId, s.Source, s.ExternalId }).IsUnique().Where(s => s.ExternalId != null);
            }
            """);

        var source = run.GeneratedSource("Shop.SupplyModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "CreateOrUpdate(global::Shop.Source source, string externalId, global::System.Func<global::Shop.Supply> create, global::System.Action<global::Shop.Supply> update, ",
            source,
            StringComparison.Ordinal);
        Assert.Contains(
            "FindOrCreate(global::Shop.Source source, string externalId, global::System.Func<global::Shop.Supply> create, ",
            source,
            StringComparison.Ordinal);
        Assert.Contains("__row => __row.Source == source && __row.ExternalId == externalId", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_keys_of_the_same_parameter_types_are_named_by_their_columns()
    {
        var run = Run("""
            public sealed class Keg : Aggregate<int>
            {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                private Keg() { }
                public string Label { get; private set; } = "";
                public string Code { get; private set; } = "";
                public int Number { get; private set; }
                public static void Configure(EntityTypeBuilder<Keg> b)
                {
                    b.HasIndex(k => k.Label).IsUnique();
                    b.HasIndex(nameof(Code)).IsUnique();
                    b.HasIndex(k => k.Number).IsUnique();
                }
            }
            """);

        var source = run.GeneratedSource("Shop.KegModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("CreateOrUpdateByLabel(string label, ", source, StringComparison.Ordinal);
        Assert.Contains("FindOrCreateByCode(string code, ", source, StringComparison.Ordinal);
        Assert.Contains("CreateOrUpdate(int number, ", source, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateOrUpdate(string ", source, StringComparison.Ordinal);
    }

    [Fact]
    public void An_index_that_is_not_unique_or_names_no_property_gets_none()
    {
        var run = Run("""
            public sealed class Tag : Aggregate<int>
            {
                public global::Rask.Values.Timestamp CreatedAt { get; }
                public global::Rask.Values.Timestamp UpdatedAt { get; }

                private Tag() { }
                public string Label { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Tag> b)
                {
                    b.HasIndex(t => t.Label);
                    b.HasIndex("Shelf").IsUnique();
                    b.HasIndex(t => t.Label).IsUnique(false);
                }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("OrCreate", run.GeneratedSource("Shop.TagModel"), StringComparison.Ordinal);
    }
}
