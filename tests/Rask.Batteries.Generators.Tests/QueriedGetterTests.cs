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

        // DEBUG (temporary): how Roslyn binds the read the analyzer looks at.
        var run = Run(source);
        var compilation = run.Compilation.AddSyntaxTrees(run.RunResult.Results
            .SelectMany(static r => r.GeneratedSources)
            .Select(static s => CSharpSyntaxTree.ParseText(s.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: s.HintName)));
        var tree = compilation.SyntaxTrees.First();
        var model = compilation.GetSemanticModel(tree);
        var access = tree.GetRoot(TestContext.Current.CancellationToken).DescendantNodes()
            .OfType<Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax>()
            .Last(static a => a.Name.Identifier.ValueText == "Display");
        var info = model.GetSymbolInfo(access, TestContext.Current.CancellationToken);
        var type = model.GetTypeInfo(access.Expression, TestContext.Current.CancellationToken).Type;
        var errors = string.Join(" | ", compilation.GetDiagnostics(TestContext.Current.CancellationToken).Where(static d => d.Severity == DiagnosticSeverity.Error).Select(static d => d.Id + " " + d.GetMessage()));
        var face = (INamedTypeSymbol)type!;
        var entity = face.ContainingNamespace.GetTypeMembers("Fueling").Single();
        var display = entity.GetMembers("Display").OfType<IPropertySymbol>().Single();
        var problem = QueriedGetterBody.Unqueryable(display, entity, compilation, TestContext.Current.CancellationToken);
        var members = string.Join(",", face.ContainingNamespace.GetTypeMembers().Select(static t => t.Name));
        var onReadFace = typeof(QueriedGetterAnalyzer).GetMethod("OnReadFace", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, [access, model, TestContext.Current.CancellationToken]);
        var entityOf = typeof(QueriedGetterAnalyzer).GetMethod("EntityOf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .Invoke(null, [face]);
        var all = await compilation.WithAnalyzers([new QueriedGetterAnalyzer()])
            .GetAllDiagnosticsAsync(TestContext.Current.CancellationToken);
        var shown = string.Join(" | ", all.Where(static d => d.Severity >= DiagnosticSeverity.Warning).Select(static d => d.Id + "@" + d.Location.GetLineSpan().StartLinePosition + " " + d.GetMessage()));
        Assert.True(false,
            $"onReadFace={onReadFace}; entityOf={entityOf}; symbol={info.Symbol}; type={type}; members={members}; problem={problem}; all={shown}; errors={errors}");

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
