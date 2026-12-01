namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     An aggregate that writes no Create gets one from what it stores, and an IUpdatable one that writes no Update gets
///     that too: required parameters for what cannot be null, optional ones for what can, a BelongsTo as its id, children
///     as rows of a generated row type.
/// </summary>
public class DefaultWritesGeneratorTests
{
    private const string Fleet = """
        using System;
        using Rask.Data;

        namespace Fleet
        {
            public sealed class Depot : Aggregate<Guid>
            {
                private Depot() { }
                public string Name { get; private set; } = "";
            }

            public sealed class Truck : Aggregate<Guid>, IVersioned, IUpdatable
            {
                private Truck() { }
                public string? Note { get; private set; }
                public string Plate { get; private set; } = "";
                public int Axles { get; }
                public BelongsTo<Depot>? Depot { get; private set; }
                public HasMany<Wheel> Wheels { get; } = [];
                public string Shown => Plate + "!";
            }

            public sealed class Wheel : Entity<Guid>
            {
                private Wheel() { }
                public decimal Pressure { get; private set; }
                public string? Brand { get; private set; }
            }
        }
        """;

    [Fact]
    public void An_aggregate_that_writes_no_Create_gets_one_of_its_stored_properties_required_first()
    {
        var run = Run(Fleet);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "public static global::System.Threading.Tasks.Task<global::Fleet.Truck> Create(string plate, int axles, string? note = default, global::System.Guid? depot = default, global::System.Collections.Generic.IEnumerable<global::Fleet.WheelRow>? wheels = default, global::System.Threading.CancellationToken cancellationToken = default) =>",
            generated, StringComparison.Ordinal);
        Assert.Contains("public static global::Fleet.Truck New(string plate, int axles,", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("shown", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_IUpdatable_aggregate_that_writes_no_Update_gets_one_that_syncs_its_children_by_id()
    {
        var run = Run(Fleet);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "public static global::System.Threading.Tasks.Task Update(global::System.Guid id, int version, string plate, int axles, string? note = default,",
            generated, StringComparison.Ordinal);
        Assert.Contains(".Wheels.Sync(wheels, static __row => __row.Id,", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Task Update(", run.GeneratedSource("Fleet.Depot.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_child_with_fields_of_its_own_is_taken_as_a_generated_row_its_Id_last()
    {
        var run = Run(Fleet);

        var row = run.GeneratedSource("Fleet.WheelRow");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed record WheelRow(decimal Pressure, string? Brand = default, global::System.Guid? Id = default);", row, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_writes_a_factory_or_its_Update_keeps_its_own()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Fleet
            {
                public sealed class Barge : Aggregate<Guid>, IUpdatable
                {
                    private Barge() { }
                    public string Name { get; private set; } = "";
                    public void Update(string name) => Name = name;
                    private static Barge Launch(string name) => new() { Id = Guid.NewGuid(), Name = name };
                }
            }
            """);

        var generated = run.GeneratedSource("Fleet.Barge.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(" Create(", generated, StringComparison.Ordinal);
        Assert.Contains("Launch(string name,", generated, StringComparison.Ordinal);
        Assert.Contains("Update(global::System.Guid id, string name,", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("__DefaultUpdate", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_form_over_the_generated_Create_and_Update_is_made_from_their_parameters_and_compiles()
    {
        var run = RunWithForms(Fleet);

        var forms = run.GeneratedSource("Fleet.Truck.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class TruckCreateInput", forms, StringComparison.Ordinal);
        Assert.Contains("public global::System.Collections.Generic.List<WheelsRow> Wheels { get; set; } = [];", forms, StringComparison.Ordinal);
        Assert.Contains("Depot = aggregate.Depot.Id", forms, StringComparison.Ordinal);
    }


    [Fact]
    public void An_internal_aggregate_keyed_by_a_typed_id_gets_entries_and_a_form_no_more_public_than_itself()
    {
        var run = RunWithForms("""
            using System;
            using Rask.Data;
            namespace Fleet
            {
                public readonly partial record struct BinId(Guid Value);

                internal sealed class Bin : Aggregate<BinId>
                {
                    public string Label { get; private set; } = "";
                }
            }
            """);

        var forms = run.GeneratedSource("Fleet.Bin.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("internal static class BinOperationForms", forms, StringComparison.Ordinal);
        Assert.Contains("internal sealed class BinCreateInput", forms, StringComparison.Ordinal);
        Assert.Contains("new global::Fleet.BinId(global::Rask.Uuid.Create())", run.GeneratedSource("Fleet.Bin.Operations"), StringComparison.Ordinal);
    }

    // Rask.Auth's base, stubbed by name as AuthUserGeneratorTests does: the generators match it by name and namespace.
    private const string Accounts = """
        namespace Rask.Auth
        {
            public abstract class Authenticatable<TKey> : Rask.Data.Aggregate<TKey>, Rask.Data.IVersioned, Rask.Data.IDeletable
                where TKey : notnull
            {
                public string Email { get; private set; } = "";
            }

            public abstract class Authenticatable : Authenticatable<System.Guid> { }
        }
        """;

    [Fact]
    public void An_account_gets_no_generated_Create_or_Update_whatever_it_stores()
    {
        var run = Run(Accounts + """

            namespace Shop
            {
                public sealed class User : Rask.Auth.Authenticatable, Rask.Data.IUpdatable
                {
                    private User() { }
                    public string DisplayName { get; private set; } = "";
                }
            }
            """);

        var all = string.Concat(run.RunResult.Results.SelectMany(static r => r.GeneratedSources).Select(static s => s.SourceText.ToString()));

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("Task<global::Shop.User> Create(", all, StringComparison.Ordinal);
        Assert.DoesNotContain("__Create0", all, StringComparison.Ordinal);
        Assert.DoesNotContain("__DefaultUpdate", all, StringComparison.Ordinal);
    }

    [Fact]
    public void An_account_whose_app_writes_its_own_factory_has_that_entry()
    {
        var run = Run(Accounts + """

            namespace Shop
            {
                public sealed class User : Rask.Auth.Authenticatable
                {
                    private User() { }
                    public string DisplayName { get; private set; } = "";

                    private static User Invite(string displayName) => new() { DisplayName = displayName };
                }
            }
            """);

        var generated = run.GeneratedSource("Shop.User.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Invite(string displayName", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("__Create0", generated, StringComparison.Ordinal);
    }

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new BelongsToGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

    private static GeneratorRun RunWithForms(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
