using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace Rask.Generators.TestSupport;

/// <summary>
/// Drives an <see cref="IIncrementalGenerator"/> over an in-memory compilation.
/// </summary>
/// <remarks>
/// Linked into each <c>*.Generators.Tests</c> project rather than shared through a project reference, so
/// every generator suite asserts against exactly the same harness. Driving the generator by hand (instead
/// of referencing it as an <c>Analyzer</c>) is what makes the negative cases testable at all: a source
/// shape that makes the generator emit non-compiling code would otherwise break the test project's own
/// build, so it could never be asserted on.
/// </remarks>
internal static class GeneratorHarness
{
    /// <summary>
    /// Runs <paramref name="generator"/> over <paramref name="source"/>.
    /// </summary>
    /// <param name="source">The C# source to compile and feed to the generator.</param>
    /// <param name="generator">The generator under test.</param>
    /// <param name="extraAssemblies">
    /// Simple names of assemblies the source — or the <i>generated</i> code — needs to compile, so
    /// <see cref="GeneratorRun.GeneratedCompileErrors"/> can validate the emitted code for real.
    /// </param>
    public static GeneratorRun Run(string source, IIncrementalGenerator generator, params string[] extraAssemblies) =>
        Run(source, generator, globalOptions: null, extraAssemblies);

    /// <summary>
    /// Runs <paramref name="generator"/> with MSBuild properties visible to it.
    /// </summary>
    /// <param name="globalOptions">
    /// The analyzer-config global options, keyed the way a generator reads them —
    /// <c>build_property.Something</c>. A generator branch gated on one of these is otherwise
    /// untestable: the default provider is empty, so only the off path would ever be exercised.
    /// </param>
    public static GeneratorRun Run(
        string source,
        IIncrementalGenerator generator,
        IReadOnlyDictionary<string, string>? globalOptions,
        params string[] extraAssemblies) =>
        Run(source, [generator], globalOptions, extraAssemblies);

    /// <summary>
    /// Runs SEVERAL generators in one driver over <paramref name="source"/>, the way a build runs them.
    /// </summary>
    /// <remarks>
    /// Generators cannot see each other's output, so a question about how two of them meet — a codec over a
    /// type another generator emits, say — has no answer from either run alone. One driver puts both
    /// outputs into <see cref="GeneratorRun.GeneratedCompileErrors"/>, which is the only place the
    /// combination is compiled.
    /// </remarks>
    public static GeneratorRun Run(string source, IIncrementalGenerator[] generators, params string[] extraAssemblies) =>
        Run(source, generators, globalOptions: null, extraAssemblies);

    /// <summary>
    /// Runs SEVERAL generators in one driver with MSBuild properties visible to all of them.
    /// </summary>
    public static GeneratorRun Run(
        string source,
        IIncrementalGenerator[] generators,
        IReadOnlyDictionary<string, string>? globalOptions,
        params string[] extraAssemblies) =>
        Run(source, generators, globalOptions, excludedAssemblies: [], extraAssemblies);

    /// <summary>
    /// Runs <paramref name="generator"/> with <paramref name="excludedAssemblies"/> left out of the compilation.
    /// </summary>
    /// <remarks>
    /// The references start from the test host's trusted platform assemblies, which carry every assembly the test
    /// project references — so a generator gated on what the compilation references (a transport, say) always finds
    /// it. Leaving one out by simple name is how the other side of such a gate gets tested at all.
    /// </remarks>
    public static GeneratorRun RunWithout(
        string source,
        IIncrementalGenerator generator,
        string[] excludedAssemblies,
        params string[] extraAssemblies) =>
        RunWithout(source, [generator], excludedAssemblies, extraAssemblies);

    /// <summary>Runs SEVERAL generators in one driver with <paramref name="excludedAssemblies"/> left out of the compilation.</summary>
    public static GeneratorRun RunWithout(
        string source,
        IIncrementalGenerator[] generators,
        string[] excludedAssemblies,
        params string[] extraAssemblies) =>
        Run(source, generators, globalOptions: null, excludedAssemblies, extraAssemblies);

    private static GeneratorRun Run(
        string source,
        IIncrementalGenerator[] generators,
        IReadOnlyDictionary<string, string>? globalOptions,
        string[] excludedAssemblies,
        string[] extraAssemblies)
    {
        // Give the tree a real path. Roslyn scopes `file`-local types by syntax-tree path, so trees that
        // all share the default empty path are treated as one file — which would silently hide exactly
        // the cross-file visibility errors these suites exist to catch.
        var syntaxTree = CSharpSyntaxTree.ParseText(
            source, new CSharpParseOptions(LanguageVersion.Latest), path: "Source.cs");
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            WithAuthorizeAlias(source, syntaxTree),
            BuildReferences(excludedAssemblies, extraAssemblies),
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(generators)
            .WithUpdatedParseOptions(new CSharpParseOptions(LanguageVersion.Latest));

        if (globalOptions is not null)
        {
            driver = driver.WithUpdatedAnalyzerConfigOptions(new FixedAnalyzerConfigOptionsProvider(globalOptions));
        }

        return new GeneratorRun(driver.RunGenerators(compilation).GetRunResult(), compilation);
    }

    // What Rask.Data.props gives an app: `[Authorize]` is Rask.Data's, so a file that uses both Rask.Data and
    // Microsoft.AspNetCore.Authorization sees one `Authorize`. A source that does so gets the same global alias here.
    private static SyntaxTree[] WithAuthorizeAlias(string source, SyntaxTree tree) =>
        source.Contains("using Rask.Data;", StringComparison.Ordinal) &&
        source.Contains("using Microsoft.AspNetCore.Authorization;", StringComparison.Ordinal)
            ? [tree, CSharpSyntaxTree.ParseText(
                "global using AuthorizeAttribute = Rask.Data.AuthorizeAttribute;",
                new CSharpParseOptions(LanguageVersion.Latest), path: "GlobalUsings.cs")]
            : [tree];

