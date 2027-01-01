using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Host.Mef;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators;

namespace Rask.Generators.Editor.Tests;

/// <summary>
///     What the editor's own completion offers a person typing a component's name, asked of Roslyn's completion
///     service on a workspace that has the generator: against what an editor has while the generator is still
///     working on the new text, and against what it has once the generator has run.
/// </summary>
/// <remarks>
///     <para>
///         The first is the sources the last run made, beside the file as it is now (the compilation Visual Studio
///         and VS Code complete against while a run is under way); the second is the generator's own output for the
///         text as typed. This is Roslyn's service, which those two ask.
///     </para>
///     <para>
///         Rider completes with its own engine and runs source generators on its own schedule, so what it offers in
///         the moment before a run, and how long that moment is, is not shown here. The short recipe to try it by
///         hand is in <c>contributing/entries-in-the-editor.md</c>.
///     </para>
/// </remarks>
public class EntryCompletionTests
{
    private const string Library = """
        using Rask.Core;
        namespace Demo;
        public partial class Card : Component
        {
            public string? Note { get; set; }
        }
        """;

    private const string Idle = """
        using Rask.Core;
        namespace Demo;
        public partial class Page : Component
        {
            protected override Component? Render() => null;
        }
        """;

    [Fact]
    public async Task The_name_is_offered_as_the_type_before_and_after_the_generator_has_run()
    {
        var typed = Idle.Replace("null;", "Car$$;", StringComparison.Ordinal);

        var before = await ItemsAsync(typed, Idle, generated: false);
        var after = await ItemsAsync(typed, Idle, generated: true);

        Assert.Contains("Card", before);
        Assert.Contains("Card", after);
    }

    [Fact]
    public async Task After_the_dot_the_steps_come_once_the_generator_has_run_and_not_before()
    {
        var typed = Idle.Replace("null;", "Card.$$;", StringComparison.Ordinal);

        var before = await ItemsAsync(typed, Idle, generated: false);
        var after = await ItemsAsync(typed, Idle, generated: true);

        Assert.DoesNotContain("Note", before);
        Assert.Contains("Note", after);
    }

    [Fact]
    public async Task A_name_the_component_already_wrote_offers_its_steps_at_once()
    {
        var earlier = Idle.Replace("protected override", "private object Earlier => Card;\n    protected override", StringComparison.Ordinal);
        var typed = earlier.Replace("null;", "Card.$$;", StringComparison.Ordinal);

        var before = await ItemsAsync(typed, earlier, generated: false);

        Assert.Contains("Note", before);
    }

    // What an editor completes against, as the names the completion list shows at the caret ($$ in the text).
    private static async Task<List<string>> ItemsAsync(string typedWithCaret, string earlier, bool generated)
    {
        var caret = typedWithCaret.IndexOf("$$", StringComparison.Ordinal);
        var typed = typedWithCaret.Remove(caret, 2);
        using var workspace = new AdhocWorkspace(MefHostServices.Create(MefHostServices.DefaultAssemblies));
        var references = References();
        var generator = new ComponentFactoryGenerator().AsSourceGenerator();
        var project = workspace.AddProject(ProjectInfo.Create(ProjectId.CreateNewId(), VersionStamp.Create(), "App", "App", LanguageNames.CSharp,
            compilationOptions: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable),
            parseOptions: new CSharpParseOptions(LanguageVersion.Latest),
            metadataReferences: references,
            analyzerReferences: generated ? [new GeneratorReference(generator)] : []));
        project = project.AddAnalyzerConfigDocument(".globalconfig", SourceText.From("is_global = true\nbuild_property.RaskEntries = Used\n"), filePath: "/.globalconfig").Project;
        project = project.AddDocument("Library.cs", SourceText.From(Library)).Project;
        project = project.AddDocument("Page.cs", SourceText.From(typed)).Project;

        if (!generated)
        {
            foreach (var file in LastRun(earlier, references, generator))
            {
                project = project.AddDocument(Path.GetFileName(file.FilePath), file.GetText()).Project;
            }
        }

        var document = project.Documents.Single(static d => d.Name == "Page.cs");
        var list = await CompletionService.GetService(document)!.GetCompletionsAsync(document, caret, cancellationToken: TestContext.Current.CancellationToken);

        return list.ItemsList.Select(static i => i.DisplayText).ToList();
    }

    // The files the generator made the last time it ran, on the text the person had before they typed.
    private static ImmutableArray<SyntaxTree> LastRun(string earlierPage, IEnumerable<MetadataReference> references, ISourceGenerator generator)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var compilation = CSharpCompilation.Create(
            "App",
            [CSharpSyntaxTree.ParseText(Library, parse, "Library.cs"), CSharpSyntaxTree.ParseText(earlierPage, parse, "Page.cs")],
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var result = CSharpGeneratorDriver.Create([generator], null, parse, new UsedOptions()).RunGenerators(compilation).GetRunResult();

        return result.GeneratedTrees;
    }

    private static List<MetadataReference> References()
    {
        var platform = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(static path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
        platform.Add(MetadataReference.CreateFromFile(typeof(Rask.Core.Component).Assembly.Location));

        return platform;
    }

    // A generator handed to the workspace as an analyzer reference, the way a project that has the package has it.
    private sealed class GeneratorReference(ISourceGenerator generator) : AnalyzerReference
    {
        public override string? FullPath => null;

        public override object Id => this;

        public override string Display => "Rask.Generators";

        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzers(string language) => [];

        public override ImmutableArray<DiagnosticAnalyzer> GetAnalyzersForAllLanguages() => [];

        public override ImmutableArray<ISourceGenerator> GetGenerators(string language) => [generator];

        public override ImmutableArray<ISourceGenerator> GetGeneratorsForAllLanguages() => [generator];
    }

    // RaskEntries=Used, as the project file's property reaches the generator.
    private sealed class UsedOptions : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Used();

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;

        private sealed class Used : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                value = key == "build_property.RaskEntries" ? "Used" : string.Empty;
                return key == "build_property.RaskEntries";
            }
        }
    }
}
