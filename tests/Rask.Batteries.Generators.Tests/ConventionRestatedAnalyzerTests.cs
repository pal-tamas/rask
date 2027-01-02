using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>RASK192: a name stated in Configure that is exactly the one Rask's conventions give.</summary>
public sealed class ConventionRestatedAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string configure, string attributes = "", string elsewhere = "") =>
        ModelStateAnalyzerHarness.RunAsync(new ConventionRestatedAnalyzer(), $$"""
            using System;
            using System.ComponentModel.DataAnnotations.Schema;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Package;
            public sealed record Odometer(int Start, int End);
            public sealed class Shelf : Aggregate<Guid>
            {
                private Shelf() { }
                public int Number { get; private set; }
            }
            {{attributes}}
            public sealed class Parcel : Aggregate<Guid>
            {
                private Parcel() { }
                public Guid ShelfId { get; private set; }
                public DateTime CreatedAt { get; private set; }
                public Odometer Km { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<Parcel> b)
                {
                    {{configure}}
                }
            }
            public static class Elsewhere
            {
                {{elsewhere}}
            }
            """);

    [Theory]
    [InlineData("b.ToTable(\"parcels\");", "ToTable(\"parcels\")")]
    [InlineData("b.Property(x => x.ShelfId).HasColumnName(\"shelf_id\");", "HasColumnName(\"shelf_id\")")]
    [InlineData("b.Property(x => x.CreatedAt).HasPrecision(3).HasColumnName(\"created_at\");", "HasColumnName(\"created_at\")")]
    [InlineData("b.ComplexProperty(x => x.Km).Property(k => k.Start).HasColumnName(\"km_start\");", "HasColumnName(\"km_start\")")]
    [InlineData("b.ComplexProperty(x => x.Km, k => k.Property(o => o.End).HasColumnName(\"km_end\"));", "HasColumnName(\"km_end\")")]
    [InlineData("b.HasIndex(x => x.CreatedAt).HasDatabaseName(\"ix_parcels_created_at\");", "HasDatabaseName(\"ix_parcels_created_at\")")]
    [InlineData("b.HasIndex(x => new { x.ShelfId, x.CreatedAt }).IsUnique().HasDatabaseName(\"uq_parcels_shelf_id_created_at\");", "HasDatabaseName(\"uq_parcels_shelf_id_created_at\")")]
    [InlineData("b.HasIndex(\"ShelfId\").HasDatabaseName(\"ix_parcels_shelf_id\");", "HasDatabaseName(\"ix_parcels_shelf_id\")")]
    [InlineData("b.HasKey(x => x.Id).HasName(\"pk_parcels\");", "HasName(\"pk_parcels\")")]
    [InlineData("b.HasOne<Shelf>().WithMany().HasForeignKey(x => x.ShelfId).HasConstraintName(\"fk_parcels_shelf_id\");", "HasConstraintName(\"fk_parcels_shelf_id\")")]
    public async Task A_name_rask_would_give_anyway_is_RASK192(string configure, string named)
    {
        var diagnostics = await Analyzed(configure);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK192", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.Contains(WellKnownDiagnosticTags.Unnecessary, diagnostic.Descriptor.CustomTags);
        Assert.Contains(named, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("." + named, diagnostic.Flagged());
    }

    [Theory]
    [InlineData("b.ToTable(\"Parcel\");")]
    [InlineData("b.ToTable(\"parcels\", \"dbo\");")]
    [InlineData("b.Property(x => x.ShelfId).HasColumnName(\"shelfId\");")]
    [InlineData("b.HasIndex(x => x.CreatedAt).HasDatabaseName(\"IX_Parcel_CreatedAt\");")]
    [InlineData("b.HasIndex(x => x.CreatedAt).IsUnique().HasDatabaseName(\"ix_parcels_created_at\");")]
    [InlineData("b.HasIndex(x => x.Km).HasDatabaseName(\"ix_parcels_km\");")]
    [InlineData("b.ToTable(\"legacy\"); b.HasIndex(x => x.CreatedAt).HasDatabaseName(\"ix_parcels_created_at\");")]
    public async Task A_name_rask_would_not_give_is_left_alone(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task An_index_on_a_table_named_otherwise_is_compared_with_that_tables_name()
    {
        var diagnostics = await Analyzed("b.ToTable(\"legacy\"); b.HasIndex(x => x.CreatedAt).HasDatabaseName(\"ix_legacy_created_at\");");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Contains("ix_legacy_created_at", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_foreign_key_held_by_another_entity_is_left_alone()
    {
        var elsewhere = "public static void Map(EntityTypeBuilder<Shelf> b) => b.HasMany<Parcel>().WithOne().HasForeignKey(x => x.ShelfId).HasConstraintName(\"fk_parcels_shelf_id\");";

        var diagnostics = await Analyzed("", elsewhere: elsewhere);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task A_table_attribute_rask_would_give_anyway_is_RASK192()
    {
        var diagnostics = await Analyzed("", attributes: "[Table(\"parcels\")]");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("[Table(\"parcels\")]", "[" + diagnostic.Flagged() + "]");
    }

    [Fact]
    public async Task A_project_with_its_own_table_rule_hears_nothing_of_rasks_table_names()
    {
        var elsewhere = "public static void Rules(ModelConfigurationBuilder c) => c.TableNames(t => t.Class);";

        var diagnostics = await Analyzed("b.ToTable(\"parcels\");", elsewhere: elsewhere);

        Assert.Empty(diagnostics);
    }
}
