using Microsoft.CodeAnalysis;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     RASK325: a unique index declared through EF Core's builder on an aggregate, where the value's type would say it. An
///     index over one property that holds a value object, and the tenant beside it, carries what the quick-fix needs to make
///     the value object say <c>Unique</c>; one over a plain string asks for a value object and offers no fix; a plain EF Core
///     entity is not Rask's to say anything about.
/// </summary>
public sealed class BuilderUniqueAnalyzerTests
{
    // TA's shapes (2026-12-18), and one a unique value does say.
    private static Task<IReadOnlyList<Diagnostic>> AnalyzedShapes() =>
        ModelStateAnalyzerHarness.RunAsync(new BuilderUniqueAnalyzer(), """
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            using Rask.Values;
            namespace Fleet;

            public sealed class Shop : Aggregate<Guid>;

            public sealed partial record ChipCode(string Value) : Text(Value);

            public sealed partial record VehicleName(string Value) : Text(Value);

            public sealed partial record PartName(string Value) : Text(Value);

            public sealed class Pump : Aggregate<Guid>;

            public sealed class Pistol : Aggregate<Guid>;

            public sealed class Fueling : Aggregate<Guid>;

            public sealed class Provider : Aggregate<Guid>;

            public sealed class Vehicle : Aggregate<Guid>, IBelongsTo<Shop>
            {
                private Vehicle() { }
                public Guid? TenantId { get; private set; }
                public VehicleName LicensePlate { get; private set; } = null!;
                public VehicleName Name { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<Vehicle> b) => b.HasIndex(x => new { x.LicensePlate, x.Name }).IsUnique();
            }

            public sealed class PumpRecord : Aggregate<Guid>
            {
                private PumpRecord() { }
                public BelongsTo<Pump> Pump { get; private set; }
                public ChipCode Driver { get; private set; } = null!;
                public ChipCode Card { get; private set; } = null!;
                public int Litres { get; private set; }
                public int Counter { get; private set; }
                public DateTime At { get; private set; }
                public int Nozzle { get; private set; }
                public int Tank { get; private set; }
                public int Product { get; private set; }
                public int Price { get; private set; }
                public int Total { get; private set; }
                public int Station { get; private set; }
                public static void Configure(EntityTypeBuilder<PumpRecord> b)
                {
                    b.HasIndex(x => new { x.Pump, x.Driver, x.Card, x.Litres, x.Counter, x.At, x.Nozzle, x.Tank, x.Product, x.Price, x.Total, x.Station }).IsUnique();
                    b.HasIndex(x => new { x.Pump, x.Driver, x.Card }).IsUnique();
                }
            }

            public sealed class Split : Aggregate<Guid>
            {
                private Split() { }
                public BelongsTo<Fueling> From { get; private set; }
                public BelongsTo<Fueling> To { get; private set; }
                public PartName Part { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<Split> b) => b.HasIndex(x => new { x.From, x.To, x.Part }).IsUnique();
            }

            public sealed class Holster : Aggregate<Guid>
            {
                private Holster() { }
                public BelongsTo<Pistol> Pistol { get; private set; }
                public static void Configure(EntityTypeBuilder<Holster> b) => b.HasIndex(x => x.Pistol).IsUnique();
            }

            public sealed class Card : Aggregate<Guid>
            {
                private Card() { }
                public BelongsTo<Provider> Provider { get; private set; }
                public ChipCode Number { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<Card> b) => b.HasIndex(x => new { x.Provider, x.Number }).IsUnique();
            }
            """);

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
    public async Task A_unique_index_over_a_value_object_and_the_tenant_is_RASK325_naming_the_value_object_to_say_Unique_of_the_tenant()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Name, x.TenantId }).IsUnique();");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Equal("b.HasIndex(x => new { x.Name, x.TenantId })", diagnostic.Flagged());
        Assert.Contains("say Unique<Shop> on DriverName instead", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Equal("DriverName", diagnostic.Properties[BuilderUniqueAnalyzer.PropertyKey]);
        Assert.Equal("Shop", diagnostic.Properties[BuilderUniqueAnalyzer.TenantKey]);
        Assert.Equal("DriverName", Assert.Single(diagnostic.AdditionalLocations).SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(diagnostic.AdditionalLocations[0].SourceSpan));
    }

    [Fact]
    public async Task A_unique_index_over_a_value_object_alone_is_RASK325_naming_the_value_object_to_say_Unique()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => x.Name).IsUnique().HasDatabaseName(\"ix_name\");");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal(BuilderUniqueAnalyzer.Id, diagnostic.Id);
        Assert.Contains("The unique index over Name of 'Driver' is declared through the builder", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("say Unique on DriverName instead", diagnostic.GetMessage(), StringComparison.Ordinal);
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
        Assert.Contains("hold Code in a value object that says Unique instead — a string cannot say it", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.False(diagnostic.Properties.ContainsKey(BuilderUniqueAnalyzer.PropertyKey));
        Assert.False(diagnostic.Properties.ContainsKey(BuilderUniqueAnalyzer.TenantKey));
        Assert.Empty(diagnostic.AdditionalLocations);
    }

    [Fact]
    public async Task A_unique_index_over_a_plain_string_and_the_tenant_asks_for_a_value_object_saying_Unique_of_the_tenant()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Code, x.TenantId }).IsUnique();");

        var diagnostic = Assert.Single(diagnostics);

        Assert.Contains("hold Code in a value object that says Unique<Shop> instead — a string cannot say it", diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.Empty(diagnostic.AdditionalLocations);
    }

    // docs/domain.md: an index no one property says stays EF's own. Two values of the row are no value object's to say.
    [Fact]
    public async Task A_unique_index_over_two_values_of_the_row_is_no_RASK325()
    {
        var diagnostics = await Analyzed("b.HasIndex(x => new { x.Code, x.Badge }).IsUnique();");

        var driver = diagnostics.Where(static d => d.GetMessage().Contains("'Driver'", StringComparison.Ordinal));

        Assert.Empty(driver);
    }

    // TA's shapes (2026-12-18): a record kept once over twelve columns, a pump and two chip codes, two references to one
    // aggregate and a part, a one-to-one reference, and two values of one value object — none is a Unique<…> form's.
    [Theory]
    [InlineData("'PumpRecord'")]
    [InlineData("'Split'")]
    [InlineData("'Holster'")]
    [InlineData("'Vehicle'")]
    public async Task A_unique_index_no_unique_value_could_say_is_no_RASK325(string entity)
    {
        var diagnostics = await AnalyzedShapes();

        var flagged = diagnostics.Where(d => d.GetMessage().Contains(entity, StringComparison.Ordinal));

        Assert.Empty(flagged);
    }

    // One value and a key to another aggregate is Unique<Provider> on the value: said, with no fix (the fix writes the
    // tenant's form only).
    [Fact]
    public async Task A_unique_index_over_a_value_and_a_reference_is_RASK325_naming_the_reference_in_the_form_with_no_fix()
    {
        var diagnostics = await AnalyzedShapes();

        var card = Assert.Single(diagnostics, static d => d.GetMessage().Contains("'Card'", StringComparison.Ordinal));

        Assert.Contains("say Unique<Provider> on ChipCode instead", card.GetMessage(), StringComparison.Ordinal);
        Assert.False(card.Properties.ContainsKey(BuilderUniqueAnalyzer.PropertyKey));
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
