using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK296 quick-fix: <c>b.Computed(f =&gt; f.CountedAt, f =&gt; f.ModifiedPistol ?? f.Pistol)</c> over a
///     <c>{ get; private set; }</c> reference becomes the getter, and the line goes.
/// </summary>
public class ComputedReferenceCodeFixTests
{
    private const string Station = """
        using System;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Station;

        public sealed class Pistol : Aggregate<Guid>;

        public sealed class Fueling : Aggregate<Guid>
        {
            public References<Pistol> Pistol { get; private set; }

            public References<Pistol>? ModifiedPistol { get; private set; }

            /// <summary>Where it counts.</summary>
            public References<Pistol>? CountedAt { get; private set; }

            public static void Configure(EntityTypeBuilder<Fueling> b)
            {
                b.Property(f => f.CountedAt).HasColumnName("countedAt");
                b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol);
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
        Assert.Contains("public References<Pistol> CountedAt => ModifiedPistol ?? Pistol;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("b.Computed(", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(f => f.CountedAt).HasColumnName(\"countedAt\");", fixed_, StringComparison.Ordinal);
    }
}
