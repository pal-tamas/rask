namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     The writes an aggregate opens with the generated requests — <c>Create(CreateRequest r) =&gt; Create&lt;X&gt;(r)</c> and
///     <c>Update(UpdateRequest r) =&gt; base.Update(r)</c> — are mapped from what it stores: required parameters for what cannot
///     be null, optional ones for what can, a BelongsTo as its id, children as rows of a generated row type. An aggregate that
///     opens no Create gets none.
/// </summary>
public class DefaultWritesGeneratorTests
{
    private const string Fleet = """
        using System;
        using System.Threading.Tasks;
        using Rask.Data;

        namespace Fleet
        {
            public sealed class Depot : Aggregate<Guid>
            {
                private Depot() { }
                public string Name { get; private set; } = "";
            }

            public sealed partial class Truck : Aggregate<Guid>
            {
                private Truck() { }
                public string? Note { get; private set; }
                public string Plate { get; private set; } = "";
                public int Axles { get; }
                public BelongsTo<Depot>? Depot { get; private set; }
                public HasMany<Wheel> Wheels { get; } = [];
                public string Shown => Plate + "!";

                public static Task<Truck> Create(CreateRequest r) => Create<Truck>(r);

                public void Update(UpdateRequest r) => base.Update(r);
            }

            public sealed class Wheel : Entity<Guid>
            {
                private Wheel() { }
                public decimal Pressure { get; private set; }
                public string? Brand { get; private set; }
            }
        }
        """;

    private const string CreateTaken =
        "public static async global::System.Threading.Tasks.Task<global::Fleet.Truck> Create(global::Fleet.Truck.CreateRequest request, global::System.Threading.CancellationToken cancellationToken)";

