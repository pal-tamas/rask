using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK192 under the app's own rules: a <c>ToTable</c> or <c>HasColumnName</c> equal to what its
///     <c>c.TableNames(…)</c> / <c>c.ColumnNames(…)</c> name, and a <c>Reference(x =&gt; x.Y).OnDelete(…)</c> equal to what a
///     <c>References</c> does by itself (<c>NoAction</c>, or the app's <c>DeleteBehavior(others: …)</c>).
/// </summary>
public sealed class ConventionRestatedAppRulesTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string configure, string rules = "", string company = "") =>
        ModelStateAnalyzerHarness.RunAsync(new ConventionRestatedAnalyzer(), $$"""
            using System;
            using System.Collections.Generic;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Fleet;
            public sealed record Odometer(int Start, int End);
            public sealed class Company : Aggregate<Guid>
            {
                private Company() { }
                {{company}}
            }
            public sealed class DeliveryNote : Aggregate<Guid>
            {
                private DeliveryNote() { }
                public DateTime CountedAt { get; private set; }
                public string VATNumber { get; private set; } = "";
                public Odometer Km { get; private set; } = null!;
                public References<Company>? Company { get; private set; }
                public References<Company> Payer { get; private set; }
                public static void Configure(EntityTypeBuilder<DeliveryNote> b)
                {
                    {{configure}}
                }
            }
            public static class Rules
            {
                public static void Conventions(ModelConfigurationBuilder c)
                {
                    {{rules}}
                }
            }
            """);

    [Theory]
    [InlineData("c.TableNames(t => t.Class);", "b.ToTable(\"DeliveryNote\");")]
    [InlineData("c.TableNames(t => t.Plural);", "b.ToTable(\"DeliveryNotes\");")]
    [InlineData("c.TableNames(t => t.AsDeclared);", "b.ToTable(\"DeliveryNote\");")]
    [InlineData("c.TableNames(t => t.SnakeCase);", "b.ToTable(\"delivery_note\");")]
    [InlineData("c.TableNames(t => t.CamelCase);", "b.ToTable(\"deliveryNote\");")]
    [InlineData("c.ColumnNames(n => n.CamelCase);", "b.Property(x => x.CountedAt).HasColumnName(\"countedAt\");")]
    [InlineData("c.ColumnNames(n => n.CamelCase);", "b.Property(x => x.VATNumber).HasColumnName(\"vatNumber\");")]
    [InlineData("c.ColumnNames(n => n.CamelCase);", "b.Property(x => x.Company).HasColumnName(\"companyId\");")]
    [InlineData("c.ColumnNames(n => n.CamelCase);", "b.ComplexProperty(x => x.Km).Property(k => k.Start).HasColumnName(\"kmStart\");")]
    [InlineData("c.ColumnNames(n => n.AsDeclared);", "b.Property(x => x.CountedAt).HasColumnName(\"CountedAt\");")]
    [InlineData("c.ColumnNames(n => n.AsDeclared);", "b.ComplexProperty(x => x.Km).Property(k => k.Start).HasColumnName(\"Km_Start\");")]
    public async Task A_name_the_apps_own_rule_gives_anyway_is_RASK192(string rules, string configure)
    {
        var diagnostics = await Analyzed(configure, rules);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK192", diagnostic.Id);
        Assert.Contains(rules.Contains("Table", StringComparison.Ordinal) ? "TableNames" : "ColumnNames", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("c.TableNames(t => t.Class);", "b.ToTable(\"delivery_notes\");")]
    [InlineData("c.ColumnNames(n => n.CamelCase);", "b.Property(x => x.CountedAt).HasColumnName(\"counted_at\");")]
    [InlineData("c.ColumnNames(n => n.CamelCase);", "b.Property(x => x.Company).HasColumnName(\"company\");")]
    [InlineData("c.ColumnNames(n => n.Path.Count > 1 ? n.SnakeCase : n.CamelCase);", "b.Property(x => x.CountedAt).HasColumnName(\"countedAt\");")]
    [InlineData("c.ColumnNames(n => n.CamelCase); c.ConstraintNames(_ => null);", "b.HasIndex(x => x.CountedAt).HasDatabaseName(\"ix_delivery_notes_counted_at\");")]
    public async Task A_name_the_apps_rule_does_not_give_or_one_it_cannot_read_is_left_alone(string rules, string configure)
    {
        var diagnostics = await Analyzed(configure, rules);

        var flagged = diagnostics.Where(static d => d.Id == "RASK192").ToList();

        Assert.Empty(flagged);
    }

    [Fact]
    public async Task A_belongs_to_named_as_rasks_own_rule_names_its_key_is_RASK192()
    {
        var diagnostics = await Analyzed("b.Property(x => x.Company).HasColumnName(\"company_id\");");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(".HasColumnName(\"company_id\")", diagnostic.Flagged());
    }

    [Theory]
    [InlineData("", "b.Reference(x => x.Company).OnDelete(DeleteBehavior.NoAction);")]
    [InlineData("", "b.Reference(x => x.Payer).OnDelete(DeleteBehavior.NoAction);")]
    [InlineData("c.DeleteBehavior(others: DeleteBehavior.Restrict);", "b.Reference(x => x.Payer).OnDelete(DeleteBehavior.Restrict);")]
    [InlineData("c.DeleteBehavior(DeleteBehavior.Restrict);", "b.Reference(x => x.Payer).OnDelete(DeleteBehavior.Restrict);")]
    [InlineData("c.DeleteBehavior(children: DeleteBehavior.ClientCascade, others: DeleteBehavior.Restrict);", "b.Reference(x => x.Company).OnDelete(DeleteBehavior.Restrict);")]
    public async Task A_reference_that_deletes_as_a_belongs_to_does_anyway_is_RASK192(string rules, string configure)
    {
        var diagnostics = await Analyzed(configure, rules);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK192", diagnostic.Id);
        Assert.StartsWith(".OnDelete(", diagnostic.Flagged(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "b.Reference(x => x.Payer).OnDelete(DeleteBehavior.Restrict);", "")]
    [InlineData("c.DeleteBehavior(others: DeleteBehavior.Restrict);", "b.Reference(x => x.Payer).OnDelete(DeleteBehavior.NoAction);", "")]
    [InlineData("", "b.Reference(x => x.Payer).OnDelete(DeleteBehavior.NoAction, \"The company pays a note.\");", "")]
    [InlineData("", "b.Reference(x => x.Payer).OnDelete(DeleteBehavior.NoAction);", "public List<DeliveryNote> Notes { get; } = [];")]
    public async Task A_reference_that_deletes_otherwise_or_says_a_sentence_is_left_alone(string rules, string configure, string company)
    {
        var diagnostics = await Analyzed(configure, rules, company);

        var flagged = diagnostics.Where(static d => d.Id == "RASK192").ToList();

        Assert.Empty(flagged);
    }
}
