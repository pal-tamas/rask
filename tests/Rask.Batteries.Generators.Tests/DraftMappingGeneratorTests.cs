namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     A draft of the app's own — <c>Create&lt;Truck&gt;(draft)</c>, <c>base.Update(edit)</c> — is mapped at compile time onto
///     what the aggregate stores, member by member; what does not map is RASK352–RASK356 at the draft member.
/// </summary>
public class DraftMappingGeneratorTests
{
    private const string GoodDraft =
        "public sealed record TruckDraft(string Plate, int? Axles, string? Note = null, Guid? DepotId = null, IEnumerable<WheelRow>? Wheels = null);";

    private const string CreateOpener = "public static Task<Truck> Create(TruckDraft d) => Create<Truck>(d);";

    private static string Fleet(string members, string drafts) => $$"""
        using System;
        using System.Collections.Generic;
        using System.Threading.Tasks;
        using Rask.Data;
        using Rask.Values;

        namespace Fleet
        {
            public sealed partial record PlateNumber(string Value) : Text(Value, MaxLength: 10);

            public sealed class Depot : Aggregate<Guid>
            {
                private Depot() { }
                public string Name { get; private set; } = "";
            }

            public sealed partial class Truck : Aggregate<Guid>
            {
                private Truck() { }
                public PlateNumber Plate { get; private set; } = null!;
                public int Axles { get; private set; }
                public string? Note { get; private set; }
                public References<Depot>? Depot { get; private set; }
                public HasMany<Wheel> Wheels { get; } = [];
                public string Shown => Note + "!";

                {{members}}
            }

            public sealed class Wheel : Entity<Guid>
            {
                private Wheel() { }
                public decimal Pressure { get; private set; }
            }

            {{drafts}}
        }
        """;

