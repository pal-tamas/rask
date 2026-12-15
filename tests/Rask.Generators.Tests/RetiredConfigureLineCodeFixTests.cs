using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK303 quick-fix: a <c>b.Default(…)</c> line becomes the property's initializer, and a <c>WhenReferenced</c> or
///     <c>WhenMissing</c> goes — the whole line when nothing is left of it, the call alone in a chain.
/// </summary>
public class RetiredConfigureLineCodeFixTests
{
    private static string Source(string configure) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask;
        using Rask.Data;
        using Rask.Values;
        namespace Fuel;
        public sealed class Partner : Aggregate<Guid>
        {
            private Partner() { }
        }
        public sealed class Company : Aggregate<Guid>
        {
            private Company() { }

            /// <summary>How many it may hold.</summary>
            public int Limit { get; private set; }

            public DateTime OpenedAt { get; private set; }

            public bool Closed { get; private set; }

            public Timestamp SentAt { get; private set; } = null!;

            public Guid? PartnerId { get; private set; }

            public static void Configure(EntityTypeBuilder<Company> builder)
            {
                builder.ToTable("Company");
                {{configure}}
            }
        }
        """;

    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    [Fact]
    public async Task The_RASK303_fix_makes_a_default_the_property_s_initializer()
    {
        var source = Source("builder.Default(c => c.Limit, 10000);");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredConfigureLineAnalyzer(), new RetiredConfigureLineCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("public int Limit { get; private set; } = 10000;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("builder.Default(", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_moves_every_default_and_deletes_every_sentence()
    {
        var source = Source("""
            builder.Default(c => c.Limit, 10000);
                    builder.Default(c => c.OpenedAt, () => Clock.Now.UtcDateTime);
                    builder.WhenReferenced("A cég használatban van.");
                    builder.HasOne<Partner>().WithMany().HasForeignKey(c => c.PartnerId).WhenMissing("Nincs ilyen partner.");
            """);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new RetiredConfigureLineAnalyzer(), new RetiredConfigureLineCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("public int Limit { get; private set; } = 10000;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public DateTime OpenedAt { get; private set; } = Clock.Now.UtcDateTime;", fixed_, StringComparison.Ordinal);
        Assert.Contains("builder.HasOne<Partner>().WithMany().HasForeignKey(c => c.PartnerId);", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("WhenReferenced", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("WhenMissing", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK303_fix_deletes_a_default_that_is_already_csharps_own()
    {
        var source = Source("builder.Default(c => c.Closed, false);");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredConfigureLineAnalyzer(), new RetiredConfigureLineCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("public bool Closed { get; private set; }\n", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("= false", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("builder.Default(", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK303_fix_writes_a_moment_on_a_DateTime_as_its_UTC_DateTime()
    {
        var source = Source("builder.Default(c => c.OpenedAt, () => Clock.Now);");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredConfigureLineAnalyzer(), new RetiredConfigureLineCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("public DateTime OpenedAt { get; private set; } = Clock.Now.UtcDateTime;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("builder.Default(", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK303_fix_writes_no_initializer_on_a_value_object_and_deletes_the_line()
    {
        var source = Source("builder.Default(c => c.SentAt, () => Clock.Now.UtcDateTime);");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredConfigureLineAnalyzer(), new RetiredConfigureLineCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("public Timestamp SentAt { get; private set; } = null!;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("Clock.Now", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("builder.Default(", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_writes_only_initializers_that_compile()
    {
        var source = Source("""
            builder.Default(c => c.Limit, 0);
                    builder.Default(c => c.Closed, false);
                    builder.Default(c => c.OpenedAt, () => Clock.Now);
                    builder.Default(c => c.SentAt, () => Clock.Now.UtcDateTime);
            """);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new RetiredConfigureLineAnalyzer(), new RetiredConfigureLineCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("public int Limit { get; private set; }\n", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("public DateTime OpenedAt { get; private set; } = Clock.Now.UtcDateTime;", fixed_, StringComparison.Ordinal);
        Assert.Contains("public Timestamp SentAt { get; private set; } = null!;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("= false", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("builder.Default(", fixed_, StringComparison.Ordinal);
    }
}
