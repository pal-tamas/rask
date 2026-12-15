using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
/// A value object declared from a Rask base record — <c>record KmRange(int Start, int End) : Range(Start, End)</c>:
/// its generated half, how a generated model builds and asks it, the column facets the registry hands EF Core, and
/// RASK127–130.
/// </summary>
public class ValueObjectFactoryGeneratorTests
{
    private const string Usings = """
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        using Rask.Values;
        using Range = Rask.Values.Range;
        namespace Shop;

        """;

    private const string ValueObjects = """
        public static class Limits { public const int Name = 1000; }
        public sealed partial record DriverName(string Value) : Text(Value, MaxLength: Limits.Name);
        public sealed partial record ChipCode(string Value) : Text(Value, MaxLength: 1000, Trim: false);
        public sealed partial record Litres(decimal Value) : Number(Value, Min: 1, Scale: 2);
        public sealed partial record Pieces(long Value) : Integer(Value, Min: 0, Max: 1000);
        public sealed partial record InvoiceDay(DateOnly Value) : Day(Value, NotAfterToday: true);
        public sealed partial record FuelingMoment(DateTime Value) : Moment(Value);
        public sealed partial record KmRange(int Start, int End) : Range(Start, End, Strict: true);
        public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To);
        public sealed partial record Opening(DateOnly? Date, decimal? Quantity) : Value
        {
            protected override IEnumerable<Problem> Rules()
            {
                if (Date is null != Quantity is null) yield return Problem.At(Quantity, "Both or neither.");
            }
        }

        """;

    private const string Holder = """
        public sealed class Delivery : Aggregate<Guid>
        {
            public Moment CreatedAt { get; }
            public Moment UpdatedAt { get; }

            private Delivery() { }
            public DriverName Driver { get; private set; } = DriverName.Create("x");
            public DriverName? Mate { get; private set; }
            public Litres Fuel { get; private set; } = Litres.Create(1);
            public Pieces Count { get; private set; } = Pieces.Create(0);
            public InvoiceDay? Invoiced { get; private set; }
            public FuelingMoment At { get; private set; } = FuelingMoment.Create(new DateTime(2026, 1, 1));

            public new void Delete() => base.Delete();
        }
        """;

