namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     Every entry of a partial aggregate gets a request nested in it — a member per parameter — and an overload of the
///     entry that takes it: <c>Galleon.Create(request)</c>, <c>Galleon.Update(id, request)</c>, <c>Cargo.Load(id, request)</c>.
/// </summary>
public class RequestGeneratorTests
{
    private const string Galleon = """
        using System;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;

        namespace Shop
        {
            public sealed partial record ShipName(string Value) : Text(Value, MaxLength: 20);

            public sealed partial class Galleon : Aggregate<Guid>
            {
                private Galleon() { }
                public string Name { get; private set; } = "";
                public int Guns { get; private set; }
                public decimal? Tonnage { get; private set; }
                public static Task<Galleon> Create(ShipName name, int guns) => Create<Galleon>(() => new Galleon() { Id = Guid.CreateVersion7(), Name = name.Value, Guns = guns });
                public void Update(ShipName name, int guns, decimal? tonnage) => (Name, Guns, Tonnage) = (name.Value, guns, tonnage);
                public void Arm(int guns) => Guns = guns;
            }

            public static class Page
            {
                public static async Task Run(Guid id)
                {
                    Galleon.CreateRequest made = new() { Name = "Hind", Guns = 4 };
                    Galleon galleon = await Galleon.Create(made);
                    Galleon.UpdateRequest changed = await Galleon.UpdateRequest.Of(id);
                    changed.Guns = 12;
                    RowVersion? read = changed.Version;
                    await Galleon.Update(id, changed);
                    await Galleon.Arm(galleon.Id, new Galleon.ArmRequest { Guns = 2 });
                }
            }
        }
        """;

