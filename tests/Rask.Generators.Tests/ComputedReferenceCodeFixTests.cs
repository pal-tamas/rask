using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK296 quick-fix: <c>b.Computed(f =&gt; f.CountedAt, f =&gt; f.ModifiedShelf ?? f.Shelf)</c> over a
///     <c>{ get; private set; }</c> reference becomes the getter, and the line goes.
/// </summary>
public class ComputedReferenceCodeFixTests
{
    private const string Station = """
        using System;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Station;

        public sealed class Shelf : Aggregate<Guid>;

        public sealed class Parcel : Aggregate<Guid>
        {
            public BelongsTo<Shelf> Shelf { get; private set; }

            public BelongsTo<Shelf>? ModifiedShelf { get; private set; }

            /// <summary>Where it counts.</summary>
            public BelongsTo<Shelf>? CountedAt { get; private set; }

            public static void Configure(EntityTypeBuilder<Parcel> b)
            {
                b.Property(f => f.CountedAt).HasColumnName("countedAt");
                b.Computed(f => f.CountedAt, f => f.ModifiedShelf ?? f.Shelf);
            }
        }
        """;

    [Fact]
    public async Task The_RASK296_fix_makes_the_property_its_getter_and_drops_the_declaration()
    {
        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ComputedReferenceAnalyzer(), new ComputedReferenceCodeFixProvider(), "RASK296", Station,
            "Rask.Data", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

        Assert.Contains("/// <summary>Where it counts.</summary>", fixed_, StringComparison.Ordinal);
        Assert.Contains("public BelongsTo<Shelf> CountedAt => ModifiedShelf ?? Shelf;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("b.Computed(", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(f => f.CountedAt).HasColumnName(\"countedAt\");", fixed_, StringComparison.Ordinal);
    }
}
