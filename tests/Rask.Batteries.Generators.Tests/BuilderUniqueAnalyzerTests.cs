using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK325: a unique index declared through EF Core's builder on an aggregate, where the value's type would say it. An
///     index over one property that holds a value object, and the tenant beside it, carries what the quick-fix needs to make
///     the value object say <c>IUnique</c>; one over a plain string asks for a value object and offers no fix; a plain EF Core
///     entity is not Rask's to say anything about.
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

            public sealed class Lease : Aggregate<Guid>, IInfrastructure
            {
                private Lease() { }
                public string Key { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Lease> b) => b.HasIndex(x => x.Key).IsUnique();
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
    public async Task A_unique_index_over_a_value_object_and_the_tenant_is_RASK325_naming_the_value_object_to_say_IUnique_of_the_tenant()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("b.HasIndex(x => new { x.Name, x.TenantId })", diagnostic.Flagged());
        Assert.Contains("say IUnique<Shop> on DriverName instead", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("DriverName", diagnostic.Properties[BuilderUniqueAnalyzer.PropertyKey]);
        Assert.Equal("Shop", diagnostic.Properties[BuilderUniqueAnalyzer.TenantKey]);
        Assert.Equal("DriverName", Assert.Single(diagnostic.AdditionalLocations).SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.AdditionalLocations[0].SourceSpan));
    }

    [Fact]
    public async Task A_unique_index_over_a_value_object_alone_is_RASK325_naming_the_value_object_to_say_IUnique()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => x.Name).IsUnique().HasDatabaseName(\"ix_name\");");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Contains("The unique index over Name of 'Driver' is declared through the builder", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("say IUnique on DriverName instead", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("DriverName", diagnostic.Properties[BuilderUniqueAnalyzer.PropertyKey]);
        Assert.False(diagnostic.Properties.ContainsKey(BuilderUniqueAnalyzer.TenantKey));
        Assert.Single(diagnostic.AdditionalLocations);
    }

    [Fact]
    public async Task A_unique_index_on_a_table_that_says_IInfrastructure_is_no_RASK325()
    {
        var diagnostics = await Analyzed("");

        Assert.Empty(diagnostics);
    }

    [Theory]
    [InlineData("b.HasIndex(x => x.Code).IsUnique();")]
    [InlineData("b.HasIndex(\"Code\").IsUnique();")]
    [InlineData("b.HasIndex(x => x.Code).IsUnique().HasDatabaseName(\"ix_code\");")]
    public async Task A_unique_index_over_a_plain_string_is_RASK325_asking_for_a_value_object_with_no_fix(string configure)
    {
        var diagnostics = await Analyzed(configure);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Contains("The unique index over Code of 'Driver'", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("hold Code in a value object that says IUnique instead — a string cannot say it", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.False(diagnostic.Properties.ContainsKey(BuilderUniqueAnalyzer.PropertyKey));
        Assert.False(diagnostic.Properties.ContainsKey(BuilderUniqueAnalyzer.TenantKey));
        Assert.Empty(diagnostic.AdditionalLocations);
    }

    [Fact]
    public async Task A_unique_index_over_a_plain_string_and_the_tenant_asks_for_a_value_object_saying_IUnique_of_the_tenant()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Code, x.TenantId }).IsUnique();");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Contains("hold Code in a value object that says IUnique<Shop> instead — a string cannot say it", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(diagnostic.AdditionalLocations);
    }

    [Fact]
    public async Task A_unique_index_over_two_properties_is_RASK325_with_nothing_for_the_fix_to_mark()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Code, x.Badge }).IsUnique();");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Contains("hold the value in a value object that says IUnique instead", diagnostic.GetMessage(), StringComparison.Ordinal);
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