    [Fact]
    public void Each_entry_of_a_partial_aggregate_gets_a_nested_request_and_an_overload_that_takes_it()
    {
        var run = RunWithForms(Galleon);

        var forms = run.GeneratedSource("Shop.Galleon.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("partial class Galleon", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class CreateRequest : global::Rask.Core.Forms.IUnsetMembers", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class UpdateRequest : global::Rask.Core.Forms.IUnsetMembers", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class ArmRequest : global::Rask.Core.Forms.IUnsetMembers", forms, StringComparison.Ordinal);
        Assert.Contains("public static async global::System.Threading.Tasks.Task<global::Shop.Galleon> Create(global::Shop.Galleon.CreateRequest request, global::System.Threading.CancellationToken cancellationToken = default)", forms, StringComparison.Ordinal);
        Assert.Contains("public static async global::System.Threading.Tasks.Task Update(global::System.Guid id, global::Shop.Galleon.UpdateRequest request, global::System.Threading.CancellationToken cancellationToken = default)", forms, StringComparison.Ordinal);
        Assert.Contains("RunRequest<global::Shop.Galleon>(\"Update\", null, null, null, id!, new global::Rask.Data.GeneratedRequest<global::Shop.Galleon>(request, request.Version, __stored => UpdateFilled(id, __stored)), __aggregate => { __aggregate.Update(name, guns, tonnage);", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_number_the_entry_may_not_be_without_is_a_plain_member_held_empty_until_it_is_set()
    {
        var run = RunWithForms(Galleon);

        var forms = run.GeneratedSource("Shop.Galleon.OperationForms");

        Assert.Contains("public int Guns { get => __Guns ?? default; set => __Guns = value; }", forms, StringComparison.Ordinal);
        Assert.Contains("internal int? __Guns;", forms, StringComparison.Ordinal);
        Assert.Contains("\"Guns\" => __Guns is null,", forms, StringComparison.Ordinal);
        Assert.Contains("public decimal? Tonnage { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public string? Name { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("guns = global::Rask.Data.GeneratedOperations.Given(() => input.__Guns is { } __given ? __given : throw", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_update_request_is_read_off_the_stored_aggregate_at_its_version()
    {
        var run = RunWithForms(Galleon);

        var forms = run.GeneratedSource("Shop.Galleon.OperationForms");

        Assert.Contains("new global::Shop.Galleon.UpdateRequest() { __Read = true, __Id = id, Version = aggregate.Version, Name = aggregate.Name, __Guns = aggregate.Guns, Tonnage = aggregate.Tonnage }", forms, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.GeneratedRequests.Read(id!, UpdateFilled(id, aggregate))", forms, StringComparison.Ordinal);
        Assert.Contains("throw global::Rask.Data.GeneratedOperations.Missing<global::Shop.Galleon>(id!);", forms, StringComparison.Ordinal);
        Assert.Contains("RegisterRequiredFields(typeof(global::Shop.Galleon.UpdateRequest), UpdateRequired);", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_request_that_is_read_tells_every_value_it_holds_a_number_as_it_is_held_and_a_creates_tells_none()
    {
        var run = RunWithForms(Galleon);

        var forms = run.GeneratedSource("Shop.Galleon.OperationForms");

        Assert.Contains("public sealed partial class UpdateRequest : global::Rask.Core.Forms.IUnsetMembers, global::Rask.Core.Forms.IStoredFields", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.Name);", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.__Guns);", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.Tonnage);", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("class CreateRequest : global::Rask.Core.Forms.IUnsetMembers, ", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_request_is_checked_as_a_form_over_the_entry_is_and_again_by_the_overload()
    {
        var run = RunWithForms(Galleon);

        var forms = run.GeneratedSource("Shop.Galleon.OperationForms");

        Assert.Contains("RegisterStoreRules(typeof(global::Shop.Galleon.UpdateRequest), static _ => new UpdateRequestRules());", forms, StringComparison.Ordinal);
        Assert.Contains("return await global::Shop.Galleon.DryRunUpdate(input.__Id, default(global::Rask.Values.RowVersion?), ", forms, StringComparison.Ordinal);
        Assert.Contains("await global::Rask.Core.Forms.RequestRules.Check(request, cancellationToken)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_not_declared_partial_gets_no_request()
    {
        var run = RunWithForms(Galleon.Replace("sealed partial class Galleon", "sealed class Galleon", StringComparison.Ordinal)
            .Replace("public static class Page", "public static class Unused", StringComparison.Ordinal)
            .Replace("Galleon.CreateRequest made = new() { Name = \"Hind\", Guns = 4 };", "", StringComparison.Ordinal));

        var forms = run.GeneratedSource("Shop.Galleon.OperationForms");

        Assert.DoesNotContain("CreateRequest", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("partial class Galleon", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_list_of_rows_is_a_list_of_the_requests_own_row_type_each_held_as_the_entry_takes_it()
    {
        var run = RunWithForms("""
            using System;
            using System.Collections.Generic;
            using System.Linq;
            using System.Threading.Tasks;
            using Rask.Data;
            using Rask.Values;

            namespace Shop
            {
                public sealed partial record Tonnage(decimal Value) : Number(Value, Min: 0.1m, Scale: 2);
                public sealed record CargoPartSpec(Guid? Id, Tonnage Tonnes, int Crates);

                public sealed partial class Cargo : Aggregate<Guid>
                {
                    public HasMany<CargoPart> Parts { get; } = [];
                    public void Load(IReadOnlyList<CargoPartSpec> parts) => Parts.Add(parts.Select(CargoPart.For));
                }

                public sealed class CargoPart : Entity<Guid>
                {
                    public decimal Tonnes { get; private set; }
                    public int Crates { get; private set; }
                    internal static CargoPart For(CargoPartSpec spec) { var part = new CargoPart { Id = Guid.CreateVersion7() }; part.Take(spec); return part; }
                    internal void Take(CargoPartSpec spec) => (Tonnes, Crates) = (spec.Tonnes.Value, spec.Crates);
                }

                public static class Page
                {
                    public static async Task Run(Guid id)
                    {
                        var request = await Cargo.LoadRequest.Of(id);
                        request.Parts.Add(new() { Tonnes = 2.5m, Crates = 3 });
                        await Cargo.Load(id, request);
                    }
                }
            }
            """);

        var forms = run.GeneratedSource("Shop.Cargo.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class PartsRow : global::Rask.Core.Forms.IUnsetMembers", forms, StringComparison.Ordinal);
        Assert.Contains("public int Crates { get => __Crates ?? default; set => __Crates = value; }", forms, StringComparison.Ordinal);
        Assert.Contains("new global::Shop.Cargo.LoadRequest.PartsRow { Id = __PartsChild.Id, Tonnes = __PartsChild.Tonnes, __Crates = __PartsChild.Crates }", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(this.Parts?.Count);", forms, StringComparison.Ordinal);
        Assert.Contains("foreach (var __row in (this.Parts ?? []))", forms, StringComparison.Ordinal);
        Assert.Contains("shown.Add(__row?.__Crates);", forms, StringComparison.Ordinal);
        Assert.Contains("RegisterFieldShapes(typeof(global::Shop.Cargo.LoadRequest.PartsRow), LoadPartsShapeOf);", forms, StringComparison.Ordinal);
    }

    private static GeneratorRun RunWithForms(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
