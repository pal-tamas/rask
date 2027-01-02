using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;
using Rask.Generators.Globalization;
using Rask.Values;

namespace Rask.Generators.Tests;

/// <summary>
///     The CLDR data an assembly carries is the languages its code names (<c>Culture.Hu</c>), embedded by
///     <see cref="CldrEmbedGenerator" /> out of the <c>build/cldr</c> files <c>Rask.Core.targets</c> hands over — and English
///     for an app that names none.
/// </summary>
public sealed class CldrEmbedGeneratorTests
{
    private const string Money = """{ "locales": { "LANG": { "countries": { "HU": "NAME" }, "currencies": { "EUR": ["Euro", "€"] } } } }""";
    private const string Text = """{ "locales": { "LANG": { "lists": { "standard": ["{0}, {1}", "{0}, {1}", "{0} and {1}"] } } } }""";

    private static readonly string[] Languages = ["en", "hu", "de", "zh", "ka"];

    [Fact]
    public void Exactly_the_languages_the_code_names_are_embedded()
    {
        var code = """
            using Rask.Values;

            public static class Setup
            {
                public static Culture[] Named => [Culture.Hu, Culture.EnGB, Culture.ZhHant, Rask.Values.Culture.HuHU];
            }
            """;

        var run = Run(code, OutputKind.DynamicallyLinkedLibrary);

        Assert.Equal(["en", "hu", "zh"], Embedded(run));
        Assert.Empty(CompileErrors(run));
    }

    [Fact]
    public void A_library_carries_the_languages_it_names_itself()
    {
        var code = """
            public static class Shown
            {
                public static Rask.Values.Culture Language => Rask.Values.Culture.De;
            }
            """;

        var run = Run(code, OutputKind.DynamicallyLinkedLibrary);

        Assert.Equal(["de"], Embedded(run));
    }

    [Fact]
    public void A_language_the_build_already_embeds_is_not_embedded_again()
    {
        var code = """
            using Rask.Values;

            public static class Setup
            {
                public static Culture[] Named => [Culture.Hu, Culture.HuHU, Culture.De];
            }
            """;

        var run = Run(code, OutputKind.ConsoleApplication, cldrLanguages: "hu-HU;en");

        Assert.Equal(["de"], Embedded(run));
    }

    [Fact]
    public void An_app_that_names_no_culture_carries_english_and_a_library_nothing()
    {
        const string code = "public static class Nothing { }";

        var (app, library, built) = (Run(code, OutputKind.ConsoleApplication), Run(code, OutputKind.DynamicallyLinkedLibrary),
            Run(code, OutputKind.ConsoleApplication, cldrLanguages: "hu"));

        Assert.Equal(["en"], Embedded(app));
        Assert.Empty(Embedded(library));
        Assert.Empty(Embedded(built));
    }

    [Fact]
    public void A_culture_of_another_type_named_Culture_carries_nothing()
    {
        var code = """
            namespace Mine
            {
                public sealed class Culture { public static Culture Hu { get; } = new(); }

                public static class Setup { public static Culture Named => Culture.Hu; }
            }
            """;

        var run = Run(code, OutputKind.DynamicallyLinkedLibrary);

        Assert.Empty(Embedded(run));
    }

    [Fact]
    public void Every_culture_member_is_read_back_to_its_tag_and_its_language()
    {
        var members = typeof(Culture).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(static p => p.PropertyType == typeof(Culture))
            .Select(static p => (p.Name, Culture: (Culture)p.GetValue(null)!))
            .ToList();

        var wrong = members.Where(static m => !string.Equals(Shared.CultureMembers.TagOf(m.Name), m.Culture.Tag, StringComparison.Ordinal)
                                              || !string.Equals(Shared.CultureMembers.LanguageOf(m.Name), m.Culture.Language, StringComparison.Ordinal)
                                              || !string.Equals(Shared.CultureMembers.MemberOf(m.Culture.Tag.ToUpperInvariant()), m.Name, StringComparison.Ordinal))
            .Select(static m => m.Name);

        Assert.True(members.Count > 400, $"only {members.Count} cultures");
        Assert.Empty(wrong);
    }

