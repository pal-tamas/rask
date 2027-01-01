using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Batteries.Generators.Analyzers;

namespace Rask.Batteries.Generators.Tests;

/// <summary>
///     An expression-bodied getter a query can hold is carried by the read face and handed to Rask as its body, over the
///     entity and over the face. RASK297: a query reads a getter whose body no query can hold, said where it reads it.
/// </summary>
public class QueriedGetterTests
{
    private const string Fleet = """
        using System;
        using System.Collections.Generic;
        using System.Linq;
        using Microsoft.EntityFrameworkCore;
        using Rask.Data;
        namespace Fleet;
        public enum ParcelState { Normal, Voided }
        public sealed class Parcel : Aggregate<Guid>
        {
            private readonly List<ParcelPart> _parts = [];
            private Parcel() { }
            public int? MergedParentId { get; private set; }
            public ParcelState State { get; private set; }
            public string Plate { get; private set; } = "";
            public IReadOnlyCollection<ParcelPart> Parts => _parts;
            public bool Counts => MergedParentId == null && State == ParcelState.Normal;
            public decimal Litres => Parts.Sum(part => part.Litres);
            public bool Big => Counts && Litres > 100m;
            public string Display => Format(Plate);
            private static string Format(string plate) => plate.ToUpperInvariant();
        }
        public sealed class ParcelPart : Entity<Guid>
        {
            private ParcelPart() { }
            public decimal Litres { get; private set; }
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(source, [new ReadModelGenerator()], "Rask.Data", "Rask.Core", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void The_read_face_carries_a_getter_a_query_can_hold_and_rask_is_handed_both_bodies()
    {
        var run = Run(Fleet);

        var face = run.GeneratedSource("Fleet_ParcelRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "public bool Counts => ((this.MergedParentId == null) && (this.State == global::Fleet.ParcelState.Normal));",
            face, StringComparison.Ordinal);
        Assert.Contains("public decimal Litres => global::System.Linq.Enumerable.Sum(this.Parts, part => part.Litres);", face, StringComparison.Ordinal);
        Assert.Contains(
            "DeclareGetter<global::Fleet.Parcel, bool>(\"Counts\", __row => ((__row.MergedParentId == null) && (__row.State == global::Fleet.ParcelState.Normal)));",
            face, StringComparison.Ordinal);
        Assert.Contains("DeclareGetter<global::Fleet.ParcelRead, bool>(\"Big\", __row => (__row.Counts && (__row.Litres > 100m)));", face, StringComparison.Ordinal);
    }

    // `Autos => All & ~AutoOff`: the constant went out as its number, and the read face did not build.
    [Fact]
    public void A_constant_of_an_enum_goes_out_as_a_value_of_it_private_or_not()
    {
        var run = Run("""
            using System;
            using Rask.Data;
            namespace Fleet;
            [Flags] public enum Auto : byte { None = 0, Clock = 1, Status = 2, Chips = 4 }
            public sealed class Machine : Aggregate<Guid>
            {
                private const Auto All = Auto.Clock | Auto.Status | Auto.Chips;
                public const Auto Quiet = Auto.None;
                private Machine() { }
                public Auto AutoOff { get; private set; }
                public Auto Autos => All & ~AutoOff;
                public bool Rests => Autos == Quiet;
            }
            """);

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("((global::Fleet.Auto)(7))", run.GeneratedSource("Fleet_MachineRead"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_getter_that_makes_a_value_object_through_its_own_Create_keeps_the_type_the_source_names()
    {
        const string source = """
            using System;
            using Rask.Data;
            using Rask.Values;
            namespace Land;
            public sealed partial record ParcelDay(DateOnly Value) : Day(Value);
            public sealed class Parcel : Aggregate<Guid>
            {
                private Parcel() { }
                public DateOnly Start { get; private set; }
                public ParcelDay FirstDay => ParcelDay.Create(Start);
            }
            """;

        var run = GeneratorHarness.Run(
            source, [new ReadModelGenerator(), new ValueObjectFactoryGenerator()], "Rask.Data", "Rask.Core", "Rask.Wire", "Microsoft.EntityFrameworkCore");

        var face = run.GeneratedSource("Land_ParcelRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains("global::Land.ParcelDay.Create(", face, StringComparison.Ordinal);
        Assert.DoesNotContain("global::Rask.Values.Day.Create(", face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_getter_no_query_can_hold_is_left_off_the_face_and_handed_to_nobody()
    {
        var run = Run(Fleet);

        var face = run.GeneratedSource("Fleet_ParcelRead");

        Assert.DoesNotContain("Display", face, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_query_of_the_entity_reading_a_getter_that_calls_the_apps_method_is_RASK297_naming_both()
    {
        var source = Fleet + """
            public static class Reads
            {
                public static IQueryable<Parcel> Shown(IQueryable<Parcel> q) => q.Where(f => f.Display == "X");
            }
            """;

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Display", diagnostic.Flagged());
        Assert.StartsWith("'Display' cannot be read in a query: 'Format(Plate)' calls Parcel.Format()", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reading_that_getter_on_the_read_face_is_RASK297_too()
    {
        var source = Fleet + """
            public static class Rows
            {
                public static object Shown(IQueryable<ParcelRead> q) => q.Where(f => f.Display == "X");
            }
            """;

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("Display", diagnostic.Flagged());
        Assert.Contains("a method of the app", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_getter_a_query_can_hold_a_selector_and_a_read_in_memory_are_not_RASK297()
    {
        var source = Fleet + """
            public static class Reads
            {
                public static IQueryable<Parcel> Counted(IQueryable<Parcel> q) => q.Where(f => f.Counts && f.Big).OrderBy(f => f.Litres);
                public static IQueryable<ParcelRead> Rows(IQueryable<ParcelRead> q) => q.Where(f => f.Counts && f.Big);
                public static System.Linq.Expressions.Expression<Func<Parcel, string>> Column() => f => f.Display;
                public static string Shown(Parcel parcel) => parcel.Display;
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Empty(diagnostics);
    }

