using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>RASK386 and its quick-fix: a class of two ids goes, and its table stays the one it is.</summary>
public class LinkClassCodeFixTests
{
    private const string List = "public HasMany<MastLamp> Lamps { get; } = [];";

    private static string Source(string link, string list = List, string configure = "") => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Quay;
        public sealed class Lamp : Aggregate<Guid>;
        public sealed class Mast : Aggregate<Guid>
        {
            {{list}}{{configure}}
        }
        {{link}}
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new LinkClassAnalyzer(), new LinkClassCodeFixProvider(), "RASK386", source, "Rask.Data", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static Task<bool> Offered(string source) =>
        CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new LinkClassAnalyzer(), new LinkClassCodeFixProvider(), "RASK386", source, "Rask.Data", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    [Fact]
    public async Task Rows_of_the_two_ids_become_a_BelongsToMany_with_nothing_to_configure()
    {
        var after = await Fix(Source("public sealed partial class MastLamp : Entity<(Mast, Lamp)>;"));

        Assert.Contains("public BelongsToMany<Lamp> Lamps { get; } = [];", after, StringComparison.Ordinal);
        Assert.DoesNotContain("MastLamp", after, StringComparison.Ordinal);
        Assert.DoesNotContain("Configure", after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_the_class_said_of_its_table_is_said_in_the_aggregates_Configure()
    {
        var after = await Fix(Source("""
            public sealed class MastLamp : Entity<Guid>
            {
                public Guid MastId { get; private set; }
                public BelongsTo<Lamp> Lamp { get; private set; }
                internal static MastLamp Of(Guid lamp) => new();
                public static void Configure(EntityTypeBuilder<MastLamp> builder)
                {
                    builder.ToTable("MastLamp");
                    builder.Property(l => l.Id).HasColumnName("id").HasMaxLength(1000);
                    builder.Property(l => l.MastId).HasColumnName("mastId");
                    builder.Property(l => l.Lamp).HasColumnName("lampId");
                    builder.HasIndex(l => l.Lamp).HasDatabaseName("one_mast").IsUnique().Refused("On another mast.");
                    builder.HasIndex(l => l.MastId);
                }
            }
            """, "public HasOneOrMany<MastLamp> Lamps { get; } = [];"));

        Assert.Contains("public BelongsToOneOrMany<Lamp> Lamps { get; } = [];", after, StringComparison.Ordinal);
        Assert.Contains(
            "b.Reference(x => x.Lamps).ToTable(\"MastLamp\", \"mastId\", \"lampId\").KeepsRowId(\"id\").Unique(\"On another mast.\", \"one_mast\");",
            after, StringComparison.Ordinal);
        Assert.Contains("public static void Configure(EntityTypeBuilder<Mast> b) =>", after, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_aggregate_that_configures_already_gets_one_line_more()
    {
        var after = await Fix(Source(
            "public sealed class MastLamp : Entity<int> { public BelongsTo<Lamp> Lamp { get; private set; } }",
            configure: " public static void Configure(EntityTypeBuilder<Mast> mast) => mast.ToTable(\"masts\");"));

        Assert.Contains("mast.ToTable(\"masts\");", after, StringComparison.Ordinal);
        Assert.Contains("mast.Reference(x => x.Lamps).KeepsRowId<int>();", after, StringComparison.Ordinal);
    }

    // A name Rask would not give the table, or a line it has no word for: the table would be another.
    [Theory]
    [InlineData("public sealed partial class Hanging : Entity<(Mast, Lamp)>;")]
    [InlineData("public sealed partial class Hanging : Entity<(Mast, Lamp)> { public static void Configure(EntityTypeBuilder<Hanging> b) => b.ToTable(\"hangings\", \"other\"); }")]
    [InlineData("public sealed class Hanging : Entity<Guid> { public BelongsTo<Lamp> Light { get; private set; } public static void Configure(EntityTypeBuilder<Hanging> b) => b.ToTable(\"hangings\"); }")]
    public async Task The_fix_is_not_offered_where_the_table_would_not_stay_the_same(string link) =>
        Assert.False(await Offered(Source(link, "public HasMany<Hanging> Lamps { get; } = [];")));
}
