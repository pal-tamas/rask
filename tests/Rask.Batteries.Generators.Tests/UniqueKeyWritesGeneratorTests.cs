namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     <c>X.CreateOrUpdate(key…, create, update)</c> and <c>X.FindOrCreate(key…, create)</c>: one pair for each unique index
///     the aggregate's <c>Configure</c> declares and each property of a value object saying <c>Unique&lt;…&gt;</c>, its parameters typed and named after the
///     index's columns, the tenant's aside.
/// </summary>
public class UniqueKeyWritesGeneratorTests
{
    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            """
            using System;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            namespace Shop;
            public sealed class Company : Aggregate<Guid> { public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; } }
            public enum Source { Ta, Mol }

            """ + source,
            new ModelInputGenerator(), "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    // With the value objects' generated half, which a Text of the app's needs to compile.
    private static GeneratorRun RunWithValues(string source) =>
        GeneratorHarness.Run(
            """
            using System;
            using System.Linq.Expressions;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed class Company : Aggregate<Guid> { public global::Rask.Values.Moment CreatedAt { get; } public global::Rask.Values.Moment UpdatedAt { get; } }

            """ + source,
            [new ModelInputGenerator(), new ValueObjectFactoryGenerator()], "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void A_key_takes_its_columns_in_order_typed_and_named_after_them_and_the_tenant_from_the_ambient_one()
    {
        var run = Run("""
            public sealed class Supply : Aggregate<Guid>
            {
                public BelongsTo<Company> Tenant { get; }

                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Supply() { }
                public Source Source { get; private set; }
                public string? ExternalId { get; private set; }
                public static void Configure(EntityTypeBuilder<Supply> b) =>
                    b.HasIndex(s => new { s.Tenant, s.Source, s.ExternalId }).IsUnique().Where(s => s.ExternalId != null);
            }
            """);

        var source = run.GeneratedSource("Shop.SupplyModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "CreateOrUpdate(global::Shop.Source source, string externalId, global::System.Func<global::Shop.Supply> create, global::System.Action<global::Shop.Supply> update, ",
            source,
            StringComparison.Ordinal);
        Assert.Contains(
            "FindOrCreate(global::Shop.Source source, string externalId, global::System.Func<global::Shop.Supply> create, ",
            source,
            StringComparison.Ordinal);
        Assert.Contains("__row => __row.Source == source && __row.ExternalId == externalId", source, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_keys_of_the_same_parameter_types_are_named_by_their_columns()
    {
        var run = Run("""
            public sealed class Keg : Aggregate<int>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Keg() { }
                public string Label { get; private set; } = "";
                public string Code { get; private set; } = "";
                public int Number { get; private set; }
                public static void Configure(EntityTypeBuilder<Keg> b)
                {
                    b.HasIndex(k => k.Label).IsUnique();
                    b.HasIndex(nameof(Code)).IsUnique();
                    b.HasIndex(k => k.Number).IsUnique();
                }
            }
            """);

        var source = run.GeneratedSource("Shop.KegModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("CreateOrUpdateByLabel(string label, ", source, StringComparison.Ordinal);
        Assert.Contains("FindOrCreateByCode(string code, ", source, StringComparison.Ordinal);
        Assert.Contains("CreateOrUpdate(int number, ", source, StringComparison.Ordinal);
        Assert.DoesNotContain("CreateOrUpdate(string ", source, StringComparison.Ordinal);
    }

    [Fact]
    public void An_index_that_is_not_unique_or_names_no_property_gets_none()
    {
        var run = Run("""
            public sealed class Tag : Aggregate<int>
            {
                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }

                private Tag() { }
                public string Label { get; private set; } = "";
                public static void Configure(EntityTypeBuilder<Tag> b)
                {
                    b.HasIndex(t => t.Label);
                    b.HasIndex("Shelf").IsUnique();
                    b.HasIndex(t => t.Label).IsUnique(false);
                }
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("OrCreate", run.GeneratedSource("Shop.TagModel"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_saying_it_is_unique_is_a_key_of_its_own_type_the_tenant_aside()
    {
        var run = RunWithValues("""
            public sealed partial record Plate(string Value) : Text(Value, MaxLength: 12), Unique<Company>;
            public sealed class Truck : Aggregate<Guid>
            {
                public BelongsTo<Company> Tenant { get; }

                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }
                private Truck() { }
                public Plate Plate { get; private set; } = null!;
            }
            """);

        var source = run.GeneratedSource("Shop.TruckModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("CreateOrUpdate(global::Shop.Plate plate, ", source, StringComparison.Ordinal);
        Assert.Contains("FindOrCreate(global::Shop.Plate plate, ", source, StringComparison.Ordinal);
        Assert.Contains("__row => __row.Plate == plate", source, StringComparison.Ordinal);
        Assert.DoesNotContain("Within", source, StringComparison.Ordinal);
    }

    [Fact]
    public void A_unique_values_condition_keeps_the_key_among_the_rows_it_holds()
    {
        var run = RunWithValues("""
            public enum FileState { Waiting, Done }
            public sealed partial record LiveCompany(int Value) : Integer(Value), Unique<Company>, UniqueWhen<QueuedFile>
            {
                public static Expression<Func<QueuedFile, bool>> When => p => p.State == FileState.Waiting;
            }
            public sealed class QueuedFile : Aggregate<Guid>
            {
                public BelongsTo<Company> Tenant { get; }

                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }
                private QueuedFile() { }
                public LiveCompany Sender { get; private set; } = null!;
                public FileState State { get; private set; }
            }
            """);

        var source = run.GeneratedSource("Shop.QueuedFileModel");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("FindOrCreate(global::Shop.LiveCompany sender, ", source, StringComparison.Ordinal);
        Assert.Contains(
            "global::Rask.Data.GeneratedModelWrites.Within<global::Shop.QueuedFile>(__row => __row.Sender == sender, global::Shop.LiveCompany.When)",
            source,
            StringComparison.Ordinal);
    }

    [Fact]
    public void A_conditioned_unique_value_held_by_another_entity_gets_no_key()
    {
        var run = RunWithValues("""
            public enum FileState { Waiting, Done }
            public sealed partial record LiveCompany(int Value) : Integer(Value), Unique<Company>, UniqueWhen<QueuedFile>
            {
                public static Expression<Func<QueuedFile, bool>> When => p => p.State == FileState.Waiting;
            }
            public sealed class QueuedFile : Aggregate<Guid>
            {
                public BelongsTo<Company> Tenant { get; }

                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }
                private QueuedFile() { }
                public FileState State { get; private set; }
            }
            public sealed class Upload : Aggregate<Guid>
            {
                public BelongsTo<Company> Tenant { get; }

                public global::Rask.Values.Moment CreatedAt { get; }
                public global::Rask.Values.Moment UpdatedAt { get; }
                private Upload() { }
                public LiveCompany Sender { get; private set; } = null!;
            }
            """);

        Assert.DoesNotContain("OrCreate", run.GeneratedSource("Shop.UploadModel"), StringComparison.Ordinal);
    }
}
