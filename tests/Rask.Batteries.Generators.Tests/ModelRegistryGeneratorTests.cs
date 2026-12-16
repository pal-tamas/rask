using System.Globalization;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// Drives <see cref="ModelRegistryGenerator"/> over hand-written entities.
/// </summary>
public class ModelRegistryGeneratorTests
{
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source, new ModelRegistryGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void Two_entities_sharing_a_simple_name_in_two_namespaces_still_compile()
    {
        // The regression: the registry named its locals after the simple name, so both declared `__product`.
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop.Catalog { public sealed class Product : Aggregate<Guid> {
                public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; }
                public new void Delete() => base.Delete();
            } }
            namespace Shop.Archive { public sealed class Product : Aggregate<Guid> {
                public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; }
                public new void Delete() => base.Delete();
            } }
            """);

        // RASK090 at each declaration: both would be db.Products. The mapping is unaffected — only the
        // named set is refused.
        Assert.All(run.Diagnostics, d => Assert.Equal("RASK090", d.Id));
        Assert.Empty(run.GeneratedCompileErrors());
    }

    // ---- named sets on DbContext --------------------------------------------------------------------

    [Theory]
    [InlineData("Order", "Orders")]
    [InlineData("OrderLine", "OrderLines")]
    [InlineData("Address", "Addresses")]
    [InlineData("Box", "Boxes")]
    [InlineData("Quiz", "Quizes")]   // the rule, not English — a doubled consonant is exactly the guess it refuses
    [InlineData("Batch", "Batches")]
    [InlineData("Dish", "Dishes")]
    [InlineData("Category", "Categories")]
    [InlineData("Day", "Days")]
    [InlineData("Person", "Persons")]
    public void A_set_is_named_by_the_documented_rule(string type, string set)
    {
        var run = Run($$"""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class {{type}} : Aggregate<Guid> { }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());

        var sets = run.GeneratedSource("__RaskDbSets.Shop");
        Assert.Contains($"> {set} => db.Set<global::Shop.{type}>();", sets, StringComparison.Ordinal);
    }

    [Fact]
    public void A_child_entity_gets_a_set_too_because_it_is_in_the_write_context()
    {
        var run = Run("""
            using System;
            using System.Collections.Generic;
            using Rask.Data;
            namespace Shop;
            public sealed class Order : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private readonly List<OrderLine> _lines = [];
                public IReadOnlyCollection<OrderLine> Lines => _lines;

                public new void Delete() => base.Delete();
            }
            public sealed class OrderLine : Entity<Guid> { }
            """);

        Assert.Empty(run.Diagnostics);

        // A child is not writable on its own, but it IS a table in this context — so Set<T>() reaches it, and
        // so does the named accessor. The border is about writes, not about what the context maps.
        var sets = run.GeneratedSource("__RaskDbSets.Shop");
        Assert.Contains("Orders => db.Set<global::Shop.Order>();", sets, StringComparison.Ordinal);
        Assert.Contains("OrderLines => db.Set<global::Shop.OrderLine>();", sets, StringComparison.Ordinal);
    }

    [Fact]
    public void An_internal_entity_gets_an_internal_set()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            internal sealed class Ledger : Aggregate<Guid> {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public new void Delete() => base.Delete();
            }
            """);

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());

        // A public accessor returning DbSet<internal> would not compile, and would promise callers a type they
        // cannot name.
        Assert.Contains(
            "internal global::Microsoft.EntityFrameworkCore.DbSet<global::Shop.Ledger> Ledgers",
            run.GeneratedSource("__RaskDbSets.Shop"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_DbContext_already_declares_is_RASK090_and_generates_nothing()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class SaveChange : Aggregate<Guid> {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public new void Delete() => base.Delete();
            }
            """);

        // db.SaveChanges would compile and silently mean DbContext.SaveChanges — a member on the type itself
        // always wins over an extension member — so the accessor is refused rather than emitted.
        var diagnostic = Assert.Single(run.Diagnostics);
        Assert.Equal("RASK090", diagnostic.Id);
        Assert.Contains("DbContext already declares 'SaveChanges'", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void Both_sides_of_a_set_name_clash_are_reported_where_they_are_declared()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop.Catalog { public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; } public sealed class Product : Aggregate<Guid> {
                public new void Delete() => base.Delete();
            } }
            namespace Shop.Archive { public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; } public sealed class Product : Aggregate<Guid> {
                public new void Delete() => base.Delete();
            } }
            """);

        // Reported at BOTH declarations: an author looking at either one has to see why db.Products is missing.
        Assert.Equal(2, run.Diagnostics.Count());
        Assert.All(run.Diagnostics, d => Assert.Equal("RASK090", d.Id));
        Assert.All(
            run.Diagnostics,
            d => Assert.Contains("'Product' want it too", d.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [Fact]
    public void A_Configure_that_is_an_instance_method_is_RASK072()
    {
        var run = Run("""
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Shop;
            public sealed class Product : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public void Configure(EntityTypeBuilder<Product> builder) { }

                public new void Delete() => base.Delete();
            }
            """);

        var diagnostic = Assert.Single(run.Diagnostics);
        Assert.Equal("RASK072", diagnostic.Id);
        Assert.Contains("is an instance method", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_strongly_typed_id_with_two_values_is_RASK073()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public readonly record struct PairId(Guid Left, Guid Right);
            public sealed class Pair : Aggregate<PairId> {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                public new void Delete() => base.Delete();
            }
            """);

        var diagnostic = Assert.Single(run.Diagnostics);
        Assert.Equal("RASK073", diagnostic.Id);
        Assert.Contains("2 public properties", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_value_value_object_inside_another_maps_in_an_app_that_imports_nothing_itself()
    {
        // Inside a value object the registry names the value's column with HasColumnName, an extension method.
        // The app below has no implicit usings and never imports EF Core, so the generated file has to bring
        // the namespace itself.
        var run = Run("""
            namespace Shop;
            public sealed record Currency(string Value);
            public sealed class Money
            {
                private Money() { }
                public decimal Amount { get; private set; }
                public Currency Currency { get; private set; } = null!;
            }
            public sealed class Customer : global::Rask.Data.Aggregate<global::System.Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Customer() { }
                public Money Limit { get; private set; } = null!;

                public new void Delete() => base.Delete();
            }
            """);

        var registry = run.GeneratedSource("__RaskModelRegistry");

        // Compiling is all this one proves — that the namespace is there. That the mapping BUILDS a model and
        // round-trips is NestedOneValueValueObjectTests in Rask.Data.Tests, on a real database: a mapping EF Core
        // refuses at startup compiles just as well (#1244).
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "ValueObjectColumn.Held(global::Rask.Data.ValueObjectColumn.Map(b0.Property(x => x.Currency), (global::Shop.Currency v) => v.Value), \"Limit_Currency\");",
            registry,
            StringComparison.Ordinal);
    }

    [Fact]
    public void PerTenant_of_int_registers_its_key_type_beside_the_traits()
    {
        var run = Run("""
            using Rask.Data;
            namespace Shop;
            public sealed class Kiosk : Aggregate<int>
            {
                public BelongsTo<IntTenant> Tenant { get; }

                public global::Rask.Values.Moment CreatedAt { get; }

                private Kiosk() { }
                public string Name { get; private set; } = "";
            }
            public sealed class IntTenant : Rask.Data.Aggregate<int> { }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Declare(typeof(global::Shop.Kiosk), (global::Rask.Data.TraitSet)133);", conventions, StringComparison.Ordinal);
        Assert.Contains("DeclareTenantKey(typeof(global::Shop.Kiosk), typeof(int));", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void An_account_that_belongs_to_a_typed_tenant_names_it_and_is_not_partitioned()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop
            {
                public readonly partial record struct TenantId(Guid Value);
                public readonly partial record struct UserId(Guid Value);
                public sealed class Tenant : TenantAggregate<TenantId> { }
                public sealed partial class User : Rask.Auth.UserAggregate<UserId>
                {
                    public BelongsTo<Tenant>? Tenant { get; }
                }
            }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        // The account's generated CreatedAt and UpdatedAt, its Version and public Delete() (1 | 2 | 4 | 32), and no tenant partition.
        Assert.Contains("Declare(typeof(global::Shop.User), (global::Rask.Data.TraitSet)39);", conventions, StringComparison.Ordinal);
        Assert.Contains("DeclareTenant(typeof(global::Shop.User), typeof(global::Shop.Tenant));", conventions, StringComparison.Ordinal);
        Assert.Contains("DeclareTenantKey(typeof(global::Shop.User), typeof(global::Shop.TenantId));", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void An_entity_that_is_not_an_aggregate_says_its_timestamps_as_a_child()
    {
        var run = Run("""
            using Rask.Data;
            namespace Shop;
            public sealed class Ledger : Entity<long> { public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; } private Ledger() { } }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Declare(typeof(global::Shop.Ledger), (global::Rask.Data.TraitSet)3);", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_value_value_object_is_a_converted_scalar_at_every_depth_under_the_column_its_path_names()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed record Sku(string Value);
            public readonly record struct Weight(int Value);
            public sealed record Label(Sku Code, Sku? Alias, Weight? Tare, int Copies);
            public sealed class Route
            {
                private Route() { }
                public Label Label { get; private set; } = null!;
                public string Carrier { get; private set; } = "";
            }
            public sealed class Parcel : Aggregate<Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Parcel() { }
                public Sku Sku { get; private set; } = new("");
                public Label Label { get; private set; } = null!;
                public Route Route { get; private set; } = null!;

                public new void Delete() => base.Delete();
            }
            """);

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ValueObjectColumn.Map(__Shop_Parcel.Property(x => x.Sku), (global::Shop.Sku v) => v.Value);", registry, StringComparison.Ordinal);
        Assert.Contains("ValueObjectColumn.Held(global::Rask.Data.ValueObjectColumn.Map(b0.Property(x => x.Code), (global::Shop.Sku v) => v.Value), \"Label_Code\");", registry, StringComparison.Ordinal);
        Assert.Contains("ValueObjectColumn.Held(global::Rask.Data.ValueObjectColumn.Map(b0.Property(x => x.Alias), (global::Shop.Sku v) => v.Value), \"Label_Alias\");", registry, StringComparison.Ordinal);
        Assert.Contains("ValueObjectColumn.Held(global::Rask.Data.ValueObjectColumn.Map(b0.Property(x => x.Tare), (global::Shop.Weight v) => v.Value), \"Label_Tare\");", registry, StringComparison.Ordinal);
        Assert.Contains("ValueObjectColumn.Held(global::Rask.Data.ValueObjectColumn.Map(b1.Property(x => x.Code), (global::Shop.Sku v) => v.Value), \"Route_Label_Code\");", registry, StringComparison.Ordinal);
        Assert.DoesNotContain(".Property(v => v.Value)", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_value_value_object_the_entity_holds_is_a_converted_scalar_and_a_larger_one_stays_complex()
    {
        var run = Run("""
            namespace Shop;
            public sealed record Email(string Value);
            public sealed record Money(decimal Amount, string Currency);
            public sealed class Customer : global::Rask.Data.Aggregate<global::System.Guid>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Customer() { }
                public Email Contact { get; private set; } = null!;
                public Email? Backup { get; private set; }
                public Money Limit { get; private set; } = null!;

                public new void Delete() => base.Delete();
            }
            """);

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Rask.Data.ValueObjectColumn.Map(", registry, StringComparison.Ordinal);
        Assert.Contains("Property(x => x.Contact), (global::Shop.Email v) => v.Value);", registry, StringComparison.Ordinal);
        Assert.Contains("Property(x => x.Backup), (global::Shop.Email v) => v.Value);", registry, StringComparison.Ordinal);
        Assert.Contains(".ComplexProperty(x => x.Limit", registry, StringComparison.Ordinal);
        Assert.DoesNotContain(".ComplexProperty(x => x.Contact", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void A_get_only_ArchivedAt_registers_the_archive_and_its_backing_field()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                public Moment? ArchivedAt { get; }
            }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ConventionRegistry.Declare(typeof(global::Shop.Bay), (global::Rask.Data.TraitSet)1028);", conventions, StringComparison.Ordinal);
        Assert.Contains("ConventionRegistry.DeclareArchivedAt(typeof(global::Shop.Bay),", conventions, StringComparison.Ordinal);
        Assert.Contains("Name = \"<ArchivedAt>k__BackingField\")]", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void Declared_stamps_start_at_the_unset_instant_through_their_backing_fields()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed partial record ShelvedAt(DateTime Value) : Moment(Value);
            public sealed class Bay : Aggregate<Guid>
            {
                public Moment CreatedAt { get; }
                private ShelvedAt UpdatedAt { get; }
            }
            public sealed class Dock : Aggregate<Guid>
            {
                public DateTime CreatedAt { get; private set; }
            }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ConventionRegistry.DeclareUnsetStamps(typeof(global::Shop.Bay), static (row, unset) =>", conventions, StringComparison.Ordinal);
        Assert.Contains("((global::Shop.Bay)row) ??= unset;", conventions, StringComparison.Ordinal);
        Assert.Contains("((global::Shop.Bay)row) ??= new global::Shop.ShelvedAt(unset.Utc.UtcDateTime);", conventions, StringComparison.Ordinal);
        Assert.Contains("Name = \"<CreatedAt>k__BackingField\")]", conventions, StringComparison.Ordinal);
        Assert.Contains("Name = \"<UpdatedAt>k__BackingField\")]", conventions, StringComparison.Ordinal);
        Assert.DoesNotContain("DeclareUnsetStamps(typeof(global::Shop.Dock)", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void A_private_ArchivedAt_of_the_apps_own_moment_is_mapped_as_its_instant_by_its_name()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed partial record ShelvedAt(DateTime Value) : Moment(Value);
            public sealed class Bay : Aggregate<Guid>
            {
                private ShelvedAt? ArchivedAt { get; }
                public ShelvedAt CreatedAt { get; }
            }
            """);

        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(".Property<global::Shop.ShelvedAt>(\"ArchivedAt\"), (global::Shop.ShelvedAt v) => v.Utc.UtcDateTime)", registry, StringComparison.Ordinal);
        Assert.Contains(".Property(x => x.CreatedAt), (global::Shop.ShelvedAt v) => v.Utc.UtcDateTime)", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void An_ArchivedAt_with_a_private_setter_is_an_archive_too()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                public Moment? ArchivedAt { get; private set; }
            }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ConventionRegistry.DeclareArchivedAt(typeof(global::Shop.Bay),", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void An_ArchivedAt_typed_Moment_is_an_archive_and_is_written_as_the_type_it_declares()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                public Moment? ArchivedAt { get; }
            }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ConventionRegistry.Declare(typeof(global::Shop.Bay), (global::Rask.Data.TraitSet)1028);", conventions, StringComparison.Ordinal);
        Assert.Contains("private static extern ref global::Rask.Values.Moment? __ArchivedAtField", conventions, StringComparison.Ordinal);
    }

    [Fact]
    public void An_ArchivedAt_of_another_type_is_no_archive()
    {
        var run = RunWithCore("""
            using System;
            using Rask.Data;
            namespace Shop;
            public sealed class Bay : Aggregate<Guid>
            {
                public DateTime? ArchivedAt { get; private set; }
            }
            """);

        var conventions = run.GeneratedSource("__RaskConventions");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("ConventionRegistry.Declare(typeof(global::Shop.Bay), (global::Rask.Data.TraitSet)4);", conventions, StringComparison.Ordinal);
        Assert.DoesNotContain("DeclareArchivedAt", conventions, StringComparison.Ordinal);
    }

    private static GeneratorRun RunWithCore(string source) =>
        GeneratorHarness.Run(
            source, new ModelRegistryGenerator(), "Rask.Data", "Rask.Core", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");
}