    [Fact]
    public void An_app_naming_no_culture_writes_country_names_in_english_from_what_was_embedded()
    {
        var run = Run("public static class Program { public static void Main() { } }", OutputKind.ConsoleApplication);
        var assembly = Load(run);

        RuntimeHelpers.RunModuleConstructor(assembly.ManifestModule.ModuleHandle);

        Assert.Equal("Hungary", Country.HU.DisplayName(CultureInfo.GetCultureInfo("en-GB")));
        Assert.Equal("€", Currency.EUR.Symbol(CultureInfo.GetCultureInfo("en")));
    }

    private static string[] Embedded(GeneratorRun run) =>
        [.. run.RunResult.GeneratedTrees
            .Select(static t => Path.GetFileName(t.FilePath))
            .Where(static name => name.StartsWith("RaskCldr.", StringComparison.Ordinal))
            .Select(static name => name["RaskCldr.".Length..^".g.cs".Length])
            .Order(StringComparer.Ordinal)];

    private static IEnumerable<Diagnostic> CompileErrors(GeneratorRun run) =>
        run.Compilation.AddSyntaxTrees(run.RunResult.GeneratedTrees).GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error);

    private static GeneratorRun Run(string code, OutputKind kind, string? cldrLanguages = null)
    {
        var tree = CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.Latest), "Code.cs");
        var options = new CSharpCompilationOptions(kind, nullableContextOptions: NullableContextOptions.Enable);
        var compilation = CSharpCompilation.Create("Cldr" + Guid.NewGuid().ToString("N"), [tree], GeneratorDriverFixture.BuildReferences(), options);
        var files = Languages.SelectMany(static l => new AdditionalText[]
        {
            new InMemoryText($"/rask/build/cldr/{l}.json", Money.Replace("LANG", l, StringComparison.Ordinal).Replace("NAME", l == "en" ? "Hungary" : "Magyarország", StringComparison.Ordinal)),
            new InMemoryText($"/rask/build/cldr/{l}.text.json", Text.Replace("LANG", l, StringComparison.Ordinal)),
        });

        var driver = CSharpGeneratorDriver.Create(new CldrEmbedGenerator())
            .WithUpdatedParseOptions(new CSharpParseOptions(LanguageVersion.Latest))
            .AddAdditionalTexts([.. files])
            .WithUpdatedAnalyzerConfigOptions(new Properties(cldrLanguages));

        var result = driver.RunGenerators(compilation).GetRunResult();
        return new GeneratorRun(result, compilation);
    }

    private static System.Reflection.Assembly Load(GeneratorRun run)
    {
        using var image = new MemoryStream();
        var emitted = run.Compilation.AddSyntaxTrees(run.RunResult.GeneratedTrees).Emit(image);
        Assert.True(emitted.Success, string.Join("\n", emitted.Diagnostics));
        image.Position = 0;
        return AssemblyLoadContext.Default.LoadFromStream(image);
    }

    private sealed class InMemoryText(string path, string contents) : AdditionalText
    {
        public override string Path { get; } = path;

        public override SourceText GetText(CancellationToken cancellationToken = default) => SourceText.From(contents);
    }

    private sealed class Properties(string? cldrLanguages) : AnalyzerConfigOptionsProvider
    {
        public override AnalyzerConfigOptions GlobalOptions { get; } = new Options(cldrLanguages);

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => GlobalOptions;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => GlobalOptions;

        private sealed class Options(string? cldrLanguages) : AnalyzerConfigOptions
        {
            public override bool TryGetValue(string key, out string value)
            {
                value = cldrLanguages!;
                return cldrLanguages is not null && string.Equals(key, "build_property.RaskCldrLanguages", StringComparison.Ordinal);
            }
        }
    }
}
