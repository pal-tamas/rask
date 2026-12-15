using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Rask.Generators.Analyzers;

namespace Rask.Generators.Tests;

/// <summary>
///     RASK362: <c>Ui.AppFrame</c>, retired, is an error that names Flux's sidebar layout to write instead — beside the
///     compiler's own CS0117, which says only that the name is not there. Compiled against the kit itself, which no longer
///     has it.
/// </summary>
public class RetiredAppFrameTests
{
    [Fact]
    public async Task Ui_AppFrame_is_RASK362_naming_the_flux_layout_and_the_sign_out_item()
    {
        var source = """
            namespace App
            {
                public static class Layout
                {
                    public static object Frame() => Rask.Ui.AppFrame;
                }
            }
            """;

        var d = Assert.Single(await Diagnostics(source));

        Assert.Equal("RASK362", d.Id);
        Assert.Equal(DiagnosticSeverity.Error, d.Severity);
        Assert.Contains("Ui.Sidebar", d.GetMessage(), StringComparison.Ordinal);
        Assert.Contains("User.SignOut()", d.GetMessage(), StringComparison.Ordinal);
        Assert.EndsWith("#rask362", d.Descriptor.HelpLinkUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Ui_AppFrame_through_a_using_is_reported_at_the_name()
    {
        var source = """
            namespace App
            {
                using Rask;

                public static class Layout
                {
                    public static object Frame() => Ui.AppFrame;
                }
            }
            """;

        var d = Assert.Single(await Diagnostics(source));

        Assert.Equal("RASK362", d.Id);
        Assert.Equal("Ui.AppFrame", d.Location.SourceTree!.GetText(TestContext.Current.CancellationToken).ToString(d.Location.SourceSpan));
    }

    [Fact]
    public async Task The_kits_other_parts_and_an_apps_own_AppFrame_are_not_reported()
    {
        var source = """
            namespace App
            {
                public static class Mine
                {
                    public static object AppFrame => new();
                }

                public static class Layout
                {
                    public static object Frame() => Rask.Ui.Sidebar;

                    public static object Own() => Mine.AppFrame;
                }
            }
            """;

        var found = await Diagnostics(source);

        Assert.Empty(found);
    }

    private static async Task<ImmutableArray<Diagnostic>> Diagnostics(string source) =>
        await CSharpCompilation.Create(
                "Test",
                [CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest))],
                GeneratorDriverFixture.BuildReferences(),
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable))
            .WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new RetiredAppFrameAnalyzer()))
            .GetAnalyzerDiagnosticsAsync();
}
