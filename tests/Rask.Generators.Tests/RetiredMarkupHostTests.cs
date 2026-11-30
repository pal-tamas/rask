using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;
using Rask.Generators.CodeFixes;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK134: a class made a markup host the retired way — <c>: RaskMarkup</c> or <c>[RaskMarkup]</c> — is an error
///     naming the project's Markup class, and the quick-fix drops the base or the attribute and writes the import below
///     the namespace line. The code-fix harness's project is named <c>Test</c>, so its Markup is <c>Test.Markup</c>.
/// </summary>
public class RetiredMarkupHostTests
{
    private const string Card = """
        using Rask.Core;

        namespace Test.Ui
        {
            public sealed partial class Card : Component
            {
                protected override Component? Render() => null;
            }
        }

        """;

    [Fact]
    public async Task Deriving_a_test_class_from_RaskMarkup_is_RASK134_naming_the_projects_markup_class()
    {
        var source = Card + """
            namespace Test.Tests
            {
                public sealed partial class CardTests : RaskMarkup
                {
                    public object Build() => Card;
                }
            }
            """;

        var d = Assert.Single(await Diagnostics(source));

        Assert.Equal("RASK134", d.Id);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Contains("'CardTests'", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("'using static Test.Markup;' below the file's 'namespace' line", d.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_retired_attribute_is_RASK134()
    {
        var source = Card + """
            namespace Test.Parts
            {
                [RaskMarkup]
                public static partial class Parts
                {
                }
            }
            """;

        var d = Assert.Single(await Diagnostics(source));

        Assert.Equal("RASK134", d.Id);
        Assert.Contains("'[RaskMarkup]'", d.GetMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_component_is_not_reported()
    {
        var source = Card + """
            namespace Test.Pages
            {
                public sealed partial class Page : Component
                {
                    protected override Component? Render() => Card;
                }
            }
            """;

        var diagnostics = await Diagnostics(source);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task The_fix_drops_the_base_and_imports_the_markup_class_and_the_test_compiles()
    {
        var source = Card + """
            namespace Test.Tests
            {
                public sealed partial class CardTests : RaskMarkup
                {
                    public object Build() => Card;
                }
            }
            """;

        var fixhed = (await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredMarkupHostAnalyzer(), new RetiredMarkupHostCodeFixProvider(), "RASK134", source)).ReplaceLineEndings("\n");

        Assert.Contains("    using static Test.Markup;\n", fixhed, StringComparison.Ordinal);
        Assert.Contains("    public sealed partial class CardTests\n    {", fixhed, StringComparison.Ordinal);
        Assert.Empty(Errors(fixhed));
    }

    [Fact]
    public async Task The_fix_drops_the_attribute_and_keeps_the_doc_comment()
    {
        const string source = """
            namespace Test.Parts;

            /// <summary>Loading parts.</summary>
            [RaskMarkup]
            public static partial class Parts
            {
                public static object Loading() => Div.Class("spinner");
            }
            """;

        var fixhed = (await CodeFixHarness.ApplyAnalyzerFixAsync(
            new RetiredMarkupHostAnalyzer(), new RetiredMarkupHostCodeFixProvider(), "RASK134", source)).ReplaceLineEndings("\n");

        Assert.StartsWith(
            "namespace Test.Parts;\n\nusing static Test.Markup;\n\n/// <summary>Loading parts.</summary>\npublic static partial class Parts\n",
            fixhed, StringComparison.Ordinal);
        Assert.Empty(Errors(fixhed));
    }

    // The source with the builder surface generated over it, analysed as a build would: the project is `Test`, as the
    // code-fix harness's is, so the generator writes `Test.Markup` for it.
    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source)
    {
        var compilation = GeneratorDriverFixture.WithBuilderSurface(Compilation(source));
        return await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new RetiredMarkupHostAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static List<Diagnostic> Errors(string source) =>
        GeneratorDriverFixture.WithBuilderSurface(Compilation(source))
            .GetDiagnostics()
            .Where(static d => d.Severity == DiagnosticSeverity.Error)
            .ToList();

    private static CSharpCompilation Compilation(string source) =>
        CSharpCompilation.Create(
            "Test",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
}
