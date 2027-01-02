using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.Tests;

// Runs ComponentFactoryGenerator with the builder surface switched ON (it is opt-in behind the
// RaskBuilderSurface MSBuild property, so the driver has to say so) and hands back both halves of the
// result: the generated sources and the diagnostics. Shared by every builder-surface test — the setter
// emission, the entry emission and the diagnostics all read the same run.
internal static class BuilderGeneratorHarness
{
    internal static BuilderRun Run(string source) => Run(source, null);

    /// <summary>
    ///     The same run with the devtools build property set, which is what gates the props describers. Absent
    ///     means off, so every other test in this project runs with them off and pins that nothing is emitted.
    /// </summary>
    internal static BuilderRun Run(string source, bool devTools, string assemblyName = "TestAssembly") =>
        Run(source, null, devTools, assemblyName);

    /// <summary>
    ///     The same run with extra references — an emitted library compilation, for the cross-assembly
    ///     entry scan. The assembly name stays <c>TestAssembly</c>, which is what a library's
    ///     <c>InternalsVisibleTo</c> has to name for the friend path to be exercised.
    /// </summary>
    internal static BuilderRun Run(string source, IEnumerable<MetadataReference>? extraReferences,
        bool devTools = false, string assemblyName = "TestAssembly", string? entries = null)
    {
        var references = GeneratorDriverFixture.BuildReferences();
        if (extraReferences is not null)
        {
            references = references.AddRange(extraReferences);
        }

        var syntaxTree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        var compilation = CSharpCompilation.Create(
            assemblyName,
            new[] { syntaxTree },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        var driver = (CSharpGeneratorDriver)CSharpGeneratorDriver
            .Create(new ComponentFactoryGenerator())
            .WithUpdatedParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
            .WithUpdatedAnalyzerConfigOptions(new BuilderSurfaceOptionsProvider(devTools, entries));

        var result = driver.RunGenerators(compilation).GetRunResult();
        return new BuilderRun(
            result.Results.SelectMany(r => r.GeneratedSources).ToImmutableArray(),
            result.Diagnostics);
    }

    /// <summary>
    ///     The compilation as the compiler sees it AFTER the factory generator has run with the builder
    ///     surface on — source plus generated trees. Analyzer tests need this: the chain syntax
    ///     (<c>Div[Span]</c>) binds to generated entries, so analyzing the bare source would leave every chain
    ///     expression an error type and any rule under test would report nothing and pass for the wrong reason.
    /// </summary>
    internal static Compilation Compile(string source, string assemblyName = "TestAssembly",
        IEnumerable<MetadataReference>? references = null, string? entries = null)
    {
        var syntaxTree = CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest));
        var compilation = CSharpCompilation.Create(
            assemblyName,
            new[] { syntaxTree },
            references is null
                ? GeneratorDriverFixture.BuildReferences()
                : GeneratorDriverFixture.BuildReferences().AddRange(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        CSharpGeneratorDriver
            .Create(new ComponentFactoryGenerator())
            .WithUpdatedParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
            .WithUpdatedAnalyzerConfigOptions(new BuilderSurfaceOptionsProvider(false, entries))
            .RunGeneratorsAndUpdateCompilation(compilation, out var generated, out _);

        return generated;
    }

    internal static AnalyzerConfigOptionsProvider SurfaceOptions(string? entries = null) => new BuilderSurfaceOptionsProvider(false, entries);

    /// <summary>
    ///     One generator driver kept across edits, with the incremental steps tracked, so a test can say which hosts'
    ///     files an edit wrote again. Each source is a file of its own.
    /// </summary>
    internal sealed class BuilderSession
    {
        private readonly List<SyntaxTree> _trees = [];
        private CSharpGeneratorDriver _driver;
        private CSharpCompilation _compilation;

        private BuilderSession(CSharpGeneratorDriver driver, CSharpCompilation compilation)
        {
            _driver = driver;
            _compilation = compilation;
        }

        internal static BuilderSession Start(params string[] files) => StartWith("Used", files);

        internal static BuilderSession StartWith(string? entries, string[] files)
        {
            var parse = new CSharpParseOptions(LanguageVersion.Latest);
            var trees = files.Select((text, i) => CSharpSyntaxTree.ParseText(text, parse, $"File{i}.cs")).ToList();
            var compilation = CSharpCompilation.Create(
                "TestAssembly",
                trees,
                GeneratorDriverFixture.BuildReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
            var driver = CSharpGeneratorDriver.Create(
                [new ComponentFactoryGenerator().AsSourceGenerator()],
                null,
                parse,
                new BuilderSurfaceOptionsProvider(false, entries),
                new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
            driver = (CSharpGeneratorDriver)driver.RunGenerators(compilation);

            var session = new BuilderSession(driver, compilation);
            session._trees.AddRange(trees);
            return session;
        }

        /// <summary>Replaces file <paramref name="file" /> and returns the metadata names of the hosts whose files were written again.</summary>
        internal IReadOnlyList<string> Edit(int file, string text)
        {
            var next = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest), $"File{file}.cs");
            _compilation = _compilation.ReplaceSyntaxTree(_trees[file], next);
            _trees[file] = next;
            return Rerun();
        }

        /// <summary>Adds a file and returns the metadata names of the hosts whose files were written again.</summary>
        internal IReadOnlyList<string> Add(string text)
        {
            var next = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.Latest), $"File{_trees.Count}.cs");
            _compilation = _compilation.AddSyntaxTrees(next);
            _trees.Add(next);
            return Rerun();
        }

