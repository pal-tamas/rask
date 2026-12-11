using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>The RASK192 quick-fix on a tenant's index: the line Rask's own index makes redundant goes whole.</summary>
public sealed class ConventionRestatedTenantIndexCodeFixTests
{
    [Theory]
    [InlineData("b.HasIndex(x => x.TenantId);")]
    [InlineData("b.HasIndex(\"TenantId\");")]
    public async Task The_RASK192_fix_deletes_the_index_over_the_tenant_alone(string configure)
    {
        var source = $$"""
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Fuel;
            public sealed class Station : Aggregate<Guid>
            {
                private Station() { }
            }
            public sealed class Supply : Aggregate<Guid>, IBelongsTo<Station>
            {
                private Supply() { }
                public Guid? TenantId { get; private set; }
                public string Label { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Supply> b)
                {
                    {{configure}}
                    b.Property(x => x.Label).HasMaxLength(9);
                }
            }
            """;

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new ConventionRestatedAnalyzer(), new ConventionRestatedCodeFixProvider(), "RASK192", source,
            "Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

        Assert.DoesNotContain("HasIndex", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(x => x.Label).HasMaxLength(9);", fixed_, StringComparison.Ordinal);
    }
}