    [Fact]
    public void A_create_draft_is_mapped_member_by_member_and_compiles()
    {
        var run = Run(Fleet(CreateOpener, GoodDraft));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id.StartsWith("RASK35", StringComparison.Ordinal));
        Assert.Contains("internal static global::Fleet.Truck __Draft0(global::Fleet.TruckDraft __d)", generated, StringComparison.Ordinal);
        Assert.Contains("return __Fresh(null, plate, axles, note, depot, wheels);", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_nullable_member_for_a_required_one_is_refused_as_required_at_run_time_not_dropped()
    {
        var run = Run(Fleet(CreateOpener, GoodDraft));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Contains("int axles = global::Rask.Data.GeneratedOperations.Given(() => __d.Axles is { } __given ? __given : throw", generated, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Rules.Required, new[] { \"Axles\" }", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_object_is_made_from_its_one_value_through_its_rules_under_the_member()
    {
        var run = Run(Fleet(CreateOpener, GoodDraft));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Contains("__d.Plate is { } __given ? global::Fleet.PlateNumber.Create(__given, \"Plate\") : throw", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_References_is_given_as_the_id_it_holds_and_children_as_rows_of_the_generated_row_type()
    {
        var run = Run(Fleet(CreateOpener, GoodDraft));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Contains("global::System.Guid? depot = __d.DepotId;", generated, StringComparison.Ordinal);
        Assert.Contains("global::System.Collections.Generic.IEnumerable<global::Fleet.WheelRow>? wheels = __d.Wheels;", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_mapping_opener_gets_New_and_its_mapping_is_told_at_start_up()
    {
        var run = Run(Fleet(CreateOpener, GoodDraft));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Contains("public static global::Fleet.Truck New(global::Fleet.TruckDraft d) =>", generated, StringComparison.Ordinal);
        Assert.Contains("global::Fleet.TruckDraft __r => global::System.Threading.Tasks.Task.FromResult(TruckOperations.__Draft0(__r)),", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("Create(string plate", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void An_update_draft_writes_only_what_it_names_and_gets_its_entry()
    {
        var run = Run(Fleet(
            "public void Update(TruckEdit e) => base.Update(e);",
            "public sealed record TruckEdit(int Axles, string? Note);"));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");
        var mapping = Method(generated, "void __Drafted0(");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("internal static void __Drafted0(global::Fleet.Truck __made, global::Fleet.TruckEdit __d)", generated, StringComparison.Ordinal);
        Assert.Contains("Axles", mapping, StringComparison.Ordinal);
        Assert.DoesNotContain("Plate", mapping, StringComparison.Ordinal);
        Assert.Contains("Update(global::System.Guid id, global::Rask.Values.RowVersion version, global::Fleet.TruckEdit e,", generated, StringComparison.Ordinal);
        Assert.Contains("case global::Fleet.TruckEdit __r:", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_member_the_aggregate_does_not_store_is_RASK352()
    {
        var run = Run(Fleet(CreateOpener, "public sealed record TruckDraft(string Plate, int Axles, string Colour);"));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK352");

        Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("'Truck.Create' hands its write a draft whose member 'Colour' names nothing Truck stores", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_member_whose_type_does_not_map_is_RASK353()
    {
        var run = Run(Fleet(CreateOpener, "public sealed record TruckDraft(string Plate, string Axles);"));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK353");

        Assert.Contains("its member 'Axles' is string, which does not map onto Truck.Axles", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_create_draft_that_leaves_out_a_required_member_is_RASK354()
    {
        var run = Run(Fleet(CreateOpener, "public sealed record TruckDraft(string Plate);"));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK354");

        Assert.Contains("has no 'Axles'", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void An_update_draft_may_leave_members_out_and_is_not_RASK354()
    {
        var run = Run(Fleet("public void Update(TruckEdit e) => base.Update(e);", "public sealed record TruckEdit(string? Note);"));

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK354");
    }

    [Fact]
    public void A_draft_typed_object_is_RASK355()
    {
        var run = Run(Fleet("public static Task<Truck> Create(object d) => Create<Truck>(d);", ""));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK355");

        Assert.Contains("a draft typed 'object'", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Id", "Guid Id")]
    [InlineData("Shown", "string Shown")]
    public void A_draft_member_a_draft_never_writes_is_RASK356(string member, string declared)
    {
        var run = Run(Fleet(CreateOpener, "public sealed record TruckDraft(" + declared + ", string Plate, int Axles);"));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK356");

        Assert.Contains("whose member '" + member + "' is never written from a draft", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_that_maps_is_none_of_RASK352_to_RASK356()
    {
        var run = Run(Fleet(CreateOpener + "\n        public void Update(TruckEdit e) => base.Update(e);", GoodDraft + "\n    public sealed record TruckEdit(int Axles, string? Note);"));

        Assert.DoesNotContain(run.Diagnostics, static d => d.Id is "RASK352" or "RASK353" or "RASK354" or "RASK355" or "RASK356");
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void An_opener_whose_draft_cannot_be_mapped_is_an_error_at_compile_time_and_no_mapping_is_written()
    {
        var run = Run(Fleet(CreateOpener, "public sealed record TruckDraft(string Plate, int Axles, decimal Note);"));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Contains(run.Diagnostics, static d => d.Id == "RASK353" && d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error);
        Assert.DoesNotContain("__Draft0", generated, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneratedDrafts.Declare", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Children_as_rows_of_a_type_of_the_apps_own_are_RASK353_naming_the_generated_row()
    {
        var run = Run(Fleet(CreateOpener,
            "public sealed record TruckDraft(string Plate, int Axles, IEnumerable<WheelSpec>? Wheels = null);\n    public sealed record WheelSpec(decimal Pressure);"));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK353");

        Assert.Contains("a draft takes children as rows of the generated WheelRow: declare it 'IEnumerable<WheelRow>? Wheels'", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_handed_to_the_base_from_a_method_of_its_own_is_mapped_too()
    {
        var run = Run(Fleet(
            "public static Task<Truck> Import(string plate) => Imported(new TruckDraft(plate, 2));\n        private static Task<Truck> Imported(TruckDraft d) => Create<Truck>(d);",
            GoodDraft));

        var generated = run.GeneratedSource("Fleet.Truck.Operations");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Fleet.TruckDraft __r => global::System.Threading.Tasks.Task.FromResult(TruckOperations.__Draft0(__r)),", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_generated_request_handed_in_where_a_hand_written_Create_keeps_the_name_is_RASK353()
    {
        var run = Run(Fleet(
            "public static Task<Truck> Create(string plate, int axles) => Create<Truck>(() => Built(plate, axles));\n        private static Truck Built(string plate, int axles) => new Truck { Axles = axles };\n        public static Task<Truck> Again(CreateRequest r) => Create<Truck>(r);",
            ""));

        var diagnostic = Assert.Single(run.Diagnostics, static d => d.Id == "RASK353");

        Assert.Contains("the CreateRequest it hands in is the request of the Create(…) written by hand", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    // A record that derives from no Value is no field a form holds; the generated requests still carry it as it is.
    [Fact]
    public void A_stored_record_no_form_field_holds_is_carried_by_the_generated_requests_as_it_is()
    {
        const string source = """
            using System;
            using System.Threading.Tasks;
            using Rask.Data;

            namespace Billing
            {
                public sealed record Total(decimal Amount, string Currency);

                public sealed partial class Invoice : Aggregate<Guid>
                {
                    private Invoice() { }
                    public string Title { get; private set; } = "";
                    public Total Sum { get; private set; } = new(0m, "EUR");
                    public Total? Discount { get; private set; }

                    public static Task<Invoice> Create(CreateRequest r) => Create<Invoice>(r);
                    public void Update(UpdateRequest r) => base.Update(r);
                }
            }
            """;

        var run = Run(source);

        var forms = run.GeneratedSource("Billing.Invoice.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id.StartsWith("RASK35", StringComparison.Ordinal));
        Assert.Contains("public sealed partial class CreateRequest", forms, StringComparison.Ordinal);
        Assert.Contains("public sealed partial class UpdateRequest", forms, StringComparison.Ordinal);
        Assert.Contains("public global::Billing.Total? Sum { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("public global::Billing.Total? Discount { get; set; }", forms, StringComparison.Ordinal);
        Assert.Contains("input.Sum ?? throw", forms, StringComparison.Ordinal);
        Assert.Contains("Sum = aggregate.Sum", forms, StringComparison.Ordinal);
        Assert.DoesNotContain("InvoiceCreateInput", forms, StringComparison.Ordinal);
    }

    [Fact]
    public void The_apps_partial_half_of_the_generated_request_gives_it_rules_and_takes_no_name()
    {
        const string source = """
            using System;
            using System.Collections.Generic;
            using System.Threading.Tasks;
            using Rask.Data;
            using Rask.Values;

            namespace Fleet
            {
                public sealed partial class Crew : Aggregate<int>
                {
                    private Crew() { }
                    public string Name { get; private set; } = "";

                    public static Task<Crew> Create(CreateRequest r) => Create<Crew>(r);

                    public sealed partial class CreateRequest : IRules
                    {
                        public async IAsyncEnumerable<Problem> Rules()
                        {
                            await Task.Yield();
                            if (Name == "Mutineer")
                            {
                                yield return Problem.At(Name, "No mutineers.");
                            }
                        }
                    }
                }
            }
            """;

        var run = Run(source);

        var forms = run.GeneratedSource("Fleet.Crew.OperationForms");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain(run.Diagnostics, static d => d.Id == "RASK353");
        Assert.Contains("public sealed partial class CreateRequest", forms, StringComparison.Ordinal);
    }

    // The text of the generated method that starts at `name`, through its closing brace.
    private static string Method(string generated, string name)
    {
        var start = generated.IndexOf(name, StringComparison.Ordinal);
        var end = generated.IndexOf("\n    }", start, StringComparison.Ordinal);
        return generated.Substring(start, end - start);
    }

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(
            source,
            [new OperationGenerator(), new ReferencesGenerator(), new ValueObjectFactoryGenerator()],
            "Rask.Data", "Rask.Wire", "Rask.Cqrs", "Rask.Core", "Microsoft.EntityFrameworkCore", "Microsoft.EntityFrameworkCore.Relational");
}
