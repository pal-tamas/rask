using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK303 quick-fix: the attribute goes on the member or class the <c>Configure</c> line is about, after its doc
///     comment and its other attributes, and the line goes; Fix all does every one of a document.
/// </summary>
public class MemberAttributeCodeFixTests
{
    private static string Source(string configure) => $$"""
        using System;
        using System.ComponentModel.DataAnnotations;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fuel;
        public static class CompanyTexts
        {
            public const string NameTaken = "Ilyen néven már létezik cég.";
        }
        public sealed class Tenant : Aggregate<Guid>
        {
            private Tenant() { }
        }
        /// <summary>A company of a partner.</summary>
        public sealed class Company : Aggregate<Guid>, IBelongsTo<Tenant>
        {
            private Company() { }

            public Guid TenantId { get; private set; }

            /// <summary>What it is called.</summary>
            [Display(Name = "Megnevezés")]
            public string Name { get; private set; } = "";

            /// <summary>How many it may hold.</summary>
            public int Limit { get; private set; }

            public BelongsTo<Tenant>? Owner { get; private set; }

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
    public async Task The_RASK303_fix_writes_unique_after_the_members_attributes_and_drops_the_index()
    {
        var source = Source("builder.HasIndex(c => new { c.Name, c.TenantId }).IsUnique(CompanyTexts.NameTaken);");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new MemberAttributeAnalyzer(), new MemberAttributeCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("""
                /// <summary>What it is called.</summary>
                [Display(Name = "Megnevezés")]
                [Unique(CompanyTexts.NameTaken)]
                public string Name { get; private set; } = "";
            """.ReplaceLineEndings("\n"), fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("HasIndex", fixed_, StringComparison.Ordinal);
        Assert.Contains("builder.ToTable(\"Company\");", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK303_fix_writes_default_under_the_doc_comment_of_a_member_with_no_attribute()
    {
        var source = Source("builder.Default(c => c.Limit, 10000);");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new MemberAttributeAnalyzer(), new MemberAttributeCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("""
                /// <summary>How many it may hold.</summary>
                [Default(10000)]
                public int Limit { get; private set; }
            """.ReplaceLineEndings("\n"), fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("builder.Default(", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_RASK303_fix_writes_in_use_on_the_class_under_its_doc_comment()
    {
        var source = Source("builder.WhenReferenced(\"A cég használatban van.\");");

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAsync(
            new MemberAttributeAnalyzer(), new MemberAttributeCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("""
            /// <summary>A company of a partner.</summary>
            [InUse("A cég használatban van.")]
            public sealed class Company
            """.ReplaceLineEndings("\n"), fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.DoesNotContain("WhenReferenced", fixed_, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Fix_all_moves_every_line_of_the_document_onto_its_member_and_class()
    {
        var source = Source("""
            builder.HasIndex(c => new { c.Name, c.TenantId }).IsUnique(CompanyTexts.NameTaken);
                    builder.Default(c => c.Limit, 10000);
                    builder.Reference(c => c.Owner).WhenMissing("Nincs ilyen partner.");
                    builder.WhenReferenced("A cég használatban van.");
                    builder.WhenMissing("Nincs ilyen cég.");
            """);

        var fixed_ = await CodeFixHarness.ApplyAnalyzerFixAllAsync(
            new MemberAttributeAnalyzer(), new MemberAttributeCodeFixProvider(), "RASK303", source, Assemblies);

        Assert.Contains("[Unique(CompanyTexts.NameTaken)]", fixed_, StringComparison.Ordinal);
        Assert.Contains("[Default(10000)]", fixed_, StringComparison.Ordinal);
        Assert.Contains("[Missing(\"Nincs ilyen partner.\")]\n    public BelongsTo<Tenant>? Owner", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("[InUse(\"A cég használatban van.\")]\n[Missing(\"Nincs ilyen cég.\")]\npublic sealed class Company", fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("""
                public static void Configure(EntityTypeBuilder<Company> builder)
                {
                    builder.ToTable("Company");
                }
            """.ReplaceLineEndings("\n"), fixed_.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }
}
