using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK192 quick-fix on what a <c>References</c> and the app's rules say anyway: <c>Reference(…).OnDelete(…)</c>
///     goes with its statement, and a <c>HasColumnName</c> the app's <c>ColumnNames</c> gives comes out of its chain.
/// </summary>
public class ConventionRestatedReferenceCodeFixTests
{
    private static string Source(string configure, string rules) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fleet;
        public sealed class Company : Aggregate<Guid>
        {
            private Company() { }
        }
        public sealed class Card : Aggregate<Guid>
        {
            private Card() { }
            public References<Company> Provider { get; private set; }
            public string Number { get; private set; } = "";
            public static void Configure(EntityTypeBuilder<Card> builder)
            {
                builder.ToTable("Cards");
                {{configure}}
            }
        }
        public static class Rules
        {
            public static void Conventions(ModelConfigurationBuilder c) => {{rules}}
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(
            new ConventionRestatedAnalyzer(), new ConventionRestatedCodeFixProvider(), "RASK192", source,
            "Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    [Fact]
    public async Task The_RASK192_fix_deletes_a_reference_whose_on_delete_is_the_apps_rule()
    {
        var source = Source("builder.Reference(c => c.Provider).OnDelete(DeleteBehavior.Restrict);", "c.DeleteBehavior(others: DeleteBehavior.Restrict);");

        var fixed_ = await Fix(source);

        Assert.DoesNotContain("builder.Reference(", fixed_, StringComparison.Ordinal);
        Assert.Contains("builder.ToTable(\"Cards\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK192_fix_takes_a_column_name_the_apps_rule_gives_out_of_its_chain()
    {
        var source = Source("builder.Property(c => c.Number).HasColumnName(\"number\").HasMaxLength(20);", "c.ColumnNames(n => n.CamelCase);");

        var fixed_ = await Fix(source);

        Assert.Contains("builder.Property(c => c.Number).HasMaxLength(20);", fixed_, StringComparison.Ordinal);
    }
}