    /// <summary>
    ///     Runs <paramref name="generator"/> over <paramref name="source"/> and a second file, then again with that
    ///     second file changed from <paramref name="unrelated"/> to <paramref name="edited"/>, with the driver tracking
    ///     its incremental steps, and returns the SECOND run: what an edit elsewhere made the generator redo.
    /// </summary>
    public static GeneratorDriverRunResult RunAfterUnrelatedEdit(
        IIncrementalGenerator generator, string source, string unrelated, string edited)
    {
        var parse = new CSharpParseOptions(LanguageVersion.Latest);
        var first = CSharpSyntaxTree.ParseText(source, parse, path: "Source.cs");
        var other = CSharpSyntaxTree.ParseText(unrelated, parse, path: "Other.cs");
        var compilation = CSharpCompilation.Create(
            "TestAssembly",
            new[] { first, other },
            BuildReferences([], []),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        GeneratorDriver driver = CSharpGeneratorDriver.Create(
            [generator.AsSourceGenerator()],
            parseOptions: parse,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));
        driver = driver.RunGenerators(compilation);

        var changed = compilation.ReplaceSyntaxTree(other, CSharpSyntaxTree.ParseText(edited, parse, path: "Other.cs"));
        return driver.RunGenerators(changed).GetRunResult();
    }

    /// <summary>The smallest provider that answers <c>GlobalOptions</c> and nothing else.</summary>
    internal sealed class FixedAnalyzerConfigOptionsProvider(IReadOnlyDictionary<string, string> options)
        : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new FixedAnalyzerConfigOptions(options);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;
    }

    private sealed class FixedAnalyzerConfigOptions(IReadOnlyDictionary<string, string> options) : AnalyzerConfigOptions
    {
        public override bool TryGetValue(string key, [NotNullWhen(true)] out string? value) =>
            options.TryGetValue(key, out value);
    }

    // Built once per distinct set. Roslyn shares loaded metadata only between compilations handed the SAME
    // reference instances, so a fresh set per test re-read every framework assembly (37 s -> 3 s, batteries).
    private static readonly ConcurrentDictionary<string, ImmutableArray<MetadataReference>> References = new(StringComparer.Ordinal);

    private static ImmutableArray<MetadataReference> BuildReferences(string[] excludedAssemblies, string[] extraAssemblies) =>
        References.GetOrAdd(
            string.Join('|', excludedAssemblies) + '#' + string.Join('|', extraAssemblies),
            _ => CreateReferences(excludedAssemblies, extraAssemblies));

    private static ImmutableArray<MetadataReference> CreateReferences(string[] excludedAssemblies, string[] extraAssemblies)
    {
        var trusted = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(path => !excludedAssemblies.Contains(Path.GetFileNameWithoutExtension(path), StringComparer.Ordinal));
        var refs = trusted
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();

        foreach (var name in extraAssemblies)
        {
            refs.Add(MetadataReference.CreateFromFile(Assembly.Load(name).Location));
        }

        return refs.ToImmutableArray();
    }
}

/// <summary>The result of one generator run, with the three assertion surfaces the suites need.</summary>
internal sealed record GeneratorRun(GeneratorDriverRunResult RunResult, CSharpCompilation Compilation)
{
    /// <summary>
    /// Every diagnostic the generators reported. <see cref="GeneratorDriverRunResult.Diagnostics"/> is
    /// already the aggregate of each result's diagnostics, so concatenating the per-result collections
    /// on top would report each one twice and break any exact-count assertion.
    /// </summary>
    public IEnumerable<Diagnostic> Diagnostics => RunResult.Diagnostics;

    /// <summary>
    /// Compile errors from adding every generated source back into the compilation — the direct test for
    /// "the generator emitted code that doesn't build".
    /// </summary>
    public IReadOnlyList<Diagnostic> GeneratedCompileErrors()
    {
        // Parse each generated source under its own hint name, for the same reason the input tree gets a
        // path: generated code lives in a different file from the user's, and only distinct paths make
        // the compiler enforce that.
        var generated = RunResult.Results
            .SelectMany(r => r.GeneratedSources)
            .Select(s => CSharpSyntaxTree.ParseText(
                s.SourceText, new CSharpParseOptions(LanguageVersion.Latest), path: s.HintName))
            .ToArray();

        return Compilation.AddSyntaxTrees(generated)
            .GetDiagnostics()
            .Where(d => d.Severity == DiagnosticSeverity.Error)
            .ToList();
    }

    /// <summary>The text of the generated source whose hint name contains <paramref name="hintNameContains"/>.</summary>
    public string GeneratedSource(string hintNameContains)
    {
        foreach (var result in RunResult.Results)
        {
            foreach (var src in result.GeneratedSources)
            {
                if (src.HintName.Contains(hintNameContains, StringComparison.Ordinal))
                {
                    return src.SourceText.ToString();
                }
            }
        }

        var available = string.Join(", ",
            RunResult.Results.SelectMany(r => r.GeneratedSources).Select(s => s.HintName));
        throw new InvalidOperationException(
            $"No generated source found containing '{hintNameContains}'. Available: [{available}]");
    }

    /// <summary>True when any generated source has a hint name containing <paramref name="hintNameContains"/>.</summary>
    public bool HasGeneratedSource(string hintNameContains) =>
        RunResult.Results
            .SelectMany(r => r.GeneratedSources)
            .Any(s => s.HintName.Contains(hintNameContains, StringComparison.Ordinal));
}