    private static GeneratorRun Run(string source, params string[] extra) =>
        GeneratorHarness.Run(
            Usings + source,
            [new ValueObjectFactoryGenerator(), new ModelInputGenerator()],
            ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore", .. extra]);

    [Theory]
    [InlineData("DriverName")]
    [InlineData("Litres")]
    [InlineData("Pieces")]
    [InlineData("InvoiceDay")]
    [InlineData("FuelingMoment")]
    public void A_one_value_record_over_an_ordered_value_orders_like_it(string name)
    {
        var run = Run(ValueObjects);

        var generated = run.GeneratedSource(name + ".Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains($"partial record {name} : global::System.IComparable<{name}>, global::System.IComparable", generated, StringComparison.Ordinal);
        Assert.Contains($"public static bool operator >=({name}? left, {name}? right)", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("KmRange")]
    [InlineData("Opening")]
    [InlineData("Sorted")]
    [InlineData("Unordered")]
    public void A_record_of_several_values_its_own_order_or_an_unordered_value_is_given_none(string name)
    {
        var run = Run(ValueObjects + """
            public sealed partial record Sorted(int Value) : Value
            {
                public int CompareTo(Sorted? other) => 0;
            }
            public sealed record Bag;
            public sealed partial record Unordered(Bag Value) : Value;
            """);

        var generated = run.GeneratedSource(name + ".Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.DoesNotContain("IComparable", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("DriverName", "string Value", "string? Value")]
    [InlineData("Litres", "decimal Value", "decimal? Value")]
    [InlineData("Pieces", "long Value", "long? Value")]
    [InlineData("InvoiceDay", "global::System.DateOnly Value", "global::System.DateOnly? Value")]
    [InlineData("FuelingMoment", "global::System.DateTime Value", "global::System.DateTime? Value")]
    [InlineData("KmRange", "int Start, int End", "int? Start, int? End")]
    [InlineData("ChipPeriod", "global::System.DateTime From, global::System.DateTime? To", "global::System.DateTime? From, global::System.DateTime? To")]
    [InlineData("Opening", "global::System.DateOnly? Date, decimal? Quantity", "global::System.DateOnly? Date, decimal? Quantity")]
    public void Each_base_gets_its_factories_over_its_primary_constructor(string name, string parameters, string optional)
    {
        var run = Run(ValueObjects);

        var generated = run.GeneratedSource(name + ".Value.g.cs");

        // A record declared from Moment or Day hides the base's own Create and CreateOptional, which Moment and Day have
        // as they are held as they are.
        var hides = name is "InvoiceDay" or "FuelingMoment" ? "new " : "";

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains($"public static {hides}{name} Create({parameters}, string? field = null)", generated, StringComparison.Ordinal);
        Assert.Contains($"public static bool TryCreate({parameters}, [global::System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out {name}? result,", generated, StringComparison.Ordinal);
        Assert.Contains($"public static {hides}{name}? CreateOptional({optional}, string? field = null)", generated, StringComparison.Ordinal);
        Assert.Contains("= new " + name + "(", generated, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_value_object_of_one_value_is_registered_for_a_model_that_holds_it_as_it_is()
    {
        var run = Run(ValueObjects + "internal static partial class Hidden { private sealed partial record Secret(string Value) : Text(Value); }");

        var fields = run.GeneratedSource("RaskValueFields.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("[global::System.Runtime.CompilerServices.ModuleInitializer]", fields, StringComparison.Ordinal);
        Assert.Contains(".Field<global::Shop.Pieces, long>(static v => v.Value, global::Shop.Pieces.TryCreate, static () => global::Shop.Pieces.__Field);", fields, StringComparison.Ordinal);
        Assert.Contains(".Field<global::Shop.DriverName, string>(", fields, StringComparison.Ordinal);
        Assert.DoesNotContain(".Field<global::Shop.KmRange", fields, StringComparison.Ordinal);
        Assert.DoesNotContain("Secret", fields, StringComparison.Ordinal);
    }

    [Fact]
    public void Each_value_object_of_several_values_gets_a_draft_a_model_that_holds_it_binds_a_member_at_a_time()
    {
        var run = Run(ValueObjects + "public sealed partial record Seal(int Count, string Mark) : Value;");

        var fields = run.GeneratedSource("RaskValueFields.g.cs");
        var seal = run.GeneratedSource("Seal.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(".Group<global::Shop.KmRange, global::Shop.KmRange.__Draft>(static () => new global::Shop.KmRange.__Draft(), static () => global::Shop.KmRange.__Field);", fields, StringComparison.Ordinal);
        Assert.Contains(".Group<global::Shop.Opening, global::Shop.Opening.__Draft>(static () => new global::Shop.Opening.__Draft(), null);", fields, StringComparison.Ordinal);
        Assert.Contains("public int? Count { get => __Count; set { __Count = value; OnTyped(); } }", seal, StringComparison.Ordinal);
        Assert.Contains(".Missing(\"Mark\")", seal, StringComparison.Ordinal);
        Assert.Contains("global::Shop.Seal.TryCreate(__Count.GetValueOrDefault(), __Mark!, out var __made, out problems)", seal, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_a_value_object_of_one_value_gets_the_rule_a_form_asks()
    {
        var run = Run(ValueObjects);

        var name = run.GeneratedSource("DriverName.Value.g.cs");
        var range = run.GeneratedSource("KmRange.Value.g.cs");

        Assert.Contains("__Problems(string? value)", name, StringComparison.Ordinal);
        Assert.DoesNotContain("__Problems", range, StringComparison.Ordinal);
    }

    // Moment and Day are held as they are, with Create, Parse, Check and the rest of their own: a record declared from
    // either hides each one it shares by signature, so the build says nothing of it, and a call on the record binds to
    // the record's own, never ambiguously to the base's.
    [Fact]
    public void A_record_declared_from_moment_or_day_hides_their_own_members_without_a_warning()
    {
        var run = Run(ValueObjects + """
            public static class Use
            {
                public static FuelingMoment Made(DateTime at) => FuelingMoment.TryCreate(at, out var made, out _) ? made : FuelingMoment.Parse("2026-01-01T00:00:00Z");
                public static InvoiceDay Due(DateOnly on) => InvoiceDay.CreateOptional(on) ?? InvoiceDay.Create(on);
                public static Moment Plain(DateTime at) => Moment.TryCreate(at, out var made, out _) ? made : Moment.Now;
                public static bool Earlier(FuelingMoment a, FuelingMoment b) => a < b;
            }
            """);

        var generated = run.RunResult.Results.SelectMany(static r => r.GeneratedSources)
            .Select(static g => CSharpSyntaxTree.ParseText(g.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: g.HintName));
        var warnings = run.Compilation.AddSyntaxTrees(generated).GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(static d => d.Id is "CS0108" or "CS0109" or "CS0114" or "CS0121" or "CS8197")
            .Select(static d => d.ToString())
            .ToList();

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Empty(warnings);
        Assert.Contains("public static new FuelingMoment FromLocal(", run.GeneratedSource("FuelingMoment.Value.g.cs"), StringComparison.Ordinal);
        Assert.Contains("public static new InvoiceDay Parse(", run.GeneratedSource("InvoiceDay.Value.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_moment_and_a_day_are_read_from_text_and_a_record_s_own_Parse_is_kept()
    {
        var run = Run("""
            public sealed partial record SentAt(System.DateTime Value) : Moment(Value);
            public sealed partial record DueOn(System.DateOnly Value) : Day(Value);
            public sealed partial record Seats(int Value) : Integer(Value, Min: 1);
            public sealed partial record OwnAt(System.DateTime Value) : Moment(Value)
            {
                public static OwnAt Parse(string text) => Create(System.DateTime.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
            }
            """);

        var sent = run.GeneratedSource("SentAt.Value.g.cs");
        var due = run.GeneratedSource("DueOn.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static new SentAt Parse(string text, string? format = null, string? field = null) =>", sent, StringComparison.Ordinal);
        Assert.Contains("GeneratedValueRules.TryParseMoment(text, format, out var __read)", sent, StringComparison.Ordinal);
        Assert.Contains("GeneratedValueRules.ParseDay(text, format)", due, StringComparison.Ordinal);
        Assert.DoesNotContain("Parse(", run.GeneratedSource("Seats.Value.g.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("Parse(", run.GeneratedSource("OwnAt.Value.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Value_objects_over_dates_compile_in_a_file_that_imports_no_System()
    {
        const string source = """
            using Rask.Data;
            using Rask.Values;
            namespace Shop;

            public sealed class Reminder : Aggregate<System.Guid>
            {
                public Moment CreatedAt { get; }
                public Moment UpdatedAt { get; }

                private Reminder() { }
                public SentAt Sent { get; private set; } = SentAt.Create(new System.DateTime(2026, 1, 1));
                public DueOn? Due { get; private set; }
                public Stamp? Stamped { get; private set; }
                public Window? Open { get; private set; }
                public System.DateTime Plain { get; private set; }
                public System.DateOnly? PlainDay { get; private set; }

                public new void Delete() => base.Delete();
            }

            public sealed partial record SentAt(System.DateTime Value) : Moment(Value);
            public sealed partial record DueOn(System.DateOnly Value) : Day(Value, NotAfterToday: true);
            public sealed partial record Stamp(System.DateTime Value) : Value;
            public sealed partial record Window(System.DateTime From, System.DateTime? To) : Rask.Values.Range(From, To);
            public sealed partial record Slot(System.DateOnly? Date, System.TimeSpan? Length) : Value;
            public sealed class Booking
            {
                public SentAt? Sent { get; set; }
                public DueOn? Due { get; set; }
                public Window? Open { get; set; }
                public Slot? At { get; set; }
            }
            """;

        var run = GeneratorHarness.Run(
            source,
            [new ValueObjectFactoryGenerator(), new ModelInputGenerator()],
            ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore"]);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("__Draft", run.GeneratedSource("Window.Value.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_record_of_one_member_declared_from_Value_gets_the_rule_a_form_asks_and_one_of_two_does_not()
    {
        var run = Run("""
            public sealed partial record Rank(int Value) : Value;
            public sealed partial record Pair(int A, int B) : Value;
            public sealed partial record Seats(int Value) : Integer(Value, Min: 1);
            """);

        var rank = run.GeneratedSource("Rank.Value.g.cs");
        var pair = run.GeneratedSource("Pair.Value.g.cs");
        var seats = run.GeneratedSource("Seats.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("__Problems(int? value)", rank, StringComparison.Ordinal);
        Assert.DoesNotContain("__Problems", pair, StringComparison.Ordinal);
        Assert.Contains("__Problems(int? value)", seats, StringComparison.Ordinal);
    }

    [Fact]
    public void A_one_value_value_object_gets_a_public_Check_in_the_shape_of_a_fields_rule()
    {
        var run = Run(ValueObjects + """
            public sealed class Field<T>
            {
                public Field<T> Validate(Rask.Core.Forms.Validate<T> rule) => this;
            }
            public static class Form
            {
                public static void Bind()
                {
                    new Field<string>().Validate(DriverName.Check);
                    new Field<decimal>().Validate(Litres.Check);
                    new Field<decimal?>().Validate(Litres.Check);
                }
            }
            """, "Rask.Core");

        var name = run.GeneratedSource("DriverName.Value.g.cs");
        var litres = run.GeneratedSource("Litres.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static global::System.Collections.Generic.IEnumerable<string> Check(string? value) => __Problems(value);", name, StringComparison.Ordinal);
        Assert.Contains("Check(decimal? value)", litres, StringComparison.Ordinal);
        Assert.Contains("Check(decimal value)", litres, StringComparison.Ordinal);
        Assert.DoesNotContain("Check(", run.GeneratedSource("KmRange.Value.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void CreateOptional_refuses_only_the_members_that_may_not_be_empty()
    {
        var run = Run(ValueObjects);

        var range = run.GeneratedSource("KmRange.Value.g.cs");
        var period = run.GeneratedSource("ChipPeriod.Value.g.cs");

        Assert.Contains("Missing(\"Start\")", range, StringComparison.Ordinal);
        Assert.Contains("Missing(\"End\")", range, StringComparison.Ordinal);
        Assert.Contains("Missing(\"From\")", period, StringComparison.Ordinal);
        Assert.DoesNotContain("Missing(\"To\")", period, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("DriverName", "__Facets => global::Rask.Core.Forms.StatedRules.Facets(typeof(DriverName), \"Value\", new(MaxLength: 1000));")]
    [InlineData("ChipCode", "__Facets => global::Rask.Core.Forms.StatedRules.Facets(typeof(ChipCode), \"Value\", new(MaxLength: 1000));")]
    [InlineData("Litres", "__Facets => global::Rask.Core.Forms.StatedRules.Facets(typeof(Litres), \"Value\", new(Scale: 2));")]
    public void The_column_facets_are_read_from_the_base_arguments_constants_included(string name, string facets)
    {
        var run = Run(ValueObjects);

        var generated = run.GeneratedSource(name + ".Value.g.cs");

        Assert.Contains(facets, generated, StringComparison.Ordinal);
    }

    [Fact]
    public void The_registry_hands_the_column_the_facets_the_value_object_declares()
    {
        var run = GeneratorHarness.Run(
            Usings + ValueObjects + Holder,
            [new ValueObjectFactoryGenerator(), new ModelRegistryGenerator()],
            ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore"]);

        var registry = run.GeneratedSource("ModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("(global::Shop.DriverName v) => v.Value, global::Shop.DriverName.__Facets)", registry, StringComparison.Ordinal);
        Assert.Contains("(global::Shop.Pieces v) => v.Value)", registry, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_generated_member_is_documented_for_an_app_that_writes_its_documentation_file()
    {
        // An app with GenerateDocumentationFile and warnings as errors failed on CS1573 in the generated half: Create
        // documented its field and none of the value object's own parameters.
        var parse = new CSharpParseOptions(LanguageVersion.Latest, DocumentationMode.Diagnose);
        var run = Run(ValueObjects.Replace(
            "public sealed partial record", "/// <summary>A value.</summary>\npublic sealed partial record", StringComparison.Ordinal));
        var source = run.Compilation.SyntaxTrees.Single();

        var documented = run.RunResult.GeneratedTrees
            .Where(t => t.FilePath.EndsWith(".Value.g.cs", StringComparison.Ordinal))
            .Select(t => CSharpSyntaxTree.ParseText(
                t.GetText(TestContext.Current.CancellationToken), parse, t.FilePath, TestContext.Current.CancellationToken))
            .ToList();
        var compilation = run.Compilation
            .ReplaceSyntaxTree(source, source.WithRootAndOptions(source.GetRoot(TestContext.Current.CancellationToken), parse))
            .AddSyntaxTrees(documented);
        var findings = compilation.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(d => d.Id.StartsWith("CS15", StringComparison.Ordinal) && d.Location.SourceTree is { } tree && documented.Contains(tree))
            .Select(d => d.Id + " " + d.GetMessage(System.Globalization.CultureInfo.InvariantCulture))
            .ToList();

        Assert.Equal(9, documented.Count);
        Assert.Empty(findings);
    }

    [Fact]
    public void Only_a_value_of_one_member_declared_from_Value_without_its_own_ToString_gets_one()
    {
        var run = Run("""
            public sealed partial record Chip(string Value) : Value;
            public sealed partial record Reading(decimal? Value) : Value;
            public sealed partial record Sign(int Value) : Value { public override string ToString() => "#"; }
            public sealed partial record Driver(string Value) : Text(Value);
            public sealed partial record Pair(int A, int B) : Value;
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public override string ToString() => Value;", run.GeneratedSource("Chip.Value.g.cs"), StringComparison.Ordinal);
        Assert.Contains(
            "ToString() => Value?.ToString(null, global::System.Globalization.CultureInfo.InvariantCulture) ?? \"\";",
            run.GeneratedSource("Reading.Value.g.cs"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("ToString()", run.GeneratedSource("Sign.Value.g.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("ToString()", run.GeneratedSource("Driver.Value.g.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("ToString()", run.GeneratedSource("Pair.Value.g.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_date_of_a_one_member_Value_record_prints_as_ISO_8601_like_Day_and_Moment()
    {
        var run = Run("""
            public sealed partial record Due(DateOnly Value) : Value;
            public sealed partial record Seen(DateTime? Value) : Value;
            """);

        var due = run.GeneratedSource("Due.Value.g.cs");
        var seen = run.GeneratedSource("Seen.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("Value.ToString(\"yyyy-MM-dd\", global::System.Globalization.CultureInfo.InvariantCulture)", due, StringComparison.Ordinal);
        Assert.Contains("Value?.ToString(\"yyyy-MM-ddTHH:mm:ss\", global::System.Globalization.CultureInfo.InvariantCulture)", seen, StringComparison.Ordinal);
    }

    [Fact]
    public void A_library_on_Rask_alone_gets_its_value_objects_Create_with_no_data_layer()
    {
        var run = GeneratorHarness.RunWithout(
            """
            using Rask.Values;
            namespace Parts;
            public sealed partial record Plate(string Value) : Text(Value, MaxLength: 10);
            public static class Use
            {
                public static Plate Make(string text) => Plate.Create(text, "Plate");
            }
            """,
            new ValueObjectFactoryGenerator(),
            ["Rask.Data", "Rask.Cqrs"],
            "Rask.Core", "Rask.Wire");

        var plate = run.GeneratedSource("Plate.Value.g.cs");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public static Plate Create(", plate, StringComparison.Ordinal);
    }

    [Fact]
    public void No_module_initializer_is_written_since_the_bases_word_their_rules_from_the_catalog_themselves()
    {
        var run = Run(ValueObjects, "Rask.Core");

        var initializer = run.HasGeneratedSource("__RaskValueWords");

        Assert.False(initializer);
        Assert.Empty(run.GeneratedCompileErrors());
    }

    [Fact]
    public void A_value_object_nested_in_a_partial_type_is_generated_inside_it()
    {
        var run = Run("""
            public static partial class Fleet
            {
                public sealed partial record Plate(string Value) : Text(Value, MaxLength: 10);
            }
            """);

        var generated = run.GeneratedSource("Plate.Value.g.cs");

        Assert.Empty(run.Diagnostics);
        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("partial class Fleet", generated, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("public partial record Plate(string Value) : Text(Value, MaxLength: 10);", "Text", "'sealed'")]
    [InlineData("public sealed record Plate(string Value) : Text(Value, MaxLength: 10);", "Text", "'partial'")]
    [InlineData("public record Plate(string Value) : Text(Value, MaxLength: 10);", "Text", "'sealed partial'")]
    [InlineData("public record Plate(int Start, int End) : Range(Start, End);", "Range", "'sealed partial'")]
    [InlineData("public sealed record Plate(int Count) : Value;", "Value", "'partial'")]
    public void A_record_that_is_not_sealed_partial_is_RASK129(string declaration, string valueBase, string lacks)
    {
        var run = Run(declaration);

        var diagnostic = Assert.Single(run.Diagnostics, d => d.Id == "RASK129");

        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("'Plate' is declared from Rask.Values." + valueBase + ", so it must be " + lacks, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.DoesNotContain(run.RunResult.Results.SelectMany(r => r.GeneratedSources), s => s.HintName.Contains("Plate", StringComparison.Ordinal));
    }

    [Fact]
    public void A_value_object_nested_in_a_type_that_is_not_partial_is_RASK129()
    {
        var run = Run("""
            public static class Fleet
            {
                public sealed partial record Plate(string Value) : Text(Value, MaxLength: 10);
            }
            """);

        var diagnostic = Assert.Single(run.Diagnostics, d => d.Id == "RASK129");

        Assert.Contains("'Fleet', which it is nested in", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_sealed_partial_record_and_an_ordinary_record_are_not_RASK129()
    {
        var run = Run(ValueObjects + "public record Other(string Value);");

        var diagnostics = run.Diagnostics;

        Assert.DoesNotContain(diagnostics, d => d.Id == "RASK129");
    }

    // ---- RASK127 ----

    private const string Plate = """
        using Rask.Data;
        using Rask.Values;
        using Range = Rask.Values.Range;
        namespace Shop;
        public sealed partial record Plate(string Value) : Text(Value, MaxLength: 10)
        {
            public static Plate Blank() => new("x");
            public Plate Same() => this with { };
        }
        public sealed partial record Km(int Start, int End) : Range(Start, End);
        public static class Elsewhere
        {
            ELSEWHERE
        }
        """;

    [Theory]
    [InlineData("public static Plate Make() => new Plate(\"a\");", "Plate", "Text")]
    [InlineData("public static Km Make() => new(1, 2);", "Km", "Range")]
    public async Task A_value_object_made_with_new_outside_its_type_is_RASK127(string elsewhere, string name, string valueBase)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new ValueObjectCreationAnalyzer(), Plate.Replace("ELSEWHERE", elsewhere, StringComparison.Ordinal));

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK127", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains($"'{name}' is declared from Rask.Values.{valueBase}, so it is made only by '{name}.Create(…)'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_with_outside_its_type_is_RASK127()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new ValueObjectCreationAnalyzer(), Plate.Replace("ELSEWHERE", "public static Km Copy(Km k) => k with { End = 5 };", StringComparison.Ordinal));

        var diagnostic = Assert.Single(diagnostics);

        Assert.Contains("instead of 'with'", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task New_and_with_inside_its_own_type_and_on_other_records_are_fine()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new ValueObjectCreationAnalyzer(),
            Plate.Replace("ELSEWHERE", "public record Other(string Value); public static Other Make() => new Other(\"a\") with { };", StringComparison.Ordinal));

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Theory]
    [InlineData("public static Moment At() => new Moment(System.DateTime.UtcNow);")]
    [InlineData("public static Day On() => new(new System.DateOnly(2026, 1, 1));")]
    [InlineData("public static Moment Later(Moment m) => m with { };")]
    public async Task Rasks_own_Moment_and_Day_are_made_with_new_and_told_nothing(string elsewhere)
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new ValueObjectCreationAnalyzer(), Plate.Replace("ELSEWHERE", elsewhere, StringComparison.Ordinal));

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task A_moment_of_the_apps_own_made_with_new_is_still_RASK127()
    {
        var source = Plate.Replace("ELSEWHERE", "public static Fuelled Make() => new Fuelled(System.DateTime.UtcNow);", StringComparison.Ordinal)
            + "\npublic sealed partial record Fuelled(System.DateTime Value) : Moment(Value, NotAfterNow: true);\n";

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new ValueObjectCreationAnalyzer(), source);

        Assert.Equal("RASK127", Assert.Single(diagnostics).Id);
    }

    [Fact]
    public async Task An_entitys_getter_that_is_a_new_is_read_by_a_query_and_not_RASK127_but_its_method_is()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new ValueObjectCreationAnalyzer(),
            Plate.Replace("ELSEWHERE", "", StringComparison.Ordinal) + """
                public sealed class Car : Aggregate<System.Guid>
                {
                    private Car() { }
                    public string Code { get; private set; } = "";
                    public Plate Shown => new(Code);
                    public Plate Made() => new(Code);
                }
                """);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK127", diagnostic.Id);
        var line = diagnostic.Location.SourceTree!.GetText(TestContext.Current.CancellationToken)
            .Lines[diagnostic.Location.GetLineSpan().StartLinePosition.Line].ToString();
        Assert.Contains("Made()", line, StringComparison.Ordinal);
    }

    // ---- RASK128 ----

    private static Task<IReadOnlyList<Diagnostic>> Configured(string configure) =>
        ModelStateAnalyzerHarness.RunAsync(new ValueObjectColumnFacetAnalyzer(), $$"""
            using System;
            using Microsoft.EntityFrameworkCore;
            using Microsoft.EntityFrameworkCore.Metadata.Builders;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);
            public sealed partial record Litres(decimal Value) : Number(Value, Min: 1, Scale: 2, Precision: 9);
            public sealed partial record Note(string Value) : Text(Value, 0, 2);
            public sealed partial record Ordered(string Value) : Text(Value, 1000);
            public sealed class Delivery : Aggregate<Guid>
            {
                private Delivery() { }
                public DriverName Driver { get; private set; } = null!;
                public Litres Fuel { get; private set; } = null!;
                public Note Remark { get; private set; } = null!;
                public Ordered Line { get; private set; } = null!;
                public static void Configure(EntityTypeBuilder<Delivery> builder)
                {
                    {{configure}}
                }
            }
            """);

    [Theory]
    [InlineData("builder.Property(d => d.Driver).HasMaxLength(200);", "declares MaxLength: 1000, but 'HasMaxLength' gives its column a length of 200")]
    [InlineData("builder.Property(d => d.Line).HasMaxLength(200);", "declares MaxLength: 1000, but 'HasMaxLength' gives its column a length of 200")]
    [InlineData("builder.Property(d => d.Driver).HasColumnType(\"nvarchar(max)\");", "gives its column no length")]
    [InlineData("builder.Property(d => d.Fuel).HasPrecision(18, 4);", "declares Precision: 9, Scale: 2, but 'HasPrecision' gives its column a precision of 18 and a scale of 4")]
    [InlineData("builder.Property(d => d.Fuel).HasColumnType(\"decimal(9,3)\");", "a precision of 9 and a scale of 3")]
    public async Task A_configured_facet_other_than_the_value_objects_is_RASK128(string configure, string said)
    {
        var diagnostics = await Configured(configure);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK128", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Contains(said, diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("builder.Property(d => d.Driver).HasMaxLength(1000);")]
    [InlineData("builder.Property(d => d.Fuel).HasPrecision(9, 2);")]
    [InlineData("builder.Property(d => d.Fuel).HasColumnType(\"decimal(9, 2)\");")]
    [InlineData("builder.Property(d => d.Remark).HasMaxLength(50);")]
    [InlineData("var length = 200; builder.Property(d => d.Driver).HasMaxLength(length);")]
    public async Task A_configured_facet_that_agrees_or_is_not_literal_is_fine(string configure)
    {
        var diagnostics = await Configured(configure);

        var none = diagnostics;

        Assert.Empty(none);
    }

    private static Task<IReadOnlyList<Diagnostic>> Attributed(string attribute, string property) =>
        ModelStateAnalyzerHarness.RunAsync(new ValueObjectColumnFacetAnalyzer(), $$"""
            using System;
            using System.ComponentModel.DataAnnotations;
            using Microsoft.EntityFrameworkCore;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);
            public sealed partial record Litres(decimal Value) : Number(Value, Min: 1, Scale: 2, Precision: 9);
            public sealed class Delivery : Aggregate<Guid>
            {
                private Delivery() { }
                {{attribute}}
                {{property}}
            }
            """);

    [Theory]
    [InlineData("[MaxLength(200)]", "public DriverName Driver { get; private set; } = null!;", "declares MaxLength: 1000, but [MaxLength] gives its column a length of 200")]
    [InlineData("[StringLength(50)]", "public DriverName? Driver { get; private set; }", "declares MaxLength: 1000, but [StringLength] gives its column a length of 50")]
    [InlineData("[MaxLength]", "public DriverName Driver { get; private set; } = null!;", "[MaxLength] gives its column no length")]
    [InlineData("[Precision(18, 4)]", "public Litres Fuel { get; private set; } = null!;", "declares Precision: 9, Scale: 2, but [Precision] gives its column a precision of 18 and a scale of 4")]
    public async Task An_attribute_giving_the_column_a_facet_other_than_the_value_objects_is_RASK128(string attribute, string property, string said)
    {
        var diagnostics = await Attributed(attribute, property);

        var diagnostic = Assert.Single(diagnostics);

        Assert.Equal("RASK128", diagnostic.Id);
        Assert.Contains(said, diagnostic.GetMessage(), StringComparison.Ordinal);
        Assert.StartsWith(attribute.Trim('[', ']'), diagnostic.Location.SourceTree!.ToString()[diagnostic.Location.SourceSpan.Start..], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[MaxLength(1000)]", "public DriverName Driver { get; private set; } = null!;")]
    [InlineData("[StringLength(1000)]", "public DriverName Driver { get; private set; } = null!;")]
    [InlineData("[Precision(9, 2)]", "public Litres Fuel { get; private set; } = null!;")]
    [InlineData("[Required]", "public DriverName? Driver { get; private set; }")]
    [InlineData("[MaxLength(10)]", "public string Name { get; private set; } = \"\";")]
    public async Task An_attribute_that_agrees_with_the_value_object_or_gives_no_facet_is_fine(string attribute, string property)
    {
        var diagnostics = await Attributed(attribute, property);

        var none = diagnostics;

        Assert.Empty(none);
    }

    // ---- RASK130 ----

    private const string Entity = """
        using System;
        using System.Collections.Generic;
        using Rask.Data;
        using Rask.Values;
        namespace Shop;
        public enum Kind { A, B }
        public readonly record struct CustomerId(Guid Value);
        public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 100);
        public sealed class Delivery : Aggregate<Guid>
        {
            public Moment CreatedAt { get; }
            public Moment UpdatedAt { get; }

            private Delivery() { }
            public string Note { get; private set; } = "";
            public decimal? Litres { get; private set; }
            public DateOnly Day { get; private set; }
            public Guid Reference { get; private set; }
            public bool Done { get; private set; }
            public Kind Kind { get; private set; }
            public CustomerId Customer { get; private set; }
            public DriverName Driver { get; private set; } = null!;
            public List<string> Tags { get; private set; } = [];
            public string Display => Note + "!";
        }
        """;

    [Fact]
    public async Task A_bare_primitive_an_aggregate_stores_is_a_RASK130_suggestion()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new PrimitiveStatePropertyAnalyzer(), Entity);

        var flagged = diagnostics.Select(d => d.Flagged()).ToList();

        Assert.Equal(["Note", "Litres", "Day", "Reference"], flagged);
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Info, d.Severity));
        Assert.Contains("'Delivery.Litres' is a bare 'decimal?' — declare a value object for it", diagnostics[1].GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_bare_Guid_is_told_to_take_a_typed_id_not_a_value_object()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new PrimitiveStatePropertyAnalyzer(), Entity);

        var reference = diagnostics.Single(d => d.Flagged() == "Reference").GetMessage();

        Assert.Contains("'Delivery.Reference' is a bare 'Guid' — declare a strongly-typed id for it", reference, StringComparison.Ordinal);
        Assert.DoesNotContain("value object", reference, StringComparison.Ordinal);
    }

    // The scaffold's own User (src/Rask.Templates/server/Features/Shared/User.cs) and an order that names the account it
    // was placed by: a strict app starts with no RASK130 of its own, and the account is a typed id over the user's Guid.
    [Fact]
    public async Task The_scaffolds_user_and_a_typed_reference_to_it_are_not_RASK130()
    {
        var source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Shop;
            public readonly partial record struct AccountId(Guid Value);
            public sealed partial record UserDisplayName(string Value) : Text(Value, MaxLength: 100, Required: false);
            public sealed class User : Aggregate<Guid>
            {
                public UserDisplayName? DisplayName { get; private set; }
            }
            public sealed class Order : Aggregate<Guid>
            {
                private Order() { }
                public AccountId? Account { get; private set; }
            }
            """;

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(new PrimitiveStatePropertyAnalyzer(), source);

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public async Task An_app_that_sets_RaskStrict_is_warned_about_a_bare_primitive()
    {
        var strict = StrictConfig.Severity("RASK130");

        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new PrimitiveStatePropertyAnalyzer(), Entity, options => options.WithSpecificDiagnosticOptions([new("RASK130", strict)]));

        Assert.Equal(ReportDiagnostic.Warn, strict);
        Assert.Equal(4, diagnostics.Count);
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Warning, d.Severity));
    }

    [Fact]
    public async Task A_class_that_is_not_an_entity_is_not_RASK130()
    {
        var diagnostics = await ModelStateAnalyzerHarness.RunAsync(
            new PrimitiveStatePropertyAnalyzer(), "namespace Shop; public sealed class Form { public string Name { get; set; } = \"\"; }");

        var none = diagnostics;

        Assert.Empty(none);
    }

    [Fact]
    public void A_range_derived_from_DateRange_gets_its_constructor_and_makers_its_TryCreate_out_var_typed_as_itself_and_both_kinds_map_to_columns_named_after_their_property()
    {
        var run = GeneratorHarness.Run(
            Usings + """
                public sealed partial record RefundPeriod : DateRange
                {
                    protected override IEnumerable<Problem> Rules()
                    {
                        if (From.Year < 2017)
                        {
                            yield return Problem.At(From, "Too early.");
                        }
                    }
                }
                public sealed class Vehicle : Aggregate<Guid>
                {
                    private Vehicle() { }
                    public RefundPeriod? Refund { get; private set; }
                    public DateRange Dates { get; private set; } = DateRange.Month(2026, 1);
                    public void Refunded(DateOnly from, DateOnly to) => Refund = RefundPeriod.Create(from, to, nameof(Refund));
                    public bool Covers(DateOnly day) => Refund is { } refund && refund.Contains(day) && Dates.Contains(day);
                }
                public static class Refunds
                {
                    // The derived range's own TryCreate, its out variable typed as the derived range: no cast, no ambiguity.
                    public static RefundPeriod? Tried(DateOnly from, DateOnly to) =>
                        RefundPeriod.TryCreate(from, to, out var refund, out var problems) && problems.Count == 0 ? Kept(refund) : null;

                    private static RefundPeriod Kept(RefundPeriod refund) => refund;
                }
                """,
            [new ValueObjectFactoryGenerator(), new ModelRegistryGenerator()],
            ["Rask.Data", "Rask.Cqrs", "Rask.Wire", "Microsoft.EntityFrameworkCore"]);

        var range = run.GeneratedSource("RefundPeriod.Value.g.cs");
        var registry = run.GeneratedSource("__RaskModelRegistry");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("public RefundPeriod(global::System.DateOnly From, global::System.DateOnly To)", range, StringComparison.Ordinal);
        Assert.Contains("public static new RefundPeriod Create(global::System.DateOnly From, global::System.DateOnly To, string? field = null)", range, StringComparison.Ordinal);
        Assert.Contains("public static new RefundPeriod? CreateOptional(global::System.DateOnly? From, global::System.DateOnly? To, string? field = null)", range, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.ValueObjectColumn.Held(b0.Property(x => x.From), \"RefundFrom\");", registry, StringComparison.Ordinal);
        Assert.Contains("global::Rask.Data.ValueObjectColumn.Held(b0.Property(x => x.To), \"DatesTo\");", registry, StringComparison.Ordinal);
    }
}
