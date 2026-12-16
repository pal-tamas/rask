using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Rask.Generators.Tests;

// Drives a CodeFixProvider end-to-end: build a Document over the same references the generator tests
// use, obtain the target diagnostic (from an analyzer or from a source generator so its Location sits
// in the Document's tree), register the fix, apply the first CodeAction, and return the rewritten text.
internal static class CodeFixHarness
{
    // Applies the fix for an analyzer-produced diagnostic (e.g. RASK023). `extraAssemblies` names libraries
    // the source compiles against beyond the component references — Rask.Data for the model-state fixes.
    // A provider that offers SEVERAL fixes for one diagnostic needs the one under test named, or the
    // test silently pins whichever happens to be registered first. Deliberately NOT an overload of the
    // method below: `(…, source, "Rask.Data")` would then bind the assembly name as the fix name, which
    // is a compiling, green, completely wrong test.
    public static async Task<string> ApplyNamedAnalyzerFixAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        string equivalenceKey, params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync())!;
        compilation = (CSharpCompilation)GeneratorDriverFixture.WithBuilderSurface(compilation);
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync();
        return await ApplyAsync(provider, document, FirstOf(diagnostics, diagnosticId), equivalenceKey);
    }

    public static async Task<string> ApplyAnalyzerFixAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync())!;
        // Entries for a REFERENCED library's component exist only once the generator has injected them —
        // they are no longer inherited — so a chain over one would not bind and the analyzer would see
        // nothing to fix. The document itself is untouched, so the fix still lands on the user's tree.
        compilation = (CSharpCompilation)GeneratorDriverFixture.WithBuilderSurface(compilation);
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync();
        return await ApplyAsync(provider, document, FirstOf(diagnostics, diagnosticId));
    }

    // Applies the provider's Fix All over the document for every `diagnosticId` the analyzer reports — what the IDE's
    // "Fix all occurrences in document" runs, through the provider's own FixAllProvider.
    public static Task<string> ApplyAnalyzerFixAllAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        params string[] extraAssemblies) =>
        ApplyAnalyzersFixAllAsync([analyzer], provider, diagnosticId, source, extraAssemblies);

    // The same over several analyzers that report one id — RASK351's retired markers and its private factory — so one
    // Fix all is proved to move every shape the id names.
    public static async Task<string> ApplyAnalyzersFixAllAsync(
        DiagnosticAnalyzer[] analyzers, CodeFixProvider provider, string diagnosticId, string source,
        params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync())!;
        compilation = (CSharpCompilation)GeneratorDriverFixture.WithBuilderSurface(compilation);
        var diagnostics = (await compilation.WithAnalyzers([.. analyzers]).GetAnalyzerDiagnosticsAsync())
            .Where(d => d.Id == diagnosticId).ToImmutableArray();
        var first = (await CollectActionsAsync(provider, document, FirstOf(diagnostics, diagnosticId)))[0];
        var context = new FixAllContext(
            document, provider, FixAllScope.Document, first.EquivalenceKey, [diagnosticId],
            new FixedDiagnostics(diagnostics), CancellationToken.None);

        var action = await provider.GetFixAllProvider()!.GetFixAsync(context);
        var applied = (await action!.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        return (await applied.ChangedSolution.GetDocument(document.Id)!.GetTextAsync()).ToString();
    }

    // Fix all at SOLUTION scope over several documents — what the IDE's "Fix all occurrences in solution" runs — through the
    // provider's own FixAllProvider; returns every document's text, in the order given.
    public static async Task<string[]> ApplyAnalyzerFixAllInSolutionAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string[] sources,
        params string[] extraAssemblies)
    {
        var first = CreateDocument(sources[0], extraAssemblies);
        var project = first.Project;
        var ids = new List<DocumentId> { first.Id };
        for (var i = 1; i < sources.Length; i++)
        {
            var added = project.AddDocument("Test" + i + ".cs", SourceText.From(sources[i]));
            project = added.Project;
            ids.Add(added.Id);
        }

        var compilation = (CSharpCompilation)(await project.GetCompilationAsync())!;
        var diagnostics = (await compilation.WithAnalyzers([analyzer]).GetAnalyzerDiagnosticsAsync())
            .Where(d => d.Id == diagnosticId).ToImmutableArray();
        var document = project.GetDocument(ids[0])!;
        var tree = await document.GetSyntaxTreeAsync();
        var action = (await CollectActionsAsync(provider, document, diagnostics.First(d => d.Location.SourceTree == tree)))[0];
        var context = new FixAllContext(
            project, provider, FixAllScope.Solution, action.EquivalenceKey, [diagnosticId],
            new PerDocumentDiagnostics(diagnostics), CancellationToken.None);

        var fix = await provider.GetFixAllProvider()!.GetFixAsync(context);
        var applied = (await fix!.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        var texts = new string[ids.Count];
        for (var i = 0; i < ids.Count; i++)
        {
            texts[i] = (await applied.ChangedSolution.GetDocument(ids[i])!.GetTextAsync()).ToString();
        }

        return texts;
    }

    // Each document's own diagnostics, as an IDE hands them to a Fix all over a solution.
    private sealed class PerDocumentDiagnostics(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
    {
        public override async Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken)
        {
            var tree = await document.GetSyntaxTreeAsync(cancellationToken);
            return diagnostics.Where(d => d.Location.SourceTree == tree).ToList();
        }

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult(Enumerable.Empty<Diagnostic>());

        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);
    }

    // Applies the fix for a diagnostic the COMPILER reports — CS0117 on a name that was renamed, say.
    public static async Task<string> ApplyCompilerFixAsync(
        CodeFixProvider provider, string diagnosticId, string source, params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (await document.Project.GetCompilationAsync())!;
        return await ApplyAsync(provider, document, FirstOf(compilation.GetDiagnostics(), diagnosticId));
    }

    // Applies the fix for the first of several COMPILER errors — for an old spelling whose error number depends on how its
    // name binds where it is written (a method group inside a component, a type outside one).
    public static async Task<string> ApplyCompilerFixForAnyAsync(
        CodeFixProvider provider, IReadOnlyCollection<string> diagnosticIds, string source)
    {
        var document = CreateDocument(source);
        var compilation = (await document.Project.GetCompilationAsync())!;
        var diagnostics = compilation.GetDiagnostics();
        var match = diagnostics.FirstOrDefault(d => diagnosticIds.Contains(d.Id));
        Assert.True(match is not null,
            $"Expected one of [{string.Join(", ", diagnosticIds)}]; got [{string.Join(", ", diagnostics.Select(d => d.Id))}]");
        return await ApplyAsync(provider, document, match!);
    }

    // Whether the provider offers a fix for the first of several compiler errors — to pin where it deliberately does not.
    public static async Task<bool> IsCompilerFixOfferedForAnyAsync(
        CodeFixProvider provider, IReadOnlyCollection<string> diagnosticIds, string source)
    {
        var document = CreateDocument(source);
        var compilation = (await document.Project.GetCompilationAsync())!;
        var match = compilation.GetDiagnostics().FirstOrDefault(d => diagnosticIds.Contains(d.Id));
        return match is not null && (await CollectActionsAsync(provider, document, match)).Count > 0;
    }

    // Whether the provider offers a fix for the first COMPILER error of that id — to pin where it deliberately does not.
    public static async Task<bool> IsCompilerFixOfferedAsync(
        CodeFixProvider provider, string diagnosticId, string source, params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (await document.Project.GetCompilationAsync())!;
        var match = compilation.GetDiagnostics().FirstOrDefault(d => d.Id == diagnosticId);
        return match is not null && (await CollectActionsAsync(provider, document, match)).Count > 0;
    }

    // Fix All over the document for every `diagnosticId` the compiler reports, through the provider's FixAllProvider.
    public static async Task<string> ApplyCompilerFixAllAsync(
        CodeFixProvider provider, string diagnosticId, string source, params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (await document.Project.GetCompilationAsync())!;
        var diagnostics = compilation.GetDiagnostics().Where(d => d.Id == diagnosticId).ToImmutableArray();
        var first = (await CollectActionsAsync(provider, document, FirstOf(diagnostics, diagnosticId)))[0];
        var context = new FixAllContext(
            document, provider, FixAllScope.Document, first.EquivalenceKey, [diagnosticId],
            new FixedDiagnostics(diagnostics), CancellationToken.None);

        var action = await provider.GetFixAllProvider()!.GetFixAsync(context);
        var applied = (await action!.GetOperationsAsync(CancellationToken.None)).OfType<ApplyChangesOperation>().Single();
        return (await applied.ChangedSolution.GetDocument(document.Id)!.GetTextAsync()).ToString();
    }

    private sealed class FixedDiagnostics(ImmutableArray<Diagnostic> diagnostics) : FixAllContext.DiagnosticProvider
    {
        public override Task<IEnumerable<Diagnostic>> GetDocumentDiagnosticsAsync(Document document, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);

        public override Task<IEnumerable<Diagnostic>> GetProjectDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult(Enumerable.Empty<Diagnostic>());

        public override Task<IEnumerable<Diagnostic>> GetAllDiagnosticsAsync(Project project, CancellationToken cancellationToken) =>
            Task.FromResult<IEnumerable<Diagnostic>>(diagnostics);
    }

    // True when the provider offers a fix for an analyzer diagnostic. The counterpart of the generator
    // version below, and the more used of the two now: RASK014's fix is deliberately withheld for
    // anything but an argument-free construction, which is a claim only this can test.
    public static async Task<bool> IsAnalyzerFixOfferedAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync())!;
        // Entries for a REFERENCED library's component exist only once the generator has injected them —
        // they are no longer inherited — so a chain over one would not bind and the analyzer would see
        // nothing to fix. The document itself is untouched, so the fix still lands on the user's tree.
        compilation = (CSharpCompilation)GeneratorDriverFixture.WithBuilderSurface(compilation);
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync();
        return (await CollectActionsAsync(provider, document, FirstOf(diagnostics, diagnosticId))).Count > 0;
    }

    // True when the provider offers a fix for the analyzer's diagnostic once its properties are replaced by
    // `properties` — for the guard a provider keeps against a diagnostic that does not carry what its fix needs.
    public static async Task<bool> IsAnalyzerFixOfferedWithAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        ImmutableDictionary<string, string?> properties, params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync())!;
        compilation = (CSharpCompilation)GeneratorDriverFixture.WithBuilderSurface(compilation);
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync();
        var found = FirstOf(diagnostics, diagnosticId);
        var carrying = Diagnostic.Create(found.Descriptor, found.Location, properties);
        return (await CollectActionsAsync(provider, document, carrying)).Count > 0;
    }

    // Applies the fix for a source-generator-produced diagnostic (e.g. RASK001).
    public static async Task<string> ApplyGeneratorFixAsync(
        IIncrementalGenerator generator, CodeFixProvider provider, string diagnosticId, string source,
        params string[] extraAssemblies)
    {
        var (document, diagnostic) = await GeneratorDiagnosticAsync(generator, diagnosticId, source, extraAssemblies);
        return await ApplyAsync(provider, document, diagnostic);
    }

    // True when the provider offers a fix for a generator diagnostic — lets a test assert that a fix is
    // deliberately withheld (e.g. the RASK001 fix is suppressed for a DI-constructor component).
    public static async Task<bool> IsGeneratorFixOfferedAsync(
        IIncrementalGenerator generator, CodeFixProvider provider, string diagnosticId, string source,
        params string[] extraAssemblies)
    {
        var (document, diagnostic) = await GeneratorDiagnosticAsync(generator, diagnosticId, source, extraAssemblies);
        return (await CollectActionsAsync(provider, document, diagnostic)).Count > 0;
    }

    private static async Task<(Document, Diagnostic)> GeneratorDiagnosticAsync(
        IIncrementalGenerator generator, string diagnosticId, string source, params string[] extraAssemblies)
    {
        var document = CreateDocument(source, extraAssemblies);
        var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync())!;
        var runResult = CSharpGeneratorDriver
            .Create(generator)
            .WithUpdatedParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
            .RunGenerators(compilation)
            .GetRunResult();
        var diagnostics = runResult.Diagnostics
            .Concat(runResult.Results.SelectMany(r => r.Diagnostics))
            .ToImmutableArray();
        return (document, FirstOf(diagnostics, diagnosticId));
    }

    private static Diagnostic FirstOf(ImmutableArray<Diagnostic> diagnostics, string id)
    {
        var match = diagnostics.FirstOrDefault(d => d.Id == id);
        Assert.True(match is not null, $"Expected a {id} diagnostic; got [{string.Join(", ", diagnostics.Select(d => d.Id))}]");
        return match!;
    }

    private static async Task<List<CodeAction>> CollectActionsAsync(
        CodeFixProvider provider, Document document, Diagnostic diagnostic)
    {
        var actions = new List<CodeAction>();
        var context = new CodeFixContext(
            document, diagnostic, (action, _) => actions.Add(action), CancellationToken.None);
        await provider.RegisterCodeFixesAsync(context);
        return actions;
    }

    private static async Task<string> ApplyAsync(
        CodeFixProvider provider, Document document, Diagnostic diagnostic, string? equivalenceKey = null)
    {
        var actions = await CollectActionsAsync(provider, document, diagnostic);
        Assert.NotEmpty(actions);

        var action = equivalenceKey is null
            ? actions[0]
            : actions.Single(a => a.EquivalenceKey == equivalenceKey);
        var operations = await action.GetOperationsAsync(CancellationToken.None);
        var applied = operations.OfType<ApplyChangesOperation>().Single();
        var changedDocument = applied.ChangedSolution.GetDocument(document.Id)!;
        var text = await changedDocument.GetTextAsync();
        return text.ToString();
    }

    // Applies the fix for an analyzer diagnostic in a project that does NOT reference the assemblies whose file
    // name starts with `droppedAssemblyPrefix` — for a rule that stands down where they are (RASK121 where the
    // ASP.NET components analyzers already say the same thing).
    public static async Task<string> ApplyAnalyzerFixWithoutAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        string droppedAssemblyPrefix)
    {
        var references = GeneratorDriverFixture.BuildReferences()
            .Where(r => !Path.GetFileName(r.Display ?? string.Empty)
                .StartsWith(droppedAssemblyPrefix, StringComparison.Ordinal));
        var document = CreateDocument(source, references);
        var compilation = (await document.Project.GetCompilationAsync())!;
        var diagnostics = await compilation
            .WithAnalyzers(ImmutableArray.Create(analyzer))
            .GetAnalyzerDiagnosticsAsync();
        return await ApplyAsync(provider, document, FirstOf(diagnostics, diagnosticId));
    }

    // Applies the fix for an analyzer diagnostic reported only under some build properties (`build_property.RaskRender` =
    // auto for RASK336).
    public static async Task<string> ApplyAnalyzerFixUnderAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        IReadOnlyDictionary<string, string> properties)
    {
        var document = CreateDocument(source);
        return await ApplyAsync(provider, document, FirstOf(await DiagnosticsUnderAsync(analyzer, document, properties), diagnosticId));
    }

    // True when the provider offers a fix for an analyzer diagnostic reported only under some build properties.
    public static async Task<bool> IsAnalyzerFixOfferedUnderAsync(
        DiagnosticAnalyzer analyzer, CodeFixProvider provider, string diagnosticId, string source,
        IReadOnlyDictionary<string, string> properties)
    {
        var document = CreateDocument(source);
        var diagnostic = FirstOf(await DiagnosticsUnderAsync(analyzer, document, properties), diagnosticId);
        return (await CollectActionsAsync(provider, document, diagnostic)).Count > 0;
    }

    private static async Task<ImmutableArray<Diagnostic>> DiagnosticsUnderAsync(
        DiagnosticAnalyzer analyzer, Document document, IReadOnlyDictionary<string, string> properties)
    {
        var compilation = (CSharpCompilation)(await document.Project.GetCompilationAsync())!;
        compilation = (CSharpCompilation)GeneratorDriverFixture.WithBuilderSurface(compilation);
        var options = new AnalyzerOptions([], new Rask.Generators.TestSupport.GeneratorHarness.FixedAnalyzerConfigOptionsProvider(properties));
        return await compilation.WithAnalyzers(ImmutableArray.Create(analyzer), options).GetAnalyzerDiagnosticsAsync();
    }

    // What an analyzer reports on a source — run over a fix's output, it proves the fix did not write a shape another rule
    // reports.
    public static async Task<ImmutableArray<Diagnostic>> AnalyzerDiagnosticsAsync(
        DiagnosticAnalyzer analyzer, string source, params string[] extraAssemblies)
    {
        var compilation = (await CreateDocument(source, extraAssemblies).Project.GetCompilationAsync())!;
        return await compilation.WithAnalyzers(ImmutableArray.Create(analyzer)).GetAnalyzerDiagnosticsAsync();
    }

    private static Document CreateDocument(string source, params string[] extraAssemblies) =>
        CreateDocument(
            source,
            GeneratorDriverFixture.BuildReferences()
                .AddRange(extraAssemblies.Select(GeneratorDriverFixture.AssemblyReference)));

    private static Document CreateDocument(string source, IEnumerable<MetadataReference> references)
    {
        var workspace = new AdhocWorkspace();
        var project = workspace.AddProject(ProjectInfo.Create(
            ProjectId.CreateNewId(),
            VersionStamp.Create(),
            "Test",
            "Test",
            LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: references));
        return workspace.AddDocument(project.Id, "Test.cs", SourceText.From(source));
    }
}
