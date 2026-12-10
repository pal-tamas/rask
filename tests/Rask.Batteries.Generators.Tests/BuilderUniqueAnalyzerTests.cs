using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK325: a unique index declared through EF Core's builder on an aggregate, where the value's type would say it. An
///     index over one property, and the tenant beside it, carries what the quick-fix needs to make the property
///     <c>Unique&lt;T&gt;</c>; a plain EF Core entity is not Rask's to say anything about.
/// </summary>
public sealed class BuilderUniqueAnalyzerTests
{
    private static Task<IReadOnlyList<Diagnostic>> Analyzed(string configure) =>
        ModelStateAnalyzerHarness.RunAsync(new BuilderUniqueAnalyzer(), $$"""
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            using Rask.Values;
            namespace Fleet;

            public sealed partial record DriverName(string Value) : Text(Value);

            public sealed class Shop : Aggregate<Guid>;

            public sealed class Driver : Aggregate<Guid>, IBelongsTo<Shop>
            {
                private Driver() { }
                public Guid? TenantId { get; private set; }
                public DriverName Name { get; private set; } = null!;
                public string Code { get; private set; } = "";
                public string Badge { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Driver> b)
                {
                    {{configure}}
                }
            }

            public sealed class Note
            {
                public int Id { get; set; }
                public string Code { get; set; } = "";
            }

            public sealed class NotesContext(DbContextOptions<NotesContext> options) : DbContext(options)
            {
                protected override void OnModelCreating(ModelBuilder modelBuilder) =>
                    modelBuilder.Entity<Note>().HasIndex(n => n.Code).IsUnique();
            }
            """);

    [Fact]
    public async Task A_unique_index_over_a_property_and_the_tenant_is_RASK325_naming_the_unique_value_with_the_tenant()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("b.HasIndex(x => new { x.Name, x.TenantId })", diagnostic.Flagged());
        Assert.Contains("hold the value as Unique<DriverName, Shop> instead", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("Name", diagnostic.Properties[BuilderUniqueAnalyzer.PropertyKey]);
        Assert.Equal("Shop", diagnostic.Properties[BuilderUniqueAnalyzer.TenantKey]);
        Assert.Equal("Name", Assert.Single(diagnostic.AdditionalLocations).SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.AdditionalLocations[0].SourceSpan));
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Code).IsUnique();")]
    [InlineData("b.HasIndex(\"Code\").IsUnique();")]
    [InlineData("b.HasIndex(x => x.Code).IsUnique().HasDatabaseName(\"ix_code\");")]
    public async Task A_unique_index_over_one_property_alone_is_RASK325_with_no_tenant_for_the_fix(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Contains("The unique index over Code of 'Driver'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("Code", diagnostic.Properties[BuilderUniqueAnalyzer.PropertyKey]);
        Assert.False(diagnostic.Properties.ContainsKey(BuilderUniqueAnalyzer.TenantKey));
    }

    [Fact]
    public async Task A_unique_index_over_two_properties_is_RASK325_with_nothing_for_the_fix_to_wrap()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Code, x.Badge }).IsUnique();");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Contains("hold the value as Unique<T> instead", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.False(diagnostic.Properties.ContainsKey(BuilderUniqueAnalyzer.PropertyKey));
        Assert.Empty(diagnostic.AdditionalLocations);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Code);")]
    [InlineData("b.HasIndex(x => x.Code).IsUnique(false);")]
    [InlineData("b.HasIndex(x => new { x.TenantId, x.Code });")]
    public async Task An_index_that_is_not_unique_and_a_plain_ef_core_entitys_unique_index_are_left_alone(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }
}
