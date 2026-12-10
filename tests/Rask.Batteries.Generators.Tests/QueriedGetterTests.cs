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
        public enum FuelingState { Normal, Voided }
        public sealed class Fueling : Aggregate<Guid>
        {
            private readonly List<FuelingPart> _parts = [];
            private Fueling() { }
            public int? MergedParentId { get; private set; }
            public FuelingState State { get; private set; }
            public string Plate { get; private set; } = "";
            public IReadOnlyCollection<FuelingPart> Parts => _parts;
            public bool Counts => MergedParentId == null && State == FuelingState.Normal;
            public decimal Litres => Parts.Sum(part => part.Litres);
            public bool Big => Counts && Litres > 100m;
            public string Display => Format(Plate);
            private static string Format(string plate) => plate.ToUpperInvariant();
        }
        public sealed class FuelingPart : Entity<Guid>
        {
            private FuelingPart() { }
            public decimal Litres { get; private set; }
        }
        """;

    private static GeneratorRun Run(string source) =>
        GeneratorHarness.Run(source, [new ReadModelGenerator()], "Rask.Data", "Rask.Cqrs", "Microsoft.EntityFrameworkCore");

    [Fact]
    public void The_read_face_carries_a_getter_a_query_can_hold_and_rask_is_handed_both_bodies()
    {
        var run = Run(Fleet);

        var face = run.GeneratedSource("Fleet_FuelingRead");

        Assert.Empty(run.GeneratedCompileErrors());
        Assert.Contains(
            "public bool Counts => ((this.MergedParentId == null) && (this.State == global::Fleet.FuelingState.Normal));",
            face, StringComparison.Ordinal);
        Assert.Contains("public decimal Litres => global::System.Linq.Enumerable.Sum(this.Parts, part => part.Litres);", face, StringComparison.Ordinal);
        Assert.Contains(
            "DeclareGetter<global::Fleet.Fueling, bool>(\"Counts\", __row => ((__row.MergedParentId == null) && (__row.State == global::Fleet.FuelingState.Normal)));",
            face, StringComparison.Ordinal);
        Assert.Contains("DeclareGetter<global::Fleet.FuelingRead, bool>(\"Big\", __row => (__row.Counts && (__row.Litres > 100m)));", face, StringComparison.Ordinal);
    }

    [Fact]
    public void A_getter_no_query_can_hold_is_left_off_the_face_and_handed_to_nobody()
    {
        var run = Run(Fleet);

        var face = run.GeneratedSource("Fleet_FuelingRead");

        Assert.DoesNotContain("Display", face, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_query_of_the_entity_reading_a_getter_that_calls_the_apps_method_is_RASK297_naming_both()
    {
        var source = Fleet + """
            public static class Reads
            {
                public static IQueryable<Fueling> Shown(IQueryable<Fueling> q) => q.Where(f => f.Display == "X");
            }
            """;

        var diagnostics = await Analyze(source);

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal("Display", diagnostic.Flagged());
        Assert.StartsWith("'Display' cannot be read in a query: 'Format(Plate)' calls Fueling.Format()", diagnostic.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Reading_that_getter_on_the_read_face_is_RASK297_too()
    {
        var source = Fleet + """
            public static class Rows
            {
                public static object Shown(IQueryable<FuelingRead> q) => q.Where(f => f.Display == "X");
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
                public static IQueryable<Fueling> Counted(IQueryable<Fueling> q) => q.Where(f => f.Counts && f.Big).OrderBy(f => f.Litres);
                public static IQueryable<FuelingRead> Rows(IQueryable<FuelingRead> q) => q.Where(f => f.Counts && f.Big);
                public static System.Linq.Expressions.Expression<Func<Fueling, string>> Column() => f => f.Display;
                public static string Shown(Fueling fueling) => fueling.Display;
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
    [InlineData("public decimal A => Parts.Sum((FuelingPart part) => part.Litres);", "names the entity FuelingPart")]
    [InlineData("public int A => GetHashCode();", "a method of the row")]
    [InlineData("public object A => new Helper();", "a type of the app")]
    [InlineData("public System.Func<string> A => Plate.ToString;", "names a method without calling it")]
    [InlineData("public bool A => int.TryParse(Plate, out var n);", "a ref or out argument")]
    [InlineData("public bool A => Display == \"x\";", "a method of the app")]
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
                private static string Format(
                """,
            StringComparison.Ordinal) + "\npublic sealed class Helper { }\n";
        var compilation = Run(source).Compilation;
        var entity = compilation.GetTypeByMetadataName("Fleet.Fueling")!;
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
                public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Fueling> builder) =>
                    builder.HasIndex(f => f.Plate).Where(f => f.Display == "X");
                public static IQueryable<Fueling> Kept_(IQueryable<Fueling> q) => q.Where(f => f.Kept).Where(f => f.Blocked);
                private static string Format(
            """,
            StringComparison.Ordinal);

        var diagnostics = await Analyze(source);

        Assert.Equal(["Display", "Kept", "Blocked"], diagnostics.OrderBy(static d => d.Location.SourceSpan.Start).Select(static d => d.Flagged()));
        Assert.Contains(diagnostics, static d => d.GetMessage().Contains("[NotMapped]", StringComparison.Ordinal));
        Assert.Contains(diagnostics, static d => d.GetMessage().Contains("block body", StringComparison.Ordinal));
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
