using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK134: a class made a markup host the retired way — <c>: RaskMarkup</c> or <c>[RaskMarkup]</c> — is an error
///     saying markup is written in a component.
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
    public async Task Deriving_a_test_class_from_RaskMarkup_is_RASK134_asking_for_a_component()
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
        Assert.StartsWith("Markup is written in a component, a test or a mail: make 'CardTests' one (class CardTests : Component, partial class CardTests : ComponentTest, or partial class CardTests : Mail)", d.GetMessage(), StringComparison.Ordinal);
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

    // The source with the builder surface generated over it, analysed as a build would.
    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source)
    {
        var compilation = GeneratorDriverFixture.WithBuilderSurface(Compilation(source));
        return await compilation
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new RetiredMarkupHostAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
    }

    private static CSharpCompilation Compilation(string source) =>
        CSharpCompilation.Create(
            "Test",
            [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
            GeneratorDriverFixture.BuildReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                nullableContextOptions: NullableContextOptions.Enable));
}
