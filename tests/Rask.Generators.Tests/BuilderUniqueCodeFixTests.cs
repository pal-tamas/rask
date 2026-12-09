using System.Text.RegularExpressions;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK312 quick-fix: a unique index over one property — and the tenant — declared through the builder becomes the
///     property's type, <c>Unique&lt;T&gt;</c> or <c>Unique&lt;T, Tenant&gt;</c>, the line goes, and <c>Rask.Values</c> is
///     imported.
/// </summary>
public sealed class BuilderUniqueCodeFixTests
{
    private static readonly string[] Assemblies =
        ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational"];

    private static string Source(string configure) => $$"""
        using System;
        using Microsoft.EntityFrameworkCore;
        using Microsoft.EntityFrameworkCore.Metadata.Builders;
        using Rask.Data;
        namespace Fuel;
        public sealed partial record DriverName(string Value) : Rask.Values.Text(Value);
        public sealed class Station : Aggregate<Guid>
        {
            private Station() { }
        }
        public sealed class Driver : Aggregate<Guid>, IBelongsTo<Station>
        {
            private Driver() { }
            public Guid? TenantId { get; private set; }
            public DriverName Name { get; private set; } = null!;
            public string Code { get; private set; } = "";
            public string? Note { get; private set; }
            public string Badge { get; private set; } = "";
            public static void Configure(EntityTypeBuilder<Driver> b)
            {
                {{configure}}
                b.Property(x => x.Badge).HasMaxLength(9);
            }
        }
        """;

    private static Task<string> Fix(string source) =>
        CodeFixHarness.ApplyAnalyzerFixAsync(new BuilderUniqueAnalyzer(), new BuilderUniqueCodeFixProvider(), "RASK312", source, Assemblies);

    [Fact]
    public async Task The_RASK312_fix_makes_the_property_unique_within_the_tenant_and_deletes_the_line()
    {
        var source = Source("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();");

        var fixed_ = await Fix(source);

        Assert.Matches(@"public Unique<DriverName,\s*Station> Name \{ get; private set; \} = null!;", fixed_);
        Assert.DoesNotContain("HasIndex", fixed_, StringComparison.Ordinal);
        Assert.Contains("b.Property(x => x.Badge).HasMaxLength(9);", fixed_, StringComparison.Ordinal);
        Assert.Matches(@"using\s+Rask\.Values;", fixed_);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Code).IsUnique();", @"public Unique<string> Code \{ get; private set; \} = """";")]
    [InlineData("b.HasIndex(x => x.Note).IsUnique().HasDatabaseName(\"ix_note\");", @"public Unique<string>\? Note \{ get; private set; \}")]
    public async Task The_RASK312_fix_makes_a_property_unique_across_every_row_with_no_tenant_in_the_index(string configure, string expected)
    {
        var source = Source(configure);

        var fixed_ = await Fix(source);

        Assert.Matches(expected, fixed_);
        Assert.DoesNotContain("HasIndex", fixed_, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(fixed_, @"using\s+Rask\.Values;"));
    }

    [Fact]
    public async Task The_fixed_source_is_no_longer_RASK312()
    {
        var fixed_ = await Fix(Source("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();"));

        var diagnostics = await CodeFixHarness.AnalyzerDiagnosticsAsync(new BuilderUniqueAnalyzer(), fixed_, Assemblies);

        Assert.DoesNotContain(diagnostics, static d => d.Id == "RASK312");
    }

    [Fact]
    public async Task The_RASK312_fix_is_not_offered_for_an_index_over_two_properties()
    {
        var source = Source("b.HasIndex(x => new { x.Code, x.Badge }).IsUnique();");

        var offered = await CodeFixHarness.IsAnalyzerFixOfferedAsync(
            new BuilderUniqueAnalyzer(), new BuilderUniqueCodeFixProvider(), "RASK312", source, Assemblies);

        Assert.False(offered);
    }
}