        private List<string> Rerun()
        {
            _driver = (CSharpGeneratorDriver)_driver.RunGenerators(_compilation);
            var steps = _driver.GetRunResult().Results.SelectMany(static r => r.TrackedSteps)
                .Where(static t => t.Key == ComponentFactoryGenerator.InjectionsStep)
                .SelectMany(static t => t.Value);

            // The step's value is the host's injection; its text carries the file's hint name.
            return steps.SelectMany(static s => s.Outputs)
                .Where(static o => o.Reason is IncrementalStepRunReason.New or IncrementalStepRunReason.Modified)
                .Select(static o => System.Text.RegularExpressions.Regex.Match(o.Value.ToString() ?? string.Empty, @"HintName = RaskBuilderConsumerEntries\.([^,]+)\.g\.cs").Groups[1].Value)
                .Order(StringComparer.Ordinal)
                .ToList();
        }
    }

    internal readonly record struct BuilderRun(
        ImmutableArray<GeneratedSourceResult> Sources,
        ImmutableArray<Diagnostic> Diagnostics)
    {
        internal string Source(string hintName)
        {
            var match = Sources.FirstOrDefault(s => s.HintName.Contains(hintName, StringComparison.Ordinal));
            if (match.SourceText is null)
            {
                throw new InvalidOperationException(
                    $"No {hintName} generated. Available: ["
                    + string.Join(", ", Sources.Select(s => s.HintName)) + "]");
            }

            return match.SourceText.ToString();
        }

        /// <summary>
        ///     Everything the entry injection wrote, one file per host that names an entry; empty when no host does.
        /// </summary>
        internal string Injected() => string.Join(
            "\n",
            Sources.Where(static s => s.HintName.StartsWith("RaskBuilderConsumerEntries.", StringComparison.Ordinal))
                .OrderBy(static s => s.HintName, StringComparer.Ordinal).Select(static s => s.SourceText.ToString()));

        internal IEnumerable<Diagnostic> WithId(string id) =>
            Diagnostics.Where(d => string.Equals(d.Id, id, StringComparison.Ordinal));
    }

    // The generated methods are brace-per-line at a fixed indent, so a body runs to the first "    }".
    internal static string Method(string output, string name)
    {
        var start = output.IndexOf(" " + name + "(", StringComparison.Ordinal);
        Assert.True(start >= 0, name + " was not emitted");
        var end = output.IndexOf("\n    }", start, StringComparison.Ordinal);
        return output.Substring(start, end - start);
    }

    private sealed class BuilderSurfaceOptionsProvider(bool devTools = false, string? entries = null) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(devTools, entries);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;

        private sealed class Options(bool devTools, string? entries) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                if (key == "build_property.RaskBuilderSurface")
                {
                    value = "true";
                    return true;
                }

                if (entries is not null && key == "build_property.RaskEntries")
                {
                    value = entries;
                    return true;
                }

                // Answered only when the run asked for it: the generator treats an absent property as off, and
                // every other test in this project relies on that to stay free of props describers.
                if (devTools && key == "build_property.RaskDevTools")
                {
                    value = "true";
                    return true;
                }

                value = string.Empty;
                return false;
            }
        }
    }
}
