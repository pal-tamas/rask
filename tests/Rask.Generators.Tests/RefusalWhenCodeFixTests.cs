using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Rask.Batteries.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     The RASK373 quick-fix: <c>if (cond) throw new X();</c> becomes <c>Conflict.When(cond, sentence);</c> (or
///     <c>UnprocessableContent.When(cond, () =&gt; field, sentence);</c>), and <c>X</c> goes once nothing uses it.
/// </summary>
public class RefusalWhenCodeFixTests
{
    private const string Refusals = """
        using Rask;
        using Rask.Wire;
        namespace Land;

        public static class Texts
        {
            public const string Closed = "The period is closed.";
            public const string EndsBeforeStart = "The last day is before the first.";
        }

        /// <summary>The period is closed.</summary>
        public sealed class PeriodClosed : Conflict
        {
            public override string Sentence => Texts.Closed;
        }

        /// <summary>The last day is before the first.</summary>
        public sealed class EndsBeforeStart() : UnprocessableContent([new FieldFailure(Texts.EndsBeforeStart, [nameof(Parcel.LastDay)])])
        {
            public override string Sentence => Texts.EndsBeforeStart;
        }

        public sealed class Locked : Conflict
        {
            public override string Sentence => "Locked.";
        }
        """;

    private const string Parcel = """
        using Rask;
        namespace Land;

        public sealed class Parcel
        {
            public bool Closed { get; private set; }
            public int LastDay { get; private set; }

            public void Close()
            {
                if (Closed) throw new PeriodClosed();
                Closed = true;
            }

            public void SetDays(int firstDay, int lastDay)
            {
                if (lastDay < firstDay)
                {
                    throw new EndsBeforeStart();
                }

                LastDay = lastDay;
            }

            public void Lock(bool locked)
            {
                if (locked) throw new Locked();
            }
        }
        """;

    private static readonly ImmutableArray<MetadataReference> References =
        GeneratorDriverFixture.BuildReferences().Add(GeneratorDriverFixture.AssemblyReference("Rask.Wire"));

    [Fact]
    public async Task The_fix_refuses_the_row_in_one_line_with_the_classes_sentence_and_deletes_the_class_left_unused()
    {
        var solution = SolutionOf(("Parcel.cs", Parcel), ("Refusals.cs", Refusals));

        var fixed_ = await FixFirstAsync(solution, "Parcel.cs", "PeriodClosed");

        Assert.Contains("        Conflict.When(Closed, Texts.Closed);\n        Closed = true;", fixed_["Parcel.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("PeriodClosed", fixed_["Refusals.cs"], StringComparison.Ordinal);
        Assert.Contains("public sealed class EndsBeforeStart()", fixed_["Refusals.cs"], StringComparison.Ordinal);
        Assert.Contains("public sealed class Locked", fixed_["Refusals.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_fix_refuses_under_the_field_through_the_steps_parameter()
    {
        var solution = SolutionOf(("Parcel.cs", Parcel), ("Refusals.cs", Refusals));

        var fixed_ = await FixFirstAsync(solution, "Parcel.cs", "EndsBeforeStart");

        Assert.Contains(
            "        UnprocessableContent.When(lastDay < firstDay, () => lastDay, Texts.EndsBeforeStart);\n\n        LastDay = lastDay;",
            fixed_["Parcel.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("class EndsBeforeStart", fixed_["Refusals.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_literal_sentence_is_written_as_it_is()
    {
        var solution = SolutionOf(("Parcel.cs", Parcel), ("Refusals.cs", Refusals));

        var fixed_ = await FixFirstAsync(solution, "Parcel.cs", "Locked");

        Assert.Contains("Conflict.When(locked, \"Locked.\");", fixed_["Parcel.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("class Locked", fixed_["Refusals.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sentence_of_another_namespace_is_read_through_its_type()
    {
        const string words = """
            namespace Land.Words;
            public static class Said
            {
                public static string Closed => "Closed.";
            }
            """;
        const string refusal = """
            using Rask;
            namespace Land.Refusals;
            public sealed class Shut : Conflict
            {
                public override string Sentence => Land.Words.Said.Closed;
            }
            """;
        const string step = """
            using Rask;
            using Land.Refusals;
            namespace Land;
            public static class Gate
            {
                public static void Pass(bool shut)
                {
                    if (shut) throw new Shut();
                }
            }
            """;
        var solution = SolutionOf(("Words.cs", words), ("Shut.cs", refusal), ("Gate.cs", step));

        var fixed_ = await FixFirstAsync(solution, "Gate.cs", "Shut");

        Assert.Contains("Conflict.When(shut, ", fixed_["Gate.cs"], StringComparison.Ordinal);
        Assert.Contains("Said.Closed);", fixed_["Gate.cs"], StringComparison.Ordinal);
        Assert.False(fixed_.ContainsKey("Shut.cs"));
        Assert.DoesNotContain("using Land.Refusals;", fixed_["Gate.cs"], StringComparison.Ordinal);
        Assert.Empty(await ErrorsAsync(fixed_));
    }

    [Fact]
    public async Task The_class_is_kept_while_another_use_still_creates_it()
    {
        const string picking = """
            using Rask;
            namespace Land;
            public static class Picking
            {
                public static int Pick(int? amount) => amount ?? throw new PeriodClosed();
            }
            """;
        var solution = SolutionOf(("Parcel.cs", Parcel), ("Refusals.cs", Refusals), ("Picking.cs", picking));

        var fixed_ = await FixFirstAsync(solution, "Parcel.cs", "PeriodClosed");

        Assert.Contains("Conflict.When(Closed, Texts.Closed);", fixed_["Parcel.cs"], StringComparison.Ordinal);
        Assert.Contains("public sealed class PeriodClosed : Conflict", fixed_["Refusals.cs"], StringComparison.Ordinal);
        Assert.Contains("throw new PeriodClosed()", fixed_["Picking.cs"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_fix_is_offered_for_a_class_another_project_asks_by_its_type()
    {
        const string test = """
            using System;
            namespace Land.Tests;
            public static class ParcelTests
            {
                public static bool Refuses(Action close)
                {
                    try { close(); return false; }
                    catch (Land.PeriodClosed) { return true; }
                }
            }
            """;
        var solution = SolutionOf(("Parcel.cs", Parcel), ("Refusals.cs", Refusals));
        solution = WithTestProject(solution, ("ParcelTests.cs", test));

        var offered = await OfferedAsync(solution, "Parcel.cs", "PeriodClosed");

        Assert.Empty(offered);
    }

    [Fact]
    public async Task Fix_all_over_the_solution_rewrites_every_document_and_deletes_the_classes_left_unused()
    {
        const string shipping = """
            using Rask;
            namespace Land;
            public static class Shipping
            {
                public static void Ship(bool closed, int lastDay)
                {
                    if (closed) throw new PeriodClosed();
                    if (lastDay < 0) throw new EndsBeforeStart();
                    if (!closed) throw new Locked();
                }
            }
            """;
        var solution = SolutionOf(("Parcel.cs", Parcel), ("Shipping.cs", shipping), ("Refusals.cs", Refusals));

        var fixed_ = await FixAllAsync(solution);

        Assert.Contains("Conflict.When(Closed, Texts.Closed);", fixed_["Parcel.cs"], StringComparison.Ordinal);
        Assert.Contains("UnprocessableContent.When(lastDay < firstDay, () => lastDay, Texts.EndsBeforeStart);", fixed_["Parcel.cs"], StringComparison.Ordinal);
        Assert.Contains("Conflict.When(locked, \"Locked.\");", fixed_["Parcel.cs"], StringComparison.Ordinal);
        Assert.Contains("Conflict.When(closed, Texts.Closed);", fixed_["Shipping.cs"], StringComparison.Ordinal);
        Assert.Contains("UnprocessableContent.When(lastDay < 0, () => lastDay, Texts.EndsBeforeStart);", fixed_["Shipping.cs"], StringComparison.Ordinal);
        Assert.Contains("Conflict.When(!closed, \"Locked.\");", fixed_["Shipping.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("throw", fixed_["Parcel.cs"] + fixed_["Shipping.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain(" : Conflict", fixed_["Refusals.cs"], StringComparison.Ordinal);
        Assert.DoesNotContain("UnprocessableContent", fixed_["Refusals.cs"], StringComparison.Ordinal);
        Assert.Contains("public static class Texts", fixed_["Refusals.cs"], StringComparison.Ordinal);
        Assert.Empty(await ErrorsAsync(fixed_));
    }

    [Fact]
    public async Task Fix_all_deletes_a_file_that_held_only_the_classes()
    {
        const string texts = """
            namespace Land;
            public static class Texts
            {
                public const string Closed = "The period is closed.";
                public const string EndsBeforeStart = "The last day is before the first.";
            }
            """;
        const string refusals = """
            using Rask;
            using Rask.Wire;
            namespace Land;

            public sealed class PeriodClosed : Conflict
            {
                public override string Sentence => Texts.Closed;
            }

            public sealed class EndsBeforeStart() : UnprocessableContent([new FieldFailure(Texts.EndsBeforeStart, [nameof(Parcel.LastDay)])])
            {
                public override string Sentence => Texts.EndsBeforeStart;
            }

            public sealed class Locked : Conflict
            {
                public override string Sentence => "Locked.";
            }
            """;
        var solution = SolutionOf(("Parcel.cs", Parcel), ("Texts.cs", texts), ("Refusals.cs", refusals));

        var fixed_ = await FixAllAsync(solution);

        Assert.False(fixed_.ContainsKey("Refusals.cs"));
        Assert.Empty(await ErrorsAsync(fixed_));
    }

    private static Solution SolutionOf(params (string Name, string Source)[] documents)
    {
        var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(), VersionStamp.Create(), "Land", "Land", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: References));
        var solution = project.Solution;
        foreach (var (name, source) in documents)
        {
            solution = solution.AddDocument(DocumentId.CreateNewId(project.Id), name, SourceText.From(source), filePath: "/land/" + name);
        }

        return solution;
    }

    // A second project that references the first, as an app's tests do.
    private static Solution WithTestProject(Solution solution, (string Name, string Source) document)
    {
        var app = solution.Projects.Single();
        var id = ProjectId.CreateNewId();
        solution = solution.AddProject(ProjectInfo.Create(
            id, VersionStamp.Create(), "Land.Tests", "Land.Tests", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: References,
            projectReferences: [new ProjectReference(app.Id)]));
        return solution.AddDocument(DocumentId.CreateNewId(id), document.Name, SourceText.From(document.Source), filePath: "/land.tests/" + document.Name);
    }

    private static async Task<ImmutableArray<Diagnostic>> DiagnosticsAsync(Project project)
    {
        var compilation = (await project.GetCompilationAsync())!;
        return await compilation.WithAnalyzers([new RefusalWhenAnalyzer()]).GetAnalyzerDiagnosticsAsync();
    }

    // The fixes offered for the diagnostic over a throw of `refusal` in `file`.
    private static async Task<List<CodeAction>> OfferedAsync(Solution solution, string file, string refusal)
    {
        var project = solution.Projects.First(static p => p.Name == "Land");
        var document = project.Documents.Single(d => d.Name == file);
        var diagnostic = (await DiagnosticsAsync(project)).First(d =>
            string.Equals(d.Location.SourceTree!.FilePath, document.FilePath, StringComparison.Ordinal) && d.GetMessage().Contains("new " + refusal + "()", StringComparison.Ordinal));
        var actions = new List<CodeAction>();
        await new RefusalWhenCodeFixProvider().RegisterCodeFixesAsync(
            new CodeFixContext(document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None));
        return actions;
    }

    private static async Task<Dictionary<string, string>> FixFirstAsync(Solution solution, string file, string refusal)
    {
        var action = Assert.Single(await OfferedAsync(solution, file, refusal));
        return await AppliedAsync(action);
    }

    private static async Task<Dictionary<string, string>> FixAllAsync(Solution solution)
    {
        var project = solution.Projects.Single();
        var diagnostics = await DiagnosticsAsync(project);
        var provider = new RefusalWhenCodeFixProvider();
        var context = new FixAllContext(
            project.Documents.First(), provider, FixAllScope.Solution, "RASK373", ["RASK373"], new Everywhere(diagnostics), CancellationToken.None);

        var action = await provider.GetFixAllProvider().GetFixAsync(context);
        return await AppliedAsync(action!);
    }

    private static async Task<Dictionary<string, string>> AppliedAsync(CodeAction action)
    {
        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var changed = operations.OfType<ApplyChangesOperation>().Single().ChangedSolution;
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var document in changed.Projects.SelectMany(static p => p.Documents))
        {
            texts[document.Name] = (await document.GetTextAsync()).ToString().ReplaceLineEndings("\n");
        }

        return texts;
    }

    // What the rewritten sources fail to compile with: a fix that leaves an error behind is no fix.
    private static async Task<IEnumerable<Diagnostic>> ErrorsAsync(Dictionary<string, string> sources)
    {
        var compilation = (await SolutionOf([.. sources.Select(static s => (s.Key, s.Value))]).Projects.Single().GetCompilationAsync())!;
        return compilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error);
    }

    private sealed class Everywhere(ImmutableArray<Diagnostic> all) : FixAllContext.DiagnosticProvider
    {
        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
            Task.FromResult(all.Where(d => string.Equals(d.Location.SourceTree?.FilePath, document.FilePath, StringComparison.Ordinal)));

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult(Enumerable.Empty<Diagnostic>());

        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(all);
    }
}