    // What a getter's body may say is what a query can: each part, read or refused naming why.
    [Theory]
    [InlineData("public bool A => Plate is null;", "tests a pattern")]
    [InlineData("public int A => Plate.Length switch { _ => 1 };", "tests a pattern")]
    [InlineData("public bool A => Plate as object == null;", "tests a pattern")]
    [InlineData("public int? A => Plate?.Length;", "reads through ?.")]
    [InlineData("public string A => $\"{Plate}\";", "formats text")]
    [InlineData("public System.Func<int> A => () => 1;", "a lambda outside a call")]
    [InlineData("public int A => typeof(string).Name.Length;", "is not one a query can hold")]
    [InlineData("public int A => _hidden;", "reads the field _hidden")]
    [InlineData("public int A => Hidden;", "whose getter is not public")]
    [InlineData("public int A => Loop;", "reads itself back")]
    [InlineData("public string A => Computed;", "C# computes in a block body")]
    [InlineData("public bool A => Parts.Any(p => { return p.Litres > 1m; });", "a lambda with a block body")]
    [InlineData("public decimal A => Parts.Sum((ParcelPart part) => part.Litres);", "names the entity ParcelPart")]
    [InlineData("public int A => GetHashCode();", "a method of the row")]
    [InlineData("public object A => new Helper();", "a type of the app")]
    [InlineData("public System.Func<string> A => Plate.ToString;", "names a method without calling it")]
    [InlineData("public bool A => int.TryParse(Plate, out var n);", "a ref or out argument")]
    [InlineData("public bool A => Display == \"x\";", "a method of the app")]
    [InlineData("public int A => Kept ? 1 : 0;", "which is [NotMapped]")]
    [InlineData("public int A => Hidden3;", "which is not public")]
    [InlineData("public System.Func<string, string> A => Format;", "names a method without calling it")]
    [InlineData("public System.Func<string, string> A => Parcel.Format;", "names a method without calling it")]
    [InlineData("public System.Func<int> A => this.GetHashCode;", "names a method without calling it")]
    [InlineData("public System.Guid A => base.Id;", "reads through base")]
    [InlineData("public int A => Missing();", "could not resolve")]
    [InlineData("public int A => (Missing)Plate.Length;", "could not resolve")]
    [InlineData("public object A => new System.Text.StringBuilder { Capacity = 1 };", "makes an object a query cannot hold")]
    [InlineData("public object A => (System.Collections.Generic.IEnumerable<ParcelPart>)Parts;", "names the entity ParcelPart")]
    [InlineData("public object A => (ParcelPart[])null;", "names the entity ParcelPart")]
    [InlineData("public int A { get { return 1; } }", "block body")]
    [InlineData("public int A { get; set; }", null)]
    [InlineData("public static int A => 1;", null)]
    [InlineData("public int A { get => Plate.Length; }", null)]
    [InlineData("public int A => (Plate.Length);", null)]
    [InlineData("public bool A => this == null;", null)]
    [InlineData("public int A => +Parts.Count - ~Parts.Count;", null)]
    [InlineData("public int A => Shared;", null)]
    [InlineData("public decimal A => decimal.MaxValue;", null)]
    [InlineData("public bool A => Id != System.Guid.Empty;", null)]
    [InlineData("public string A => Plate + S + C + N;", null)]
    [InlineData("public bool A => B && L > 1L && M > 1m && D > 0.1d;", null)]
    [InlineData("public string A => string.Join<int>(\",\", new[] { 1 });", null)]
    [InlineData("public int A => System.Math.Max(val1: 1, val2: 2);", null)]
    [InlineData("public int A => System.Linq.Enumerable.Count(Parts);", null)]
    [InlineData("public bool A => Parts.Any((part) => part.Litres > 1m);", null)]
    [InlineData("public System.TimeSpan A => new System.TimeSpan(1);", null)]
    [InlineData("public Litres A => new(Parts.Sum(part => part.Litres));", null)]
    [InlineData("public int[] A => (int[])null;", null)]
    [InlineData("public string A => Plate.ToUpperInvariant();", null)]
    [InlineData("public bool A => Plate.Equals(\"x\", System.StringComparison.Ordinal);", null)]
    [InlineData("public int A => Plate.Length + Max;", null)]
    [InlineData("public decimal A => -(decimal)Parts.Count;", null)]
    [InlineData("public int[] A => new[] { 1, 2 };", null)]
    [InlineData("public int A => new int[] { 1 }[0];", null)]
    [InlineData("public bool A => !Counts ? default(bool) : Plate!.Length > 0;", null)]
    [InlineData("public string A => nameof(Plate);", null)]
    [InlineData("public int A => System.Math.Max(Plate.IndexOf('x'), 1);", null)]
    [InlineData("public bool A => this.Big && Parts.Any(part => part.Litres > 1m);", null)]
    public void A_getters_body_is_read_part_by_part_or_refused_naming_the_part(string getter, string? refused)
    {
        var source = Fleet.Replace(
            "private static string Format(",
            getter + """

                private int _hidden;
                private int Hidden { get; set; }
                private const int Max = 3;
                public int Loop => Loop2;
                public int Loop2 => Loop;
                public string Computed { get { return Plate; } }
                [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool Kept => Counts;
                private static int Hidden3 => 1;
                public static int Shared => 1;
                private const string S = "s";
                private const char C = 'c';
                private const string N = null;
                private const bool B = true;
                private const long L = 2L;
                private const decimal M = 1.5m;
                private const double D = 0.5d;
                private static string Format(
                """,
            StringComparison.Ordinal) + "\npublic sealed class Helper { }\npublic sealed partial record Litres(decimal Value) : Rask.Values.Number(Value, Min: 0, Scale: 2);\n";
        var compilation = Run(source).Compilation;
        var entity = compilation.GetTypeByMetadataName("Fleet.Parcel")!;
        var property = entity.GetMembers("A").OfType<IPropertySymbol>().Single();

        var problem = QueriedGetterBody.Unqueryable(property, entity, compilation, TestContext.Current.CancellationToken);

        if (refused is null)
        {
            Assert.Null(problem);
        }
        else
        {
            Assert.Contains(refused, problem, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task A_filtered_indexs_filter_a_not_mapped_getter_and_a_block_bodied_one_are_RASK297()
    {
        var source = Fleet.Replace(
            "private static string Format(",
            """
                [System.ComponentModel.DataAnnotations.Schema.NotMapped] public bool Kept => Counts;
                public bool Blocked { get { return Counts; } }
                public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Parcel> builder) =>
                    builder.HasIndex(f => f.Plate).Where(f => f.Display == "X");
                public static IQueryable<Parcel> Kept_(IQueryable<Parcel> q) => q.Where(f => f.Kept).Where(f => f.Blocked);
                private static string Format(
            """,
            StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.Equal(["Display", "Kept", "Blocked"], diagnostics.OrderBy(static d => d.Location.SourceSpan.Start).Select(static d => d.Flagged()));
        Assert.Contains(diagnostics, static d => d.GetMessage().Contains("[NotMapped]", StringComparison.Ordinal));
        Assert.Contains(diagnostics, static d => d.GetMessage().Contains("block body", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_read_face_read_through_a_list_or_a_parenthesized_lambda_is_RASK297_and_a_name_the_entity_lacks_is_not()
    {
        var source = Fleet + """
            public static class Rows
            {
                public static object Listed(System.Collections.Generic.List<ParcelRead> rows) => rows.Where(f => f.Display == "X");
                public static object Sequence(IEnumerable<ParcelRead> rows) => rows.Where((f) => f.Display == "Y");
                public static object Absent(IQueryable<ParcelRead> q) => q.Where(f => f.Nowhere == 1);
            }
            """;

        var diagnostics = await Analyze(source);

        Assert.Equal(2, diagnostics.Count);
        Assert.All(diagnostics, static d => Assert.Equal("Display", d.Flagged()));
    }

    // EF Core's model builder names a member and never runs it — `b.Ignore(p => p.FirstDay)` of a
    // computed getter is no query.
    [Fact]
    public async Task The_model_builders_Ignore_of_a_getter_no_query_can_hold_is_no_RASK297()
    {
        var source = Fleet.Replace(
            "private static string Format(",
            """
                public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Parcel> builder) =>
                    builder.Ignore(f => f.Display);
                private static string Format(
            """,
            StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.Empty(diagnostics);
    }

    // The generated read faces compiled in, as a build has them, and the analyzer over the whole.
    private static async Task<IReadOnlyList<Diagnostic>> Analyze(string source)
    {
        var run = Run(source);
        var generated = run.RunResult.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static s => CSharpSyntaxTree.ParseText(s.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: s.HintName));

        var compilation = run.Compilation.AddSyntaxTrees(generated);
        var diagnostics = await compilation
            .WithAnalyzers([new QueriedGetterAnalyzer()])
            .GetAnalyzerDiagnosticsAsync(TestContext.Current.CancellationToken);

        // An analyzer that throws reports AD0001, not RASK297: fail on it, with its message, rather than on an empty list.
        var thrown = diagnostics.Where(static d => string.Equals(d.Id, "AD0001", StringComparison.Ordinal)).ToList();
        Assert.True(thrown.Count == 0, string.Join(Environment.NewLine, thrown.Select(static d => d.GetMessage())));

        return [.. diagnostics.Where(static d => string.Equals(d.Id, "RASK297", StringComparison.Ordinal))];
    }
}