    [Fact]
    public void The_Create_opener_gets_an_overload_that_takes_a_token_and_none_that_lists_the_requests_members()
    {
        var run = Run(Fleet);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(CreateTaken, generated, StringComparison.Ordinal);
        Assert.Contains("return await global::Fleet.Truck.Create(request).ConfigureAwait(false);", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(" Create(string plate", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("public static global::System.Threading.Tasks.Task<global::System.Collections.Generic.IReadOnlyList<global::Rask.Wire.FieldFailure>> DryRun", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("shown", generated, StringComparison.Ordinal);
    }

    // `new()` names no type wherever one request is asked for: past the many form, the aggregate in hand and `x => …`.
    [Theory]
    [InlineData("await Truck.Create(new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Create(new() { Plate = \"ABC\", Axles = 3, Note = null, Wheels = [new() { Pressure = 8, Brand = \"Bar\" }] }, ct);")]
    [InlineData("await Truck.Create([new() { Plate = \"ABC\", Axles = 3 }, new() { Plate = \"DEF\", Axles = 2 }]);")]
    [InlineData("await Truck.Update(id, new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Update(id, new() { Plate = \"ABC\", Axles = 3 }, ct);")]
    [InlineData("await Truck.Update(id, version, new() { Plate = \"ABC\", Axles = 3 });")]
    [InlineData("await Truck.Update(truck, new() { Plate = \"ABC\", Axles = 3 }, ct);")]
    [InlineData("await Truck.Update(id, t => { });")]
    [InlineData("await Truck.Update(id, async t => await Task.Yield());")]
    public void An_entry_takes_a_new_request_without_naming_it(string call)
    {
        // The model's writes too: `x => …` is theirs, beside the request's.
        var run = GeneratorHarness.Run(
            Fleet + Page(call),
            [new OperationGenerator(), new ModelInputGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");

        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Theory]
    [InlineData("await Truck.Create(\"ABC\", 3);")]
    [InlineData("await Truck.Create(plate: \"ABC\", axles: 3, note: null);")]
    [InlineData("await Truck.Update(id, version, \"ABC\", 3);")]
    [InlineData("await Truck.Update(id, \"ABC\", 3);")]
    [InlineData("await Truck.Update(truck, \"ABC\", 3);")]
    public void An_entry_called_with_the_members_listed_does_not_compile(string call)
    {
        var run = Run(Fleet + Page(call));

        Assert.NotEmpty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_form_hands_the_entry_a_request_its_fields_are_copied_into()
    {
        var run = Run(Fleet);

        var forms = run.GeneratedSource("Fleet.Truck.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::System.Func<global::Fleet.Truck.CreateRequest, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task<global::Fleet.Truck>> operation)", forms, StringComparison.Ordinal);
        Assert.Contains("global::System.Func<global::System.Guid, global::Fleet.Truck.UpdateRequest, global::System.Threading.CancellationToken, global::System.Threading.Tasks.Task<global::Fleet.Truck>> operation, global::System.Guid id)", forms, StringComparison.Ordinal);
        Assert.Contains("async (input, cancellationToken) => await operation(CreateRequested(input), cancellationToken),", forms, StringComparison.Ordinal);
        Assert.Contains("async (input, cancellationToken) => await operation(input.Id, UpdateRequested(input), cancellationToken),", forms, StringComparison.Ordinal);
        Assert.Contains("private static global::Fleet.Truck.UpdateRequest UpdateRequested(TruckInput input) => new() { Version = input.Version, Plate = input.Plate, __Axles = input.Axles, __set_Axles = true, Note = input.Note,", forms, StringComparison.Ordinal);
        Assert.Contains("static __row => new global::Fleet.Truck.CreateRequest.WheelsRow { __Pressure = __row.Pressure, Brand = __row.Brand, Id = __row.Id }", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_opener_of_another_name_is_the_entry_and_what_a_form_is_made_of()
    {
        var run = Run(Fleet.Replace("Task<Truck> Create(CreateRequest", "Task<Truck> Launch(CreateRequest", StringComparison.Ordinal) +
                      Page("await Truck.Launch(new() { Plate = \"ABC\", Axles = 3 }, ct); default(Rask.Core.RaskSeed_Form).For(Truck.Launch);"));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(" Create(", generated, StringComparison.Ordinal);
    }

    private static string Page(string body) => $$"""

        namespace Fleet
        {
            using System.Threading;
            using Rask.Values;

            public static class Page
            {
                public static async Task Run(Guid id, RowVersion version, Truck truck, CancellationToken ct)
                {
                    {{body}}
                }
            }
        }
        """;

    [Fact]
    public void The_Create_opener_is_the_entry_of_its_request_so_no_entry_is_generated_over_it()
    {
        var run = Run(Fleet);

        var forms = run.GeneratedSource("Fleet.Truck.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed partial class CreateRequest", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("Create(global::Fleet.Truck.CreateRequest request", forms, StringComparison.Ordinal);
        Assert.Contains(
            "internal static global::System.Threading.Tasks.Task<global::Fleet.Truck> __CreateDrafted(global::Fleet.Truck.CreateRequest request, global::System.Threading.CancellationToken cancellationToken)",
            forms, StringComparison.Ordinal);
    }

    [Fact]
    public void The_Update_opener_gets_request_entries_and_its_mapping_writes_the_children_by_id()
    {
        var run = Run(Fleet);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");
        var forms = run.GeneratedSource("Fleet.Truck.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(" Update(", generated, StringComparison.Ordinal);
        Assert.Contains("Update(global::Fleet.Truck truck, global::Fleet.Truck.UpdateRequest request,", forms, StringComparison.Ordinal);
        Assert.Contains("aggregate.Update(new global::Fleet.Truck.UpdateRequest() {", generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.GeneratedModelWrites.Children(__made.Wheels, wheels, static __row => __row.Id,", generated, StringComparison.Ordinal);
        Assert.Contains("Update(global::System.Guid id, global::Fleet.Truck.UpdateRequest request,", forms, StringComparison.Ordinal);
        Assert.Contains("Update(global::System.Guid id, global::Rask.Values.RowVersion version, global::Fleet.Truck.UpdateRequest request,", forms, StringComparison.Ordinal);
        Assert.Contains("internal static void __UpdateDrafted(global::Fleet.Truck aggregate, global::Fleet.Truck.UpdateRequest request)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void The_draft_mappings_are_told_at_start_up_by_draft_type()
    {
        var run = Run(Fleet);

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("internal static void __Drafted() => global::Rask.Data.GeneratedDrafts.Declare<global::Fleet.Truck>(", generated, StringComparison.Ordinal);
        Assert.Contains("global::Fleet.Truck.CreateRequest __r => TruckOperationForms.__CreateDrafted(__r, __token),", generated, StringComparison.Ordinal);
        Assert.Contains("case global::Fleet.Truck.UpdateRequest __r:", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_aggregate_that_opens_no_Create_gets_none_and_a_call_to_one_does_not_compile()
    {
        var run = Run(Fleet + """

            namespace Fleet
            {
                public static class Yard
                {
                    public static Task<Depot> Open() => Depot.Create("North");
                }
            }
            """);

        var errors = run.GeneratedCompileErrors();

        Assert.False(run.HasGeneratedSource("Fleet.Depot.Operations"));
        Assert.NotEmpty(errors);
        Assert.All(errors, static e => Assert.Contains("Create", e.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
    }

    [Fact]
    public void The_generated_Update_takes_no_TenantId_and_no_getter_and_a_new_child_is_made_of_its_row_alone()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Fleet
            {
                public sealed partial class Van : Aggregate<Guid>
                {
                    private Van() { }
                    public Guid TenantId { get; private set; }
                    public string Plate { get; private set; } = "";
                    public string Shown => Plate + "!";
                    public int Seats => Benches.Count * 2;
                    public HasMany<Bench> Benches { get; } = [];

                    public void Update(UpdateRequest r) => base.Update(r);
                }

                public sealed class Bench : Entity<Guid>
                {
                    private Bench() { }
                    public int Seats { get; private set; }
                    public bool Wide => Seats > 2;
                }
            }
            """);

        var generated = run.GeneratedSource("Fleet.Van.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "internal static void __DefaultUpdate(this global::Fleet.Van __made, string plate, global::System.Collections.Generic.IEnumerable<global::Fleet.BenchRow>? benches)",
            generated, StringComparison.Ordinal);
        Assert.Contains("private static global::Fleet.Bench __Van_Benches_New(global::Fleet.BenchRow __row)", generated, StringComparison.Ordinal);
        Assert.Contains("public int Seats { get; init { field = value; __set_Seats = true; } }", run.GeneratedSource("Fleet.BenchRow"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_member_under_its_own_Authorize_is_written_by_the_mapped_Update_only_for_whom_its_rule_admits()
    {
        var run = RunAuthorized("""
            using System;
            using Microsoft.AspNetCore.Authorization;
            using Rask.Data;
            namespace Fleet
            {
                [AttributeUsage(AttributeTargets.Property)]
                public sealed class PursersOnlyAttribute : AuthorizeAttribute;

                public sealed partial class Brig : Aggregate<Guid>
                {
                    private Brig() { }
                    public string Name { get; private set; } = "";
                    [PursersOnly(Roles = "Purser")]
                    public decimal Pay { get; private set; }

                    public void Update(UpdateRequest r) => base.Update(r);
                }
            }
            """);

        var generated = run.GeneratedSource("Fleet.Brig.Operations");
        var forms = run.GeneratedSource("Fleet.Brig.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("internal static readonly global::Microsoft.AspNetCore.Authorization.IAuthorizeData[] __Brig_PayRule = [new global::Microsoft.AspNetCore.Authorization.AuthorizeAttribute { Roles = \"Purser\" }];", generated, StringComparison.Ordinal);
        Assert.Contains("if (global::Rask.Data.GeneratedOperations.Admits(__Brig_PayRule)) {", generated, StringComparison.Ordinal);
        Assert.Contains("\"Pay\" => !global::Rask.Data.GeneratedOperations.Admits(BrigOperations.__Brig_PayRule)", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_child_with_fields_of_its_own_is_taken_as_a_generated_row_its_Id_last()
    {
        var run = Run(Fleet);

        var row = run.GeneratedSource("Fleet.WheelRow");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed record WheelRow\n{", row.ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("public string? Brand { get; init { field = value; __set_Brand = true; } }", row, StringComparison.Ordinal);
        Assert.Contains("public global::System.Guid? Id { get; init; }", row, StringComparison.Ordinal);
    }

    [Fact]
    public void An_attachment_and_a_value_object_of_several_values_are_kept_and_taken_in_hand()
    {
        var run = Run("""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            using Rask.Storage;
            using Rask.Values;
            namespace Fleet
            {
                public sealed partial record Box(int Width, int Height) : Value;

                public sealed partial class Van : Aggregate<Guid>
                {
                    private Van() { }
                    public Attachment Papers { get; private set; } = null!;
                    public Attachment? Photo { get; private set; }
                    public Box Hold { get; private set; } = null!;
                    public Box? Roof { get; private set; }
                    public HasMany<Scan> Scans { get; } = [];
                    public static Task<Van> Create(CreateRequest r) => Create<Van>(r);
                    public void Update(UpdateRequest r) => base.Update(r);
                }

                public sealed class Scan : Entity<Guid>
                {
                    private Scan() { }
                    public Box? Frame { get; private set; }
                    public int Page { get; private set; }
                }

                public static class Page
                {
                    public static Van.UpdateRequest Edit(Box hold, Box? roof) => new() { Hold = hold, Roof = roof, Scans = [new() { Page = 2, Frame = roof }] };
                }
            }
            """, "Rask.Storage");

        var generated = run.GeneratedSource("Fleet.Van.Operations");
        var forms = run.GeneratedSource("Fleet.Van.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("if (!__unset_Papers) {", generated, StringComparison.Ordinal);
        Assert.Contains("__unset_Papers: !request.__set_Papers", forms, StringComparison.Ordinal);
        Assert.Contains("public static implicit operator HoldFields(global::Fleet.Box? value)", forms, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("await Truck.Update(id, new() { Note = \"x\" });")]
    [InlineData("Truck.UpdateRequest one = new() { Wheels = [new() { Id = id, Brand = \"Bar\" }] }; await Truck.Update(truck, one);")]
    [InlineData("var row = new WheelRow { Pressure = 8, Brand = null, Id = id }; var other = row with { Pressure = 9 };")]
    public void A_part_of_an_update_and_a_row_of_a_draft_are_said_a_member_at_a_time(string call)
    {
        var run = Run(Fleet + Page(call));

        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_built_opener_is_its_own_entry_with_no_Create_beside_it()
    {
        var run = Run("""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Fleet
            {
                public sealed class Barge : Aggregate<Guid>
                {
                    private Barge() { }
                    public string Name { get; private set; } = "";
                    public void Update(string name) => Name = name;
                    public static Task<Barge> Launch(string name) => Create<Barge>(() => new Barge { Id = Guid.NewGuid(), Name = name });
                }
            }
            """);

        var generated = run.GeneratedSource("Fleet.Barge.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(" Create(", generated, StringComparison.Ordinal);
        Assert.Contains("Launch(string name, global::System.Threading.CancellationToken cancellationToken) =>", generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.GeneratedDrafts.Unsaved(() => global::Fleet.Barge.Launch(name))", generated, StringComparison.Ordinal);
        Assert.Contains("Update(global::System.Guid id, string name,", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("__DefaultUpdate", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_form_over_the_mapped_Create_and_Update_is_made_from_their_parameters_and_compiles()
    {
        var run = Run(Fleet);

        var forms = run.GeneratedSource("Fleet.Truck.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed class TruckInput", forms, StringComparison.Ordinal);
        Assert.Contains("public global::System.Collections.Generic.List<WheelsRow> Wheels { get; set; } = [];", forms, StringComparison.Ordinal);
        Assert.Contains("Depot = (global::System.Guid?)aggregate.Depot?.Key", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void An_internal_aggregate_keyed_by_a_typed_id_gets_entries_and_a_form_no_more_public_than_itself()
    {
        var run = Run("""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Fleet
            {
                public readonly partial record struct BinId(Guid Value);

                internal sealed partial class Bin : Aggregate<BinId>
                {
                    public string Label { get; private set; } = "";

                    public static Task<Bin> Create(CreateRequest r) => Create<Bin>(r);
                }
            }
            """);

        var forms = run.GeneratedSource("Fleet.Bin.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("internal static class BinOperationForms", forms, StringComparison.Ordinal);
        Assert.Contains("internal sealed class BinCreateInput", forms, StringComparison.Ordinal);
        Assert.Contains("new global::Fleet.BinId(global::Rask.Uuid.Create())", run.GeneratedSource("Fleet.Bin.Operations"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_partial_aggregate_with_no_opener_still_gets_its_CreateRequest_and_UpdateRequest_and_no_entry()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Fleet
            {
                public sealed partial class Crate : Aggregate<Guid>
                {
                    private Crate() { }
                    public string Label { get; private set; } = "";
                    public int Count { get; private set; }
                }

                public static class Page
                {
                    public static Crate.CreateRequest Draft() => new() { Label = "Pears", Count = 3 };
                    public static Crate.UpdateRequest Edit() => new() { Label = "Apples" };
                }
            }
            """);

        var forms = run.GeneratedSource("Fleet.Crate.OperationForms");
        var generated = run.GeneratedSource("Fleet.Crate.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public sealed partial class CreateRequest", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class UpdateRequest", forms, StringComparison.Ordinal);
        Assert.Contains("public int Count { get => __Count ?? default; set => __Count = value; }", forms, StringComparison.Ordinal);
        Assert.DoesNotContain(" Create(", generated, StringComparison.Ordinal);
        Assert.DoesNotContain(" Update(", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedDrafts.Declare", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hand_written_Create_and_Update_whose_parameters_a_request_holds_keep_the_names_for_their_own_requests()
    {
        var run = Run("""
            using System;
            using System.Threading.Tasks;
            using Rask.Data;
            namespace Fleet
            {
                public sealed partial class Crate : Aggregate<Guid>
                {
                    private Crate() { }
                    public string Label { get; private set; } = "";
                    public int Count { get; private set; }

                    public static Task<Crate> Create(string label) => Create<Crate>(() => new Crate { Label = label });

                    public void Update(string label) => Label = label;
                }
            }
            """);

        var forms = run.GeneratedSource("Fleet.Crate.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Single(forms.Split("public sealed partial class CreateRequest").Skip(1));
        Assert.Single(forms.Split("public sealed partial class UpdateRequest").Skip(1));
        Assert.DoesNotContain("Count { get", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void A_request_of_the_aggregates_own_keeps_its_name_and_none_is_generated()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Fleet
            {
                public sealed partial class Crate : Aggregate<Guid>
                {
                    private Crate() { }
                    public string Label { get; private set; } = "";

                    public sealed record CreateRequest(string Label);
                }
            }
            """);

        var forms = run.HasGeneratedSource("Fleet.Crate.OperationForms") ? run.GeneratedSource("Fleet.Crate.OperationForms") : "";

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("class CreateRequest", forms, StringComparison.Ordinal);
        Assert.Contains("class UpdateRequest", forms, StringComparison.Ordinal);
    }

    private static GeneratorRun Run(string source, params string[] also) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            ["Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational", .. also]);

    private static GeneratorRun RunAuthorized(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new BelongsToGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational",
            "Microsoft.AspNetCore.Authorization");
}
