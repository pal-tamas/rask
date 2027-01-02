using System.Text.RegularExpressions;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK325 quick-fix: a unique index over one property — and the tenant — declared through the builder becomes what
///     the property's value object says of itself, <c>Unique</c> or <c>Unique&lt;Tenant&gt;</c> as the last of its base
///     types, the line goes, and <c>Rask.Values</c> is imported. A property of a plain type gets no fix.
/// </summary>
public sealed class BuilderUniqueCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string configure) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Package;
        public sealed partial record DriverName(string Value) : Rask.Values.Text(Value);
        public sealed partial record DriverCode(string Value) : Rask.Values.Text(Value); // the code
        public sealed partial record DriverNote(string Value) : Rask.Values.Text(Value);
        public sealed class Station : Aggregate<Guid>
        {
            private Station() { }
        }
        public sealed class Depot : Aggregate<Guid>
        {
            private Depot() { }
        }
        public sealed class Driver : Aggregate<Guid>, IBelongsTo<Station>
        {
            private Driver() { }
            public Guid? TenantId { get; private set; }
            public DriverName Name { get; private set; } = null!;
            public DriverCode Code { get; private set; } = null!;
            public DriverNote? Note { get; private set; }
            public string Badge { get; private set; } = "";
            public BelongsTo<Depot> Depot { get; private set; }
            public static void Configure(EntityTypeBuilder<Driver> b)
            {
                {{configure}}
                b.Property(x => x.Badge).HasMaxLength(9);
            }
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new BuilderUniqueAnalyzer(), new BuilderUniqueCodeFixProvider(), "RASK325", source, Assemblies);

    [Fact]
    public async Task The_RASK325_fix_says_Unique_of_the_tenant_on_the_value_object_and_deletes_the_line()
    {
        var source = Source("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();");

        var fixed_ = await Fix(source);

        Assert.Matches(@"record DriverName\(string Value\) : Rask\.Values\.Text\(Value\),\s*Unique<Station>;", fixed_);
        Assert.Contains("public DriverName Name { get; private set; } = null!;", fixed_, StringComparison.Ordinal);
        Assert.DoesNotContain("HasIndex", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(x => x.Badge).HasMaxLength(9);", fixed_, StringComparison.Ordinal);
        Assert.Matches(@"using\s+Rask\.Values;", fixed_);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Code).IsUnique();", @"record DriverCode\(string Value\) : Rask\.Values\.Text\(Value\),\s*Unique;")]
    [InlineData("b.HasIndex(x => x.Note).IsUnique().HasDatabaseName(\"ix_note\");", @"record DriverNote\(string Value\) : Rask\.Values\.Text\(Value\),\s*Unique;")]
    public async Task The_RASK325_fix_says_Unique_on_the_value_object_when_the_index_has_no_tenant(string configure, string expected)
    {
        var source = Source(configure);

        var fixed_ = await Fix(source);

        Assert.Matches(expected, fixed_);
        Assert.DoesNotContain("HasIndex", fixed_, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(fixed_, @"using\s+Rask\.Values;"));
    }

    [Fact]
    public async Task The_fixed_source_is_no_longer_RASK325()
    {
        var fixed_ = await Fix(Source("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();"));

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new BuilderUniqueAnalyzer(), fixed_, Assemblies);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK325");
    }

    [Fact]
    public async Task The_RASK325_fix_keeps_the_trailing_comment_of_the_value_objects_line_after_the_marker()
    {
        var fixed_ = await Fix(Source("b.HasIndex(x => x.Code).IsUnique();"));

        Assert.Matches(@"Unique;\s*// the code", fixed_);
    }

    [Fact]
    public async Task The_RASK325_fix_is_not_offered_for_a_property_of_a_plain_type()
    {
        var source = Source("b.HasIndex(x => x.Badge).IsUnique();");

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new BuilderUniqueAnalyzer(), new BuilderUniqueCodeFixProvider(), "RASK325", source, Assemblies);

        Assert.False(offered);
    }

    // A value and a key to another aggregate is Unique<Depot> on the value: said, but the fix writes only Unique and
    // Unique<Tenant>. (Two values of the row are no RASK325 at all: no value object could say that index.)
    [Fact]
    public async Task The_RASK325_fix_is_not_offered_for_an_index_over_a_value_and_a_reference()
    {
        var source = Source("b.HasIndex(x => new { x.Depot, x.Code }).IsUnique();");

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new BuilderUniqueAnalyzer(), new BuilderUniqueCodeFixProvider(), "RASK325", source, Assemblies);

        Assert.False(offered);
    }
}
